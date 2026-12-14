// =====================================================================================
//  WORKER DE AUDITORIA
//  Não expõe HTTP. Consome a fila "auditoria.todos-eventos" (binding "#": todos os eventos)
//  e grava cada evento em bin/.../auditoria-eventos.jsonl
// =====================================================================================
using AgenteSuporte.Auditoria.Worker.Consumidores;
using AgenteSuporte.Auditoria.Worker.Registro;
using AgenteSuporte.Mensageria;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddMensageriaRabbitMq(builder.Configuration);
builder.Services.AddSingleton<IRegistroAuditoria, RegistroAuditoriaArquivo>();
builder.Services.AddHostedService<ConsumidorTodosEventos>();

builder.Build().Run();
