namespace AgenteSuporte.Mensageria;

/// <summary>
/// Configuração lida da seção "RabbitMq" do appsettings.json (padrão Options do .NET).
/// </summary>
public sealed class OpcoesRabbitMq
{
    public const string Secao = "RabbitMq";

    // 127.0.0.1 em vez de "localhost": no Windows, "localhost" pode resolver primeiro para IPv6 (::1),
    // e a ponte de portas do Docker Desktop/WSL às vezes derruba essas conexões.
    public string Host { get; set; } = "127.0.0.1";

    /// <summary>5672 = porta AMQP (aplicações). A 15672 é só a tela de administração web.</summary>
    public int Porta { get; set; } = 5672;

    public string Usuario { get; set; } = "agente";
    public string Senha { get; set; } = "agente123";
    public string VirtualHost { get; set; } = "/";

    /// <summary>Aparece na tela "Connections" do RabbitMQ: ajuda a saber qual serviço é qual.</summary>
    public string NomeAplicacao { get; set; } = "agente-suporte";

    /// <summary>Quanto tempo o cliente RPC espera a resposta antes de desistir.</summary>
    public int TimeoutRpcSegundos { get; set; } = 15;

    /// <summary>Quanto tempo o publicador espera para conseguir publicar um evento (conexão + confirmação).</summary>
    public int TimeoutPublicacaoSegundos { get; set; } = 10;

    /// <summary>Quantas vezes um consumidor tenta processar um evento antes de mandá-lo para a DLQ.</summary>
    public int MaximoTentativas { get; set; } = 3;
}
