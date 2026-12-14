using System.ClientModel;
using System.ClientModel.Primitives;
using AgenteSuporte.Agente.Api.Agente;
using AgenteSuporte.Agente.Api.Conhecimento;
using AgenteSuporte.Agente.Api.IA;
using AgenteSuporte.Agente.Api.IA.Configuracao;
using AgenteSuporte.Agente.Api.IA.Filtros;
using AgenteSuporte.Agente.Api.IA.Historico;
using AgenteSuporte.Agente.Api.IA.Plugins;
using AgenteSuporte.Agente.Api.Tickets;
using Microsoft.SemanticKernel;
using OpenAI;

namespace AgenteSuporte.Agente.Api;

/// <summary>
/// Composição do DI do serviço do Agente, separada em blocos para o Program.cs ficar legível.
/// </summary>
internal static class ConfiguracaoServicos
{
    /// <summary>RAG: base de conhecimento em memória a partir dos arquivos .md.</summary>
    public static IServiceCollection AddBaseConhecimento(this IServiceCollection services, IConfiguration configuracao)
    {
        services.Configure<OpcoesBaseConhecimento>(configuracao.GetSection(OpcoesBaseConhecimento.Secao));
        services.AddSingleton<IBaseConhecimento, BaseConhecimentoEmMemoria>();
        return services;
    }

    /// <summary>Cliente do microserviço de Tickets (via RabbitMQ RPC).</summary>
    public static IServiceCollection AddClienteTickets(this IServiceCollection services)
    {
        services.AddSingleton<IClienteTickets, ClienteTicketsRabbitMq>();
        return services;
    }

    /// <summary>Semantic Kernel + provedor de LLM + plugins + filtro de auditoria.</summary>
    public static IServiceCollection AddAgenteIA(this IServiceCollection services, IConfiguration configuracao)
    {
        var opcoes = configuracao.GetSection(OpcoesIA.Secao).Get<OpcoesIA>()
            ?? throw new InvalidOperationException("Seção 'IA' não configurada.");

        if (string.IsNullOrWhiteSpace(opcoes.ApiKey) || string.IsNullOrWhiteSpace(opcoes.Modelo))
            throw new InvalidOperationException("Configure IA:Modelo e IA:ApiKey (use User Secrets: botão direito no projeto > Manage User Secrets).");

        var kernelBuilder = services.AddKernel();

        switch (opcoes.Provedor)
        {
            case "AzureOpenAI":
                if (string.IsNullOrWhiteSpace(opcoes.Endpoint))
                    throw new InvalidOperationException("Configure IA:Endpoint para Azure OpenAI.");
                kernelBuilder.AddAzureOpenAIChatCompletion(
                    deploymentName: opcoes.Modelo, endpoint: opcoes.Endpoint, apiKey: opcoes.ApiKey);
                services.AddSingleton<IFabricaConfiguracaoExecucao, FabricaConfiguracaoOpenAI>();
                break;

            case "OpenAI":
                kernelBuilder.AddOpenAIChatCompletion(modelId: opcoes.Modelo, apiKey: opcoes.ApiKey);
                services.AddSingleton<IFabricaConfiguracaoExecucao, FabricaConfiguracaoOpenAI>();
                break;

            // Qualquer provedor que exponha a API no formato da OpenAI: Gemini, Ollama, GitHub Models, Groq...
            case "OpenAICompativel":
                if (string.IsNullOrWhiteSpace(opcoes.Endpoint))
                    throw new InvalidOperationException("Configure IA:Endpoint para o provedor compatível com OpenAI.");

                var cliente = new OpenAIClient(
                    new ApiKeyCredential(opcoes.ApiKey),
                    new OpenAIClientOptions
                    {
                        Endpoint = new Uri(opcoes.Endpoint),
                        // FALHAR RÁPIDO: com o provedor sobrecarregado, é melhor avisar o usuário em segundos
                        // do que deixá-lo esperando minutos até o Gateway desistir (HTTP 504).
                        NetworkTimeout = TimeSpan.FromSeconds(opcoes.TimeoutSegundos),
                        RetryPolicy = new ClientRetryPolicy(maxRetries: opcoes.MaximoNovasTentativas)
                    });

                kernelBuilder.AddOpenAIChatCompletion(modelId: opcoes.Modelo, openAIClient: cliente);
                services.AddSingleton<IFabricaConfiguracaoExecucao, FabricaConfiguracaoOpenAI>();
                break;

            // Conector nativo do Gemini (ainda alpha no SK). Para Gemini com ferramentas, prefira "OpenAICompativel"
            // com Endpoint = https://generativelanguage.googleapis.com/v1beta/openai/
            case "GoogleGemini":
                kernelBuilder.AddGoogleAIGeminiChatCompletion(modelId: opcoes.Modelo, apiKey: opcoes.ApiKey);
                services.AddSingleton<IFabricaConfiguracaoExecucao, FabricaConfiguracaoGemini>();
                break;

            default:
                throw new InvalidOperationException($"Provedor de IA '{opcoes.Provedor}' não suportado.");
        }

        // Filtros registrados no DI são aplicados automaticamente a todo Kernel criado pelo container.
        services.AddSingleton<IFunctionInvocationFilter, FiltroAuditoriaFuncoes>();

        services.AddSingleton<IHistoricoConversas, HistoricoConversasEmMemoria>();
        services.AddScoped<TicketsPlugin>();
        services.AddScoped<DocumentacaoPlugin>();
        services.AddScoped<IAgenteSuporte, AgenteSuporteSemanticKernel>();
        return services;
    }
}
