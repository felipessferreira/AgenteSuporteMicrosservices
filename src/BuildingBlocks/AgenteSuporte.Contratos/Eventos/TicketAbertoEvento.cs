namespace AgenteSuporte.Contratos.Eventos;

/// <summary>
/// EVENTO: um fato que JÁ aconteceu (por isso o nome no passado: "Aberto").
/// Publicado pelo serviço de Tickets; quem quiser reagir (Notificações, Auditoria...) assina.
/// O publicador não sabe quem são os consumidores: isso é o desacoplamento do pub/sub.
/// </summary>
/// <param name="Origem">"Agente" quando foi o LLM que abriu, "Api" quando veio pela REST.</param>
public sealed record TicketAbertoEvento(
    int TicketId,
    string Titulo,
    string Prioridade,
    DateTime AbertoEmUtc,
    string Origem);
