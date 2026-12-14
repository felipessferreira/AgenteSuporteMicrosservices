namespace AgenteSuporte.Mensageria.Rpc;

/// <summary>
/// "Envelope" de toda resposta RPC. Exceções NÃO atravessam a rede: se o serviço remoto
/// rejeitar o pedido (ex.: título curto demais), ele responde Sucesso = false com o motivo.
/// </summary>
public sealed record RespostaRpc<T>(bool Sucesso, T? Dados, string? Erro)
{
    public static RespostaRpc<T> Ok(T dados) => new(true, dados, null);
    public static RespostaRpc<T> Falha(string erro) => new(false, default, erro);
}
