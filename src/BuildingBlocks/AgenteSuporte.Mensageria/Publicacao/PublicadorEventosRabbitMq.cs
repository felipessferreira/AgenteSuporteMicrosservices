using AgenteSuporte.Contratos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace AgenteSuporte.Mensageria.Publicacao;

internal sealed class PublicadorEventosRabbitMq(
    ConexaoRabbitMq conexao,
    IOptions<OpcoesRabbitMq> opcoes,
    ILogger<PublicadorEventosRabbitMq> logger) : IPublicadorEventos, IAsyncDisposable
{
    // Um IChannel NÃO deve ser usado por duas threads ao mesmo tempo para publicar.
    // A trava garante uma publicação por vez neste canal.
    private readonly SemaphoreSlim _trava = new(1, 1);
    private IChannel? _canal;

    public async Task PublicarAsync<TEvento>(TEvento evento, string chaveRoteamento, CancellationToken ct = default)
        where TEvento : notnull
    {
        var corpo = SerializadorMensagens.Serializar(evento);

        var propriedades = new BasicProperties
        {
            // MessageId permite ao consumidor detectar duplicatas (idempotência).
            MessageId = Guid.NewGuid().ToString(),
            // Type = nome do contrato; útil para logs e para a Auditoria saber o que recebeu.
            Type = typeof(TEvento).Name,
            ContentType = SerializadorMensagens.TipoConteudo,
            // Persistent = a mensagem é gravada em disco; sobrevive a um restart do RabbitMQ.
            DeliveryMode = DeliveryModes.Persistent,
            Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
            AppId = opcoes.Value.NomeAplicacao
        };

        // Limite de tempo: se o RabbitMQ estiver fora do ar, NÃO deixamos a requisição HTTP de quem
        // publicou travada esperando a reconexão. Falhamos rápido e quem chamou decide o que fazer.
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(opcoes.Value.TimeoutPublicacaoSegundos));

        try
        {
            await _trava.WaitAsync(limite.Token);
            try
            {
                if (_canal is null || _canal.IsClosed)
                {
                    var conexaoAberta = await conexao.ObterAsync(limite.Token);

                    // Publisher Confirms: o RabbitMQ confirma (ack) que RECEBEU e guardou a mensagem.
                    // Com o "tracking" ligado, o BasicPublishAsync só termina depois da confirmação
                    // e lança exceção se o broker recusar. Sem isso, a mensagem poderia se perder em silêncio.
                    _canal = await conexaoAberta.CreateChannelAsync(
                        new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
                        limite.Token);
                }

                await _canal.BasicPublishAsync(
                    exchange: RotasMensageria.ExchangeEventos,
                    routingKey: chaveRoteamento,
                    mandatory: false,
                    basicProperties: propriedades,
                    body: corpo,
                    cancellationToken: limite.Token);
            }
            finally
            {
                _trava.Release();
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"Não foi possível publicar {propriedades.Type} em {opcoes.Value.TimeoutPublicacaoSegundos}s: o RabbitMQ está indisponível?");
        }

        logger.LogInformation("Evento {Tipo} publicado com routing key '{Chave}' (MessageId {MessageId})",
            propriedades.Type, chaveRoteamento, propriedades.MessageId);
    }

    public async ValueTask DisposeAsync()
    {
        if (_canal is not null) await _canal.DisposeAsync();
        _trava.Dispose();
    }
}
