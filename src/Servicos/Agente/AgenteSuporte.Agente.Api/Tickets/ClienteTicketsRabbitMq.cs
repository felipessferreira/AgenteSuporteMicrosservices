using AgenteSuporte.Contratos;
using AgenteSuporte.Contratos.Rpc;
using AgenteSuporte.Mensageria.Rpc;

namespace AgenteSuporte.Agente.Api.Tickets;

/// <summary>
/// Implementação que conversa com o serviço de Tickets por RPC no RabbitMQ.
/// Cada método publica um pedido numa fila "tickets.rpc.*" e espera a resposta.
/// </summary>
internal sealed class ClienteTicketsRabbitMq(IClienteRpc rpc) : IClienteTickets
{
    public Task<RespostaRpc<TicketResposta>> AbrirAsync(string titulo, string descricao, PrioridadeTicket prioridade, CancellationToken ct = default)
        => rpc.EnviarAsync<AbrirTicketRequisicao, TicketResposta>(
            RotasMensageria.Rpc.AbrirTicket, new AbrirTicketRequisicao(titulo, descricao, prioridade.ToString()), ct);

    public Task<RespostaRpc<TicketResposta>> ConsultarAsync(int id, CancellationToken ct = default)
        => rpc.EnviarAsync<ConsultarTicketRequisicao, TicketResposta>(
            RotasMensageria.Rpc.ConsultarTicket, new ConsultarTicketRequisicao(id), ct);

    public Task<RespostaRpc<IReadOnlyList<TicketResposta>>> ListarAbertosAsync(int limite, CancellationToken ct = default)
        => rpc.EnviarAsync<ListarTicketsAbertosRequisicao, IReadOnlyList<TicketResposta>>(
            RotasMensageria.Rpc.ListarTicketsAbertos, new ListarTicketsAbertosRequisicao(limite), ct);
}
