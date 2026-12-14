using AgenteSuporte.Contratos;
using AgenteSuporte.Contratos.Eventos;
using AgenteSuporte.Contratos.Rpc;
using AgenteSuporte.Mensageria.Publicacao;
using AgenteSuporte.Tickets.Domain.Comum;
using AgenteSuporte.Tickets.Domain.Tickets;

namespace AgenteSuporte.Tickets.Api.Aplicacao;

public sealed class TicketAppService(
    ITicketRepository repositorio,
    IUnitOfWork unitOfWork,
    IPublicadorEventos publicador,
    TimeProvider relogio,
    ILogger<TicketAppService> logger) : ITicketAppService
{
    private const int LimiteMaximo = 50;

    public async Task<TicketResposta> AbrirAsync(AbrirTicketCommand comando, CancellationToken ct = default)
    {
        // 1) Regra de negócio: está no agregado (lança DomainException se inválido).
        var ticket = Ticket.Abrir(comando.Titulo, comando.Descricao, comando.Prioridade, relogio.GetUtcNow().UtcDateTime);

        // 2) Persiste no banco DESTE serviço.
        await repositorio.AdicionarAsync(ticket, ct);
        await unitOfWork.SalvarAlteracoesAsync(ct);

        // 3) Avisa o resto do sistema que um ticket foi aberto (pub/sub).
        await PublicarTicketAbertoAsync(ticket, comando.Origem, ct);

        return ticket.ParaResposta();
    }

    public async Task<TicketResposta?> ObterAsync(int id, CancellationToken ct = default)
        => (await repositorio.ObterPorIdAsync(id, ct))?.ParaResposta();

    public async Task<IReadOnlyList<TicketResposta>> ListarAbertosAsync(int limite, CancellationToken ct = default)
    {
        var tickets = await repositorio.ListarAbertosAsync(Math.Clamp(limite, 1, LimiteMaximo), ct);
        return tickets.Select(t => t.ParaResposta()).ToList();
    }

    /// <summary>
    /// ATENÇÃO, ponto clássico de entrevista: "dual write". Salvamos no banco e DEPOIS publicamos no RabbitMQ.
    /// Se o RabbitMQ estiver fora neste instante, o ticket existe mas o evento se perde.
    /// Aqui apenas registramos o erro (o ticket foi criado, então não faz sentido devolver falha e
    /// arriscar o agente abrir um duplicado). A solução robusta é o padrão TRANSACTIONAL OUTBOX:
    /// gravar o evento numa tabela "Outbox" na MESMA transação do ticket e um worker publicar depois.
    /// </summary>
    private async Task PublicarTicketAbertoAsync(Ticket ticket, string origem, CancellationToken ct)
    {
        var evento = new TicketAbertoEvento(ticket.Id, ticket.Titulo, ticket.Prioridade.ToString(), ticket.AbertoEmUtc, origem);
        try
        {
            await publicador.PublicarAsync(evento, RotasMensageria.Eventos.TicketAberto, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Ticket #{Id} salvo, mas o evento TicketAberto NÃO foi publicado (veja: padrão Outbox).", ticket.Id);
        }
    }
}
