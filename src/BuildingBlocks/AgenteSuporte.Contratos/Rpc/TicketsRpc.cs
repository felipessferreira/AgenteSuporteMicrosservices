namespace AgenteSuporte.Contratos.Rpc;

// COMANDOS / CONSULTAS via RPC (request/reply) sobre RabbitMQ.
// Diferente do evento, aqui o Agente PRECISA da resposta (ex.: o número do ticket aberto)
// para continuar a conversa com o usuário. Por isso usamos o padrão Request/Reply:
// a requisição leva "ReplyTo" (fila de resposta) e "CorrelationId" (para casar pergunta e resposta).

/// <summary>Pede ao serviço de Tickets que abra um ticket.</summary>
/// <param name="Prioridade">Texto ("Baixa", "Media", "Alta", "Critica"): contratos não compartilham enums
/// de domínio, para que cada serviço evolua o próprio modelo sem quebrar o outro.</param>
public sealed record AbrirTicketRequisicao(string Titulo, string Descricao, string Prioridade);

public sealed record ConsultarTicketRequisicao(int Id);

public sealed record ListarTicketsAbertosRequisicao(int Limite);

/// <summary>Representação do ticket que sai do serviço de Tickets (nunca a entidade de domínio).</summary>
public sealed record TicketResposta(
    int Id,
    string Titulo,
    string Descricao,
    string Prioridade,
    string Status,
    DateTime AbertoEmUtc,
    string? Solucao);
