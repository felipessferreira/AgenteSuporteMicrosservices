namespace AgenteSuporte.Mensageria.Consumo;

/// <summary>Metadados da mensagem recebida, além do corpo (o evento em si).</summary>
public sealed record ContextoMensagem(
    string ChaveRoteamento,
    string? MessageId,
    string? Tipo,
    int Tentativa);
