namespace AgenteSuporte.Notificacoes.Worker.Notificacao;

/// <summary>Canal de notificação (e-mail, Teams, Slack...). O consumidor não sabe qual é.</summary>
public interface INotificador
{
    Task EnviarAsync(string destino, string assunto, string mensagem, CancellationToken ct = default);
}

/// <summary>
/// Implementação de estudo: apenas escreve no log. Em produção, troque por uma que use
/// SMTP, Microsoft Graph (Teams) ou um webhook do Slack, sem mexer no consumidor.
/// </summary>
internal sealed class NotificadorLog(ILogger<NotificadorLog> logger) : INotificador
{
    public Task EnviarAsync(string destino, string assunto, string mensagem, CancellationToken ct = default)
    {
        logger.LogInformation("[NOTIFICAÇÃO → {Destino}] {Assunto}: {Mensagem}", destino, assunto, mensagem);
        return Task.CompletedTask;
    }
}
