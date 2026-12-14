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
    async (string sessaoId, EnviarMensagemRequest request, IAgenteSuporte agente, CancellationToken ct) =>
    {
        if (string.IsNullOrWhiteSpace(request.Mensagem))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["mensagem"] = ["A mensagem é obrigatória."]
            });

        var resposta = await agente.ConversarAsync(sessaoId, request.Mensagem, ct);
        return Results.Ok(resposta);
    });

app.MapHealthChecks("/health");

app.Run();

public sealed record EnviarMensagemRequest(string Mensagem);
