// =====================================================================================
//  API GATEWAY  (http://localhost:5000)
//
//  /api/agente/**   →  Agente.Api   (http://localhost:5101)
//  /api/tickets/**  →  Tickets.Api  (http://localhost:5102)
//
//  As rotas ficam no appsettings.json (seção "ReverseProxy"): adicionar um microserviço novo
//  é só configuração, sem recompilar o Gateway.
// =====================================================================================
var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    servico = "AgenteSuporte.Gateway",
    rotas = new[] { "/api/agente/**", "/api/tickets/**" }
}));

app.MapReverseProxy();

app.Run();
