// =====================================================================================
//  MICROSERVIÇO DO AGENTE DE IA  (http://localhost:5101)
//
//  Entrada:
//    - HTTP → POST /api/agente/conversas/{sessaoId}/mensagens   (chega pelo Gateway)
//  Saídas:
//    - LLM (Azure OpenAI / OpenAI / Gemini...) via Semantic Kernel
//    - RabbitMQ RPC   → serviço de Tickets (abrir/consultar/listar)
//    - RabbitMQ evento → "agente.ferramenta.executada" (auditoria)
//
//  Este serviço NÃO tem banco de dados de tickets: quem é dono dos tickets é o serviço de Tickets.
// =====================================================================================
using AgenteSuporte.Agente.Api;
using AgenteSuporte.Agente.Api.Agente;
using AgenteSuporte.Mensageria;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<TratadorDeExcecoes>();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddMensageriaRabbitMq(builder.Configuration); // conexão, publicador, cliente RPC, health check
builder.Services.AddClienteTickets();                          // IClienteTickets → RPC no RabbitMQ
builder.Services.AddBaseConhecimento(builder.Configuration);    // RAG
builder.Services.AddAgenteIA(builder.Configuration);           // Semantic Kernel + plugins

var app = builder.Build();

app.UseExceptionHandler();

app.MapPost("/api/agente/conversas/{sessaoId}/mensagens",
    async (string sessaoId, EnviarMensagemRequest request, IAgenteSuporte agente, ILogger<Program> logger, CancellationToken ct) =>
    {
        if (string.IsNullOrWhiteSpace(request.Mensagem))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["mensagem"] = ["A mensagem é obrigatória."]
            });

        try
        {
            var resposta = await agente.ConversarAsync(sessaoId, request.Mensagem, ct);
            return Results.Ok(resposta);
        }
        catch (FalhaProvedorIAException ex)
        {
            // Falha do LLM é um erro ESPERADO (provedor fora do ar, cota, chave...), então é tratada aqui mesmo.
            // Se a exceção "escapasse" do endpoint, o Visual Studio pararia nela ao depurar (Exception User-Unhandled)
            // e congelaria TODOS os serviços da sessão de debug, deixando a tela em "Pensando…".
            logger.LogError(ex, "Falha no provedor de IA. Resposta do provedor: {Detalhes}", ex.DetalhesTecnicos);
            return Results.Problem(title: "Falha no provedor de IA", detail: ex.Message, statusCode: StatusCodes.Status502BadGateway);
        }
    });

app.MapHealthChecks("/health");

app.Run();

public sealed record EnviarMensagemRequest(string Mensagem);
