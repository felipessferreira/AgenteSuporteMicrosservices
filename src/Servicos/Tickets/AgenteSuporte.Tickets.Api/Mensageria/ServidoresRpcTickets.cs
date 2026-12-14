using AgenteSuporte.Contratos;
using AgenteSuporte.Contratos.Rpc;
using AgenteSuporte.Mensageria;
using AgenteSuporte.Mensageria.Rpc;
using AgenteSuporte.Tickets.Api.Aplicacao;
using AgenteSuporte.Tickets.Domain.Comum;
using AgenteSuporte.Tickets.Domain.Tickets;

namespace AgenteSuporte.Tickets.Api.Mensageria;

// Os "servidores RPC" são ADAPTADORES finos (como os endpoints REST): recebem a mensagem do RabbitMQ,
// chamam o caso de uso e devolvem a resposta. Nenhuma regra de negócio mora aqui.
// Cada classe atende UMA fila e roda em segundo plano (BackgroundService) dentro deste serviço.

/// <summary>Fila "tickets.rpc.abrir": o Agente pede para abrir um ticket.</summary>
internal sealed class ServidorRpcAbrirTicket(ConexaoRabbitMq conexao, IServiceScopeFactory escopos, ILogger<ServidorRpcAbrirTicket> logger)
    : ServidorRpcBase<AbrirTicketRequisicao, TicketResposta>(conexao, escopos, logger)
{
    protected override string Fila => RotasMensageria.Rpc.AbrirTicket;

    protected override async Task<RespostaRpc<TicketResposta>> ProcessarAsync(
        AbrirTicketRequisicao requisicao, IServiceProvider servicos, CancellationToken ct)
    {
        // O contrato traz a prioridade como texto; aqui ela vira o enum do NOSSO domínio.
        if (!Enum.TryParse<Prioridade>(requisicao.Prioridade, ignoreCase: true, out var prioridade))
            return RespostaRpc<TicketResposta>.Falha($"Prioridade '{requisicao.Prioridade}' inválida. Use Baixa, Media, Alta ou Critica.");

        try
        {
            var tickets = servicos.GetRequiredService<ITicketAppService>();
            var ticket = await tickets.AbrirAsync(new AbrirTicketCommand(requisicao.Titulo, requisicao.Descricao, prioridade, "Agente"), ct);
            return RespostaRpc<TicketResposta>.Ok(ticket);
        }
        catch (DomainException ex)
        {
            // Erro de negócio volta como resposta (o LLM lê e pode corrigir os dados sozinho).
            return RespostaRpc<TicketResposta>.Falha(ex.Message);
        }
    }
}

/// <summary>Fila "tickets.rpc.consultar".</summary>
internal sealed class ServidorRpcConsultarTicket(ConexaoRabbitMq conexao, IServiceScopeFactory escopos, ILogger<ServidorRpcConsultarTicket> logger)
    : ServidorRpcBase<ConsultarTicketRequisicao, TicketResposta>(conexao, escopos, logger)
{
    protected override string Fila => RotasMensageria.Rpc.ConsultarTicket;

    protected override async Task<RespostaRpc<TicketResposta>> ProcessarAsync(
        ConsultarTicketRequisicao requisicao, IServiceProvider servicos, CancellationToken ct)
    {
        var ticket = await servicos.GetRequiredService<ITicketAppService>().ObterAsync(requisicao.Id, ct);
        return ticket is null
            ? RespostaRpc<TicketResposta>.Falha($"Ticket #{requisicao.Id} não encontrado.")
            : RespostaRpc<TicketResposta>.Ok(ticket);
    }
}

/// <summary>Fila "tickets.rpc.listar-abertos".</summary>
internal sealed class ServidorRpcListarTicketsAbertos(ConexaoRabbitMq conexao, IServiceScopeFactory escopos, ILogger<ServidorRpcListarTicketsAbertos> logger)
    : ServidorRpcBase<ListarTicketsAbertosRequisicao, IReadOnlyList<TicketResposta>>(conexao, escopos, logger)
{
    protected override string Fila => RotasMensageria.Rpc.ListarTicketsAbertos;

    protected override async Task<RespostaRpc<IReadOnlyList<TicketResposta>>> ProcessarAsync(
        ListarTicketsAbertosRequisicao requisicao, IServiceProvider servicos, CancellationToken ct)
    {
        var lista = await servicos.GetRequiredService<ITicketAppService>().ListarAbertosAsync(requisicao.Limite, ct);
        return RespostaRpc<IReadOnlyList<TicketResposta>>.Ok(lista);
    }
}
