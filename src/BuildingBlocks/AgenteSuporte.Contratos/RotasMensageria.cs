namespace AgenteSuporte.Contratos;

/// <summary>
/// Nomes de exchanges e chaves de roteamento (routing keys) do RabbitMQ.
/// Ficam no contrato porque produtor e consumidor PRECISAM concordar com esses nomes.
///
/// Conceitos do RabbitMQ (resumo para explicar):
/// - Producer publica a mensagem em uma EXCHANGE, nunca direto numa fila.
/// - A exchange decide para quais FILAS copiar a mensagem, olhando a ROUTING KEY e os BINDINGS.
/// - Consumer lê de uma FILA e confirma (ACK) quando terminou de processar.
/// </summary>
public static class RotasMensageria
{
    /// <summary>
    /// Exchange do tipo TOPIC para eventos de negócio (pub/sub).
    /// Topic permite curingas no binding: "ticket.*" (uma palavra) ou "#" (qualquer coisa).
    /// </summary>
    public const string ExchangeEventos = "agente-suporte.eventos";

    /// <summary>
    /// Exchange do tipo DIRECT para comandos request/reply (RPC): a routing key é exatamente o nome da fila.
    /// </summary>
    public const string ExchangeRpc = "agente-suporte.rpc";

    /// <summary>
    /// Dead Letter Exchange (DLX): para onde vão as mensagens que falharam depois de todas as tentativas.
    /// Cada fila de consumo tem uma fila irmã "&lt;fila&gt;.dlq" para análise posterior.
    /// </summary>
    public const string ExchangeDeadLetter = "agente-suporte.dlx";

    /// <summary>Routing keys dos eventos. Padrão: &lt;contexto&gt;.&lt;fato-no-passado&gt;.</summary>
    public static class Eventos
    {
        public const string TicketAberto = "ticket.aberto";
        public const string FerramentaExecutada = "agente.ferramenta.executada";
    }

    /// <summary>Filas de RPC atendidas pelo serviço de Tickets.</summary>
    public static class Rpc
    {
        public const string AbrirTicket = "tickets.rpc.abrir";
        public const string ConsultarTicket = "tickets.rpc.consultar";
        public const string ListarTicketsAbertos = "tickets.rpc.listar-abertos";
    }
}
