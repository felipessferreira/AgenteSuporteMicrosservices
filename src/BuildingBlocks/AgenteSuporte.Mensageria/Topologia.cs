using AgenteSuporte.Contratos;
using RabbitMQ.Client;

namespace AgenteSuporte.Mensageria;

/// <summary>
/// "Topologia" = o desenho de exchanges, filas e bindings no RabbitMQ.
/// Todos os métodos são IDEMPOTENTES: declarar algo que já existe (com os mesmos parâmetros)
/// não dá erro. Por isso cada serviço pode declarar o que precisa ao iniciar, sem script manual.
/// </summary>
public static class Topologia
{
    public static async Task DeclararExchangesAsync(IConnection conexao, CancellationToken ct)
    {
        await using var canal = await conexao.CreateChannelAsync(cancellationToken: ct);

        // durable: true = a exchange sobrevive a um restart do RabbitMQ.
        await canal.ExchangeDeclareAsync(RotasMensageria.ExchangeEventos, ExchangeType.Topic, durable: true, cancellationToken: ct);
        await canal.ExchangeDeclareAsync(RotasMensageria.ExchangeRpc, ExchangeType.Direct, durable: true, cancellationToken: ct);
        await canal.ExchangeDeclareAsync(RotasMensageria.ExchangeDeadLetter, ExchangeType.Direct, durable: true, cancellationToken: ct);
    }

    /// <summary>
    /// Declara a fila de um consumidor + a fila de mensagens mortas (DLQ) dela.
    ///
    ///   fila  ──(nack sem requeue)──►  agente-suporte.dlx  ──(routing key = nome da fila)──►  fila.dlq
    ///
    /// Assim, uma mensagem "venenosa" (que sempre falha) não trava a fila nem se perde:
    /// fica guardada na DLQ para alguém investigar e reprocessar.
    /// </summary>
    public static async Task DeclararFilaComDeadLetterAsync(IChannel canal, string fila, CancellationToken ct)
    {
        var filaMorta = $"{fila}.dlq";
        await canal.QueueDeclareAsync(filaMorta, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await canal.QueueBindAsync(filaMorta, RotasMensageria.ExchangeDeadLetter, routingKey: fila, cancellationToken: ct);

        var argumentos = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = RotasMensageria.ExchangeDeadLetter,
            ["x-dead-letter-routing-key"] = fila
        };

        // durable + mensagens persistentes = nada se perde se o RabbitMQ reiniciar.
        await canal.QueueDeclareAsync(fila, durable: true, exclusive: false, autoDelete: false, arguments: argumentos, cancellationToken: ct);
    }
}
