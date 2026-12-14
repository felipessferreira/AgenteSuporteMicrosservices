namespace AgenteSuporte.Mensageria.Rpc;

/// <summary>
/// Envia uma requisição para outro serviço via RabbitMQ e AGUARDA a resposta (request/reply).
/// Para quem chama, parece uma chamada de método assíncrona comum.
/// </summary>
public interface IClienteRpc
{
    /// <param name="fila">Fila do serviço que atende o pedido (ex.: RotasMensageria.Rpc.AbrirTicket).</param>
    Task<RespostaRpc<TResposta>> EnviarAsync<TRequisicao, TResposta>(string fila, TRequisicao requisicao, CancellationToken ct = default)
        where TRequisicao : notnull;
}
