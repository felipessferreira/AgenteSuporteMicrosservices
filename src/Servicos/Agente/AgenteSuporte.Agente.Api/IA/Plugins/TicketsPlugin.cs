using System.ComponentModel;
using AgenteSuporte.Agente.Api.Tickets;
using AgenteSuporte.Mensageria.Rpc;
using Microsoft.SemanticKernel;

namespace AgenteSuporte.Agente.Api.IA.Plugins;

/// <summary>
/// Plugin = conjunto de ferramentas (tool calling) que o LLM pode decidir chamar.
/// As [Description] são lidas pelo modelo: são, na prática, o prompt de cada ferramenta.
///
/// MUDANÇA EM RELAÇÃO AO MONÓLITO: antes o plugin chamava o caso de uso e o banco no mesmo processo.
/// Agora ele chama IClienteTickets, que envia um pedido RPC pelo RabbitMQ para o microserviço de Tickets.
/// Para o LLM nada mudou: as ferramentas têm o mesmo nome e os mesmos parâmetros.
/// </summary>
public sealed class TicketsPlugin(IClienteTickets tickets)
{
    [KernelFunction("abrir_ticket")]
    [Description("Abre um ticket de suporte no sistema. Use SOMENTE depois que o usuário confirmar explicitamente que deseja abrir o ticket.")]
    public async Task<ResultadoFerramenta> AbrirTicketAsync(
        [Description("Título curto e objetivo do problema (5 a 150 caracteres).")] string titulo,
        [Description("Descrição detalhada: o que aconteceu, passos para reproduzir e impacto.")] string descricao,
        [Description("Prioridade do ticket: Baixa, Media, Alta ou Critica.")] PrioridadeTicket prioridade,
        CancellationToken ct = default)
    {
        var resposta = await tickets.AbrirAsync(titulo, descricao, prioridade, ct);
        return Converter(resposta, t => $"Ticket #{t.Id} aberto com sucesso.");
    }

    [KernelFunction("consultar_ticket")]
    [Description("Consulta os detalhes e o status de um ticket pelo número.")]
    public async Task<ResultadoFerramenta> ConsultarTicketAsync(
        [Description("Número do ticket.")] int id,
        CancellationToken ct = default)
        => Converter(await tickets.ConsultarAsync(id, ct));

    [KernelFunction("listar_tickets_abertos")]
    [Description("Lista os tickets abertos, ordenados da maior para a menor prioridade.")]
    public async Task<ResultadoFerramenta> ListarTicketsAbertosAsync(
        [Description("Quantidade máxima de tickets a retornar (1 a 20).")] int limite = 10,
        CancellationToken ct = default)
        => Converter(await tickets.ListarAbertosAsync(Math.Clamp(limite, 1, 20), ct), l => $"{l.Count} ticket(s) aberto(s).");

    /// <summary>
    /// Traduz a resposta do outro serviço para o formato que o LLM entende.
    /// Falha (regra de negócio, timeout, serviço fora do ar) vira texto claro: o modelo explica ao usuário
    /// ou corrige os argumentos e tenta de novo.
    /// </summary>
    private static ResultadoFerramenta Converter<T>(RespostaRpc<T> resposta, Func<T, string>? mensagemSucesso = null)
        => resposta.Sucesso && resposta.Dados is { } dados
            ? ResultadoFerramenta.Ok(dados, mensagemSucesso?.Invoke(dados) ?? "OK")
            : ResultadoFerramenta.Falha(resposta.Erro ?? "Falha desconhecida no serviço de tickets.");
}
