using System.Text;
using AgenteSuporte.Contratos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace AgenteSuporte.Mensageria.Consumo;

/// <summary>
/// Classe base para consumir eventos. Ela roda em segundo plano (BackgroundService) durante toda
/// a vida do serviço. Cada consumidor concreto só diz:
///   - qual é a FILA dele;
///   - quais ROUTING KEYS ele quer receber (bindings);
///   - o que fazer com o evento (TratarAsync).
///
/// Toda a parte chata fica aqui: canal, prefetch, ACK/NACK, retry e Dead Letter Queue.
///
/// Garantia de entrega "at-least-once" (pelo menos uma vez): o ACK só é enviado DEPOIS de processar.
/// Se o serviço cair no meio, o RabbitMQ entrega de novo. Por isso o tratamento deve ser IDEMPOTENTE.
/// </summary>
public abstract class ConsumidorEventosBase<TEvento> : BackgroundService
{
    private const string CabecalhoTentativa = "x-tentativa";

    private readonly ConexaoRabbitMq _conexao;
    private readonly IServiceScopeFactory _escopos;
    private readonly int _maximoTentativas;
    private IChannel? _canal;

    protected ILogger Logger { get; }

    protected ConsumidorEventosBase(
        ConexaoRabbitMq conexao,
        IServiceScopeFactory escopos,
        IOptions<OpcoesRabbitMq> opcoes,
        ILogger logger)
    {
        _conexao = conexao;
        _escopos = escopos;
        _maximoTentativas = opcoes.Value.MaximoTentativas;
        Logger = logger;
    }

    /// <summary>Nome da fila deste consumidor. Cada SERVIÇO tem a sua fila: assim todos recebem uma cópia do evento.</summary>
    protected abstract string Fila { get; }

    /// <summary>Routing keys que esta fila assina na exchange topic (aceita curingas * e #).</summary>
    protected abstract IReadOnlyCollection<string> ChavesRoteamento { get; }

    /// <summary>
    /// Prefetch (QoS): quantas mensagens o RabbitMQ entrega "adiantado" sem ACK.
    /// Valor baixo = distribuição mais justa entre várias instâncias do mesmo serviço.
    /// </summary>
    protected virtual ushort Prefetch => 10;

    /// <summary>
    /// Processa o evento. Recebe um IServiceProvider de ESCOPO próprio (um por mensagem),
    /// do mesmo jeito que o ASP.NET Core cria um escopo por requisição HTTP.
    /// Lançar exceção = falha → retry → DLQ.
    /// </summary>
    protected abstract Task TratarAsync(TEvento evento, ContextoMensagem contexto, IServiceProvider servicos, CancellationToken ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var conexao = await _conexao.ObterAsync(stoppingToken);
        _canal = await conexao.CreateChannelAsync(cancellationToken: stoppingToken);

        // 1) Fila (+ DLQ) e bindings: "quero receber as mensagens com estas routing keys".
        await Topologia.DeclararFilaComDeadLetterAsync(_canal, Fila, stoppingToken);
        foreach (var chave in ChavesRoteamento)
            await _canal.QueueBindAsync(Fila, RotasMensageria.ExchangeEventos, chave, cancellationToken: stoppingToken);

        // 2) Prefetch.
        await _canal.BasicQosAsync(prefetchSize: 0, prefetchCount: Prefetch, global: false, cancellationToken: stoppingToken);

        // 3) Consumidor assíncrono: o evento ReceivedAsync dispara a cada mensagem entregue.
        var consumidor = new AsyncEventingBasicConsumer(_canal);
        consumidor.ReceivedAsync += (_, entrega) => ProcessarEntregaAsync(entrega, stoppingToken);

        // autoAck: false = NÓS decidimos quando confirmar (só depois de processar com sucesso).
        await _canal.BasicConsumeAsync(Fila, autoAck: false, consumer: consumidor, cancellationToken: stoppingToken);

        Logger.LogInformation("Consumindo a fila '{Fila}' (bindings: {Chaves})", Fila, string.Join(", ", ChavesRoteamento));

        // Mantém o serviço vivo até a aplicação ser encerrada.
        try { await Task.Delay(Timeout.Infinite, stoppingToken); }
        catch (OperationCanceledException) { /* desligamento normal */ }
    }

    private async Task ProcessarEntregaAsync(BasicDeliverEventArgs entrega, CancellationToken ct)
    {
        var canal = _canal!;
        var tentativa = LerTentativa(entrega.BasicProperties.Headers);
        var contexto = new ContextoMensagem(entrega.RoutingKey, entrega.BasicProperties.MessageId, entrega.BasicProperties.Type, tentativa);

        try
        {
            var evento = SerializadorMensagens.Desserializar<TEvento>(entrega.Body.Span);

            await using var escopo = _escopos.CreateAsyncScope();
            await TratarAsync(evento, contexto, escopo.ServiceProvider, ct);

            // ACK: "processei, pode apagar da fila".
            await canal.BasicAckAsync(entrega.DeliveryTag, multiple: false, cancellationToken: ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Serviço desligando: devolve para a fila (requeue) para outra instância processar.
            await canal.BasicNackAsync(entrega.DeliveryTag, multiple: false, requeue: true, cancellationToken: CancellationToken.None);
        }
        catch (Exception ex)
        {
            await TratarFalhaAsync(canal, entrega, tentativa, ex, ct);
        }
    }

    /// <summary>
    /// RETRY simples: republica a mensagem na própria fila com o cabeçalho "x-tentativa" incrementado.
    /// Esgotadas as tentativas, NACK sem requeue → o RabbitMQ manda para a Dead Letter Exchange → fila.dlq.
    /// </summary>
    private async Task TratarFalhaAsync(IChannel canal, BasicDeliverEventArgs entrega, int tentativa, Exception ex, CancellationToken ct)
    {
        if (tentativa >= _maximoTentativas)
        {
            Logger.LogError(ex, "Falha definitiva na fila '{Fila}' após {Tentativa} tentativa(s). Mensagem enviada para '{Fila}.dlq'.",
                Fila, tentativa, Fila);
            await canal.BasicNackAsync(entrega.DeliveryTag, multiple: false, requeue: false, cancellationToken: ct);
            return;
        }

        Logger.LogWarning(ex, "Falha na fila '{Fila}' (tentativa {Tentativa}/{Maximo}). Reenfileirando.",
            Fila, tentativa, _maximoTentativas);

        // Espera crescente antes de tentar de novo (simplificação didática: em produção, use
        // uma fila de espera com TTL ou o plugin "delayed message exchange" para não ocupar o consumidor).
        await Task.Delay(TimeSpan.FromSeconds(tentativa), ct);

        var propriedades = new BasicProperties(entrega.BasicProperties)
        {
            Headers = new Dictionary<string, object?>(entrega.BasicProperties.Headers ?? new Dictionary<string, object?>())
            {
                [CabecalhoTentativa] = tentativa + 1
            }
        };

        // Exchange "" (default) + routing key = nome da fila → entrega direto nesta fila.
        await canal.BasicPublishAsync(exchange: string.Empty, routingKey: Fila, mandatory: false,
            basicProperties: propriedades, body: entrega.Body, cancellationToken: ct);

        // Só confirma a original depois de republicar a cópia: nada se perde no caminho.
        await canal.BasicAckAsync(entrega.DeliveryTag, multiple: false, cancellationToken: ct);
    }

    private static int LerTentativa(IDictionary<string, object?>? cabecalhos)
    {
        if (cabecalhos is null || !cabecalhos.TryGetValue(CabecalhoTentativa, out var valor))
            return 1;

        // Dependendo do caminho, o AMQP devolve números como int, long ou bytes de texto.
        return valor switch
        {
            int i => i,
            long l => (int)l,
            byte[] b when int.TryParse(Encoding.UTF8.GetString(b), out var n) => n,
            _ => 1
        };
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_canal is not null) await _canal.DisposeAsync();
    }
}
