// =====================================================================================
//  MICROSERVIÇO DE TICKETS  (http://localhost:5102)
//
//  Entradas:
//    - HTTP REST  → /api/tickets          (chamado pelo Gateway / front-end)
//    - RabbitMQ   → filas tickets.rpc.*   (pedidos do serviço do Agente, padrão RPC)
//  Saídas:
//    - SQL Server (banco próprio "AgenteSuporte_Tickets")
//    - RabbitMQ   → evento "ticket.aberto" na exchange agente-suporte.eventos
// =====================================================================================
using AgenteSuporte.Contratos.Rpc;
using AgenteSuporte.Mensageria;
using AgenteSuporte.Tickets.Api;
using AgenteSuporte.Tickets.Api.Aplicacao;
using AgenteSuporte.Tickets.Api.Infraestrutura.Persistencia;
using AgenteSuporte.Tickets.Api.Mensageria;
using AgenteSuporte.Tickets.Domain.Comum;
using AgenteSuporte.Tickets.Domain.Tickets;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ---- Tratamento de erros padronizado (ProblemDetails) ----
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<TratadorDeExcecoes>();

// ---- Persistência: banco EXCLUSIVO deste serviço ----
var connectionString = builder.Configuration.GetConnectionString("TicketsDb")
    ?? throw new InvalidOperationException("ConnectionStrings:TicketsDb não configurada.");
builder.Services.AddDbContext<TicketsDbContext>(o => o.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));
builder.Services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<TicketsDbContext>());
builder.Services.AddScoped<ITicketRepository, TicketRepository>();

// ---- Casos de uso ----
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ITicketAppService, TicketAppService>();

// ---- Mensageria: conexão RabbitMQ, publicador de eventos e health check ----
builder.Services.AddMensageriaRabbitMq(builder.Configuration);

// ---- Servidores RPC: cada um é um BackgroundService escutando uma fila ----
builder.Services.AddHostedService<ServidorRpcAbrirTicket>();
builder.Services.AddHostedService<ServidorRpcConsultarTicket>();
builder.Services.AddHostedService<ServidorRpcListarTicketsAbertos>();

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
    await app.CriarBancoSeNecessarioAsync();

// ---- Endpoints REST ----
var tickets = app.MapGroup("/api/tickets");

tickets.MapGet("/", async (ITicketAppService servico, CancellationToken ct)
    => Results.Ok(await servico.ListarAbertosAsync(50, ct)));

tickets.MapGet("/{id:int}", async (int id, ITicketAppService servico, CancellationToken ct)
    => await servico.ObterAsync(id, ct) is { } ticket ? Results.Ok(ticket) : Results.NotFound());

// Abrir pela REST também publica o evento "ticket.aberto" (Origem = "Api").
tickets.MapPost("/", async (AbrirTicketRequisicao requisicao, ITicketAppService servico, CancellationToken ct) =>
{
    if (!Enum.TryParse<Prioridade>(requisicao.Prioridade, ignoreCase: true, out var prioridade))
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["prioridade"] = ["Use Baixa, Media, Alta ou Critica."]
        });

    var ticket = await servico.AbrirAsync(new AbrirTicketCommand(requisicao.Titulo, requisicao.Descricao, prioridade, "Api"), ct);
    return Results.Created($"/api/tickets/{ticket.Id}", ticket);
});

// ---- Saúde do serviço (inclui a conexão com o RabbitMQ) ----
app.MapHealthChecks("/health");

app.Run();
