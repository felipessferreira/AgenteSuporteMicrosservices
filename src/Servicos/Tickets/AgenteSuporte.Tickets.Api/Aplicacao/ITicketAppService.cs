using AgenteSuporte.Contratos.Rpc;

namespace AgenteSuporte.Tickets.Api.Aplicacao;

/// <summary>
/// Casos de uso de tickets. Usados pela API REST E pelos servidores RPC (pedidos do Agente):
/// a mesma regra serve para humanos e para a IA, independente do "canal" de entrada.
/// </summary>
public interface ITicketAppService
{
    Task<TicketResposta> AbrirAsync(AbrirTicketCommand comando, CancellationToken ct = default);
    Task<TicketResposta?> ObterAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<TicketResposta>> ListarAbertosAsync(int limite, CancellationToken ct = default);
}
