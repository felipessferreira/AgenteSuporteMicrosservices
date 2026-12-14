using AgenteSuporte.Contratos.Rpc;
using AgenteSuporte.Tickets.Domain.Tickets;

namespace AgenteSuporte.Tickets.Api.Aplicacao;

/// <summary>
/// Converte a entidade de domínio no contrato público. A entidade NUNCA sai do serviço:
/// se mudarmos a classe Ticket, os outros serviços não quebram.
/// </summary>
internal static class TicketMapeamento
{
    public static TicketResposta ParaResposta(this Ticket t) => new(
        t.Id, t.Titulo, t.Descricao, t.Prioridade.ToString(), t.Status.ToString(), t.AbertoEmUtc, t.Solucao);
}
