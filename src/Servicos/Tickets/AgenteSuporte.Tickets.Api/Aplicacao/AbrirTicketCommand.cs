using AgenteSuporte.Tickets.Domain.Tickets;

namespace AgenteSuporte.Tickets.Api.Aplicacao;

/// <param name="Origem">Quem pediu: "Agente" (via RabbitMQ) ou "Api" (via REST). Vai no evento.</param>
public sealed record AbrirTicketCommand(string Titulo, string Descricao, Prioridade Prioridade, string Origem);
