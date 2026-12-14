using AgenteSuporte.Contratos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace AgenteSuporte.Mensageria.Rpc;

/// <summary>
/// Lado SERVIDOR do RPC: consome a fila de pedidos, processa e publica a resposta na fila
/// indicada em "ReplyTo", repetindo o "CorrelationId" do pedido.
///
/// Escalabilidade de graça: se subir 3 instâncias do serviço de Tickets, as 3 consomem a MESMA
/// fila e o RabbitMQ distribui os pedidos entre elas (competing consumers).
/// </summary>
public abstract class ServidorRpcBase<TRequisicao, TResposta>(
    ConexaoRabbitMq conexao,
    IServiceScopeFactory escopos,
    ILogger logger) : BackgroundService
{
    private IChannel? _canal;

    /// <summary>Fila (e routing key) que este servidor atende.</summary>
    protected abstract string Fila { get; }

    /// <summary>Executa o caso de uso. Erros de negócio devem voltar como RespostaRpc.Falha.</summary>
    protected abstract Task<RespostaRpc<TResposta>> ProcessarAsync(TRequisicao requisicao, IServiceProvider servicos, CancellationToken ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var conexaoAberta = await conexao.ObterAsync(stoppingToken);
        _canal = await conexaoAberta.CreateChannelAsync(cancellationToken: stoppingToken);

        await _canal.QueueDeclareAsync(Fila, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
        await _canal.QueueBindAsync(Fila, RotasMensageria.ExchangeRpc, routingKey: Fila, cancellationToken: stoppingToken);

        // prefetch 1: cada instância pega um pedido por vez → distribuição justa entre instâncias.
        await _canal.BasicQosAsync(0, prefetchCount: 1, global: false, cancellationToken: stoppingToken);

        var consumidor = new AsyncEventingBasicConsumer(_canal);
        consumidor.ReceivedAsync += (_, entrega) => ResponderAsync(entrega, stoppingToken);
        await _canal.BasicConsumeAsync(Fila, autoAck: false, consumer: consumidor, cancellationToken: stoppingToken);

        logger.LogInformation("Servidor RPC atendendo a fila '{Fila}'", Fila);

        try { await Task.Delay(Timeout.Infinite, stoppingToken); }
        catch (OperationCanceledException) { /* desligamento normal */ }
    }

    private async Task ResponderAsync(BasicDeliverEventArgs entrega, CancellationToken ct)
    {
        var canal = _canal!;
        var pedido = entrega.BasicProperties;

        RespostaRpc<TResposta> resposta;
        try
        {
            var requisicao = SerializadorMensagens.Desserializar<TRequisicao>(entrega.Body.Span);

            // Um escopo de DI por pedido (o DbContext, por exemplo, é Scoped).
            await using var escopo = escopos.CreateAsyncScope();
            resposta = await ProcessarAsync(requisicao, escopo.ServiceProvider, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Detalhes técnicos ficam no log deste serviço; o chamador recebe uma mensagem genérica.
            logger.LogError(ex, "Erro ao processar RPC da fila '{Fila}' (CorrelationId {CorrelationId})", Fila, pedido.CorrelationId);
            resposta = RespostaRpc<TResposta>.Falha("Erro interno no serviço ao processar o pedido.");
        }

        if (!string.IsNullOrEmpty(pedido.ReplyTo))
        {
            var propriedades = new BasicProperties
            {
                CorrelationId = pedido.CorrelationId,
                ContentType = SerializadorMensagens.TipoConteudo
            };

            // Exchange "" (default) entrega direto na fila cujo nome é a routing key (a fila ReplyTo).
            await canal.BasicPublishAsync(exchange: string.Empty, routingKey: pedido.ReplyTo, mandatory: false,
                basicProperties: propriedades, body: SerializadorMensagens.Serializar(resposta), cancellationToken: ct);
        }

        await canal.BasicAckAsync(entrega.DeliveryTag, multiple: false, cancellationToken: ct);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_canal is not null) await _canal.DisposeAsync();
    }
}
