using System.Text.Json;
using AgenteSuporte.Mensageria;
using AgenteSuporte.Mensageria.Consumo;

namespace AgenteSuporte.Auditoria.Worker.Registro;

/// <summary>Onde os eventos auditados são guardados.</summary>
public interface IRegistroAuditoria
{
    Task RegistrarAsync(ContextoMensagem contexto, JsonElement evento, CancellationToken ct = default);
}

/// <summary>
/// Grava um evento por linha em "auditoria-eventos.jsonl" (formato JSON Lines: fácil de ler e de importar).
/// Em produção, isso iria para um banco, Elasticsearch ou Application Insights.
/// </summary>
internal sealed class RegistroAuditoriaArquivo : IRegistroAuditoria
{
    private static readonly SemaphoreSlim Trava = new(1, 1);
    private readonly string _caminho;
    private readonly ILogger<RegistroAuditoriaArquivo> _logger;

    public RegistroAuditoriaArquivo(IConfiguration configuracao, ILogger<RegistroAuditoriaArquivo> logger)
    {
        _caminho = Path.Combine(AppContext.BaseDirectory, configuracao["Auditoria:Arquivo"] ?? "auditoria-eventos.jsonl");
        _logger = logger;
    }

    public async Task RegistrarAsync(ContextoMensagem contexto, JsonElement evento, CancellationToken ct = default)
    {
        var linha = JsonSerializer.Serialize(new
        {
            recebidoEmUtc = DateTime.UtcNow,
            routingKey = contexto.ChaveRoteamento,
            tipo = contexto.Tipo,
            messageId = contexto.MessageId,
            evento
        }, SerializadorMensagens.Opcoes);

        await Trava.WaitAsync(ct);
        try
        {
            await File.AppendAllTextAsync(_caminho, linha + Environment.NewLine, ct);
        }
        finally
        {
            Trava.Release();
        }

        _logger.LogInformation("[AUDITORIA] {RoutingKey} ({Tipo}) {Evento}", contexto.ChaveRoteamento, contexto.Tipo, evento.GetRawText());
    }
}
