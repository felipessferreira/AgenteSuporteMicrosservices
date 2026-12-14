using AgenteSuporte.Contratos.Rpc;
using AgenteSuporte.Mensageria.Rpc;

namespace AgenteSuporte.Agente.Api.Tickets;

/// <summary>
/// O que o Agente precisa do serviço de Tickets, escrito na linguagem do Agente.
/// O plugin depende desta interface, e não do RabbitMQ: se amanhã a comunicação virar
/// HTTP ou gRPC, só a implementação muda (Inversão de Dependência).
/// </summary>
public interface IClienteTickets
{
    Task<RespostaRpc<TicketResposta>> AbrirAsync(string titulo, string descricao, PrioridadeTicket prioridade, CancellationToken ct = default);
    Task<RespostaRpc<TicketResposta>> ConsultarAsync(int id, CancellationToken ct = default);
    Task<RespostaRpc<IReadOnlyList<TicketResposta>>> ListarAbertosAsync(int limite, CancellationToken ct = default);
}
