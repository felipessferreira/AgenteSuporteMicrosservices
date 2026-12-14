namespace AgenteSuporte.Agente.Api.IA;

public sealed class OpcoesIA
{
    public const string Secao = "IA";

    /// <summary>"AzureOpenAI", "OpenAI" ou "OpenAICompativel" (Gemini, Ollama, GitHub Models...).</summary>
    public string Provedor { get; set; } = "OpenAICompativel";

    /// <summary>Nome do deployment (Azure) ou do modelo (OpenAI), ex.: gpt-4o-mini.</summary>
    public string Modelo { get; set; } = string.Empty;

    /// <summary>Obrigatório para Azure OpenAI e para provedores compatíveis com OpenAI.</summary>
    public string? Endpoint { get; set; }

    /// <summary>Nunca versione: use dotnet user-secrets ou variável de ambiente IA__ApiKey.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Tempo máximo de CADA tentativa de chamada ao LLM. Precisa caber, com as novas tentativas,
    /// dentro do timeout do Gateway (2 minutos): senão o usuário recebe 504 em vez de uma mensagem clara.
    /// </summary>
    public int TimeoutSegundos { get; set; } = 45;

    /// <summary>
    /// Quantas vezes o cliente tenta DE NOVO quando o provedor responde 429/5xx (ex.: "modelo sobrecarregado").
    /// O padrão do SDK da OpenAI é 3, com espera crescente: somado, isso pode passar de vários minutos.
    /// </summary>
    public int MaximoNovasTentativas { get; set; } = 1;
}
