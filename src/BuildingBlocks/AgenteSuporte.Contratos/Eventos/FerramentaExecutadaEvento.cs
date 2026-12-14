namespace AgenteSuporte.Contratos.Eventos;

/// <summary>
/// Publicado pelo serviço do Agente toda vez que o LLM chama uma ferramenta (tool calling).
/// Antes isso era só um log no console; agora vira um evento que o serviço de Auditoria guarda.
/// </summary>
public sealed record FerramentaExecutadaEvento(
    string Ferramenta,
    string Argumentos,
    bool Sucesso,
    long DuracaoMs,
    DateTime OcorridoEmUtc);
