using System.Collections.Concurrent;
using AgenteSuporte.Contratos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace AgenteSuporte.Mensageria.Rpc;

/// <summary>
/// Implementação do padrão RPC do RabbitMQ:
///
///   Agente                                   RabbitMQ                          Tickets
///   ──────                                   ────────                          ───────
///   1. publica em "tickets.rpc.abrir"  ───►  fila tickets.rpc.abrir  ───►  2. processa
///      ReplyTo = minha fila de respostas                                       3. publica a resposta
///      CorrelationId = "abc123"          ◄───  fila de respostas    ◄───       na fila ReplyTo
///   4. acha o pedido "abc123" pendente                                          com o MESMO CorrelationId
///      e completa a Task que estava esperando
///
/// Cada instância do serviço tem UMA fila de respostas exclusiva e várias requisições
/// podem estar em andamento ao mesmo tempo: o CorrelationId separa cada uma.
/// </summary>
internal sealed class ClienteRpcRabbitMq : IClienteRpc, IAsyncDisposable
{
    private readonly ConexaoRabbitMq _conexao;
    private readonly ILogger<ClienteRpcRabbitMq> _logger;
    private readonly TimeSpan _timeout;

    // Pedidos que ainda esperam resposta: CorrelationId → "promessa" (TaskCompletionSource) a cumprir.
    private readonly ConcurrentDictionary<string, TaskCompletionSource<byte[]>> _pendentes = new();

    private readonly SemaphoreSlim _travaInicializacao = new(1, 1);
    private readonly SemaphoreSlim _travaPublicacao = new(1, 1);
    private readonly string _filaRespostas;
    private IChannel? _canal;

    public ClienteRpcRabbitMq(ConexaoRabbitMq conexao, IOptions<OpcoesRabbitMq> opcoes, ILogger<ClienteRpcRabbitMq> logger)
    {
        _conexao = conexao;
        _logger = logger;
        _timeout = TimeSpan.FromSeconds(opcoes.Value.TimeoutRpcSegundos);

        // Nome fixo por instância (e não gerado pelo servidor) para sobreviver à reconexão automática.
        _filaRespostas = $"rpc.respostas.{opcoes.Value.NomeAplicacao}.{Guid.NewGuid():N}";
    }

    public async Task<RespostaRpc<TResposta>> EnviarAsync<TRequisicao, TResposta>(
        string fila, TRequisicao requisicao, CancellationToken ct = default)
        where TRequisicao : notnull
    {
        // UM limite de tempo para a operação inteira (conectar + publicar + esperar a resposta).
        // Assim, com o RabbitMQ ou o serviço remoto fora do ar, a conversa não fica travada.
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(_timeout);

        var correlationId = Guid.NewGuid().ToString("N");
        var promessa = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendentes[correlationId] = promessa;

        try
        {
            var canal = await GarantirInicializadoAsync(limite.Token);

            var propriedades = new BasicProperties
            {
                CorrelationId = correlationId,
                ReplyTo = _filaRespostas,
                Type = typeof(TRequisicao).Name,
                ContentType = SerializadorMensagens.TipoConteudo,
                // Se ninguém consumir a tempo, a mensagem EXPIRA na fila: não adianta processar
                // um pedido que o cliente já desistiu de esperar.
                Expiration = ((long)_timeout.TotalMilliseconds).ToString()
            };

            await _travaPublicacao.WaitAsync(limite.Token);
            try
            {
                await canal.BasicPublishAsync(RotasMensageria.ExchangeRpc, routingKey: fila, mandatory: false,
                    basicProperties: propriedades, body: SerializadorMensagens.Serializar(requisicao), cancellationToken: limite.Token);
            }
            finally
            {
                _travaPublicacao.Release();
            }

            _logger.LogInformation("RPC enviado para '{Fila}' (CorrelationId {CorrelationId})", fila, correlationId);

            // Espera a resposta OU o fim do prazo, o que vier primeiro.
            var corpo = await promessa.Task.WaitAsync(limite.Token);
            return SerializadorMensagens.Desserializar<RespostaRpc<TResposta>>(corpo);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Quem cancelou foi o NOSSO prazo (e não o usuário): vira uma falha legível.
            _logger.LogWarning("RPC para '{Fila}' sem resposta em {Segundos}s (CorrelationId {CorrelationId})",
                fila, _timeout.TotalSeconds, correlationId);
            return RespostaRpc<TResposta>.Falha(
                "O serviço responsável não respondeu a tempo. Ele pode estar fora do ar; tente novamente em instantes.");
        }
        finally
        {
            _pendentes.TryRemove(correlationId, out _);
        }
    }

    /// <summary>Na primeira chamada: cria o canal, a fila de respostas e começa a consumi-la.</summary>
    private async Task<IChannel> GarantirInicializadoAsync(CancellationToken ct)
    {
        if (_canal is { IsOpen: true }) return _canal;

        await _travaInicializacao.WaitAsync(ct);
        try
        {
            if (_canal is { IsOpen: true }) return _canal;

            var conexao = await _conexao.ObterAsync(ct);
            var canal = await conexao.CreateChannelAsync(cancellationToken: ct);

            // exclusive: só esta conexão usa; autoDelete: some quando a instância desligar.
            await canal.QueueDeclareAsync(_filaRespostas, durable: false, exclusive: true, autoDelete: true, cancellationToken: ct);

            var consumidor = new AsyncEventingBasicConsumer(canal);
            consumidor.ReceivedAsync += (_, entrega) =>
            {
                // Casa a resposta com o pedido pendente pelo CorrelationId.
                if (entrega.BasicProperties.CorrelationId is { } id && _pendentes.TryRemove(id, out var promessa))
                    promessa.TrySetResult(entrega.Body.ToArray()); // ToArray: o buffer é reaproveitado pelo cliente
                else
                    _logger.LogWarning("Resposta RPC ignorada: ninguém esperando o CorrelationId {Id} (provavelmente já expirou).",
                        entrega.BasicProperties.CorrelationId);
                return Task.CompletedTask;
            };

            // autoAck: true é aceitável aqui: se a resposta se perder, o pedido cai no timeout.
            await canal.BasicConsumeAsync(_filaRespostas, autoAck: true, consumer: consumidor, cancellationToken: ct);

            return _canal = canal;
        }
        finally
        {
            _travaInicializacao.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_canal is not null) await _canal.DisposeAsync();
        _travaInicializacao.Dispose();
        _travaPublicacao.Dispose();
    }
}
