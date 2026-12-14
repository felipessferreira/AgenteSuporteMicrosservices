namespace AgenteSuporte.Agente.Api.Tickets;

/// <summary>
/// Cópia LOCAL das prioridades, só para o LLM enxergar os valores válidos no schema da ferramenta.
/// Microserviços não compartilham o domínio uns dos outros: no fio (RabbitMQ) a prioridade viaja
/// como texto e quem valida de verdade é o serviço de Tickets.
/// </summary>
public enum PrioridadeTicket
{
    Baixa,
    Media,
    Alta,
    Critica
}
