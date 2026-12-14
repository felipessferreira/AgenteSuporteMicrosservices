// =====================================================================================
//  WORKER DE NOTIFICAÇÕES
//  Não expõe HTTP. Só consome a fila "notificacoes.ticket-aberto" do RabbitMQ.
// =====================================================================================
using AgenteSuporte.Mensageria;
using AgenteSuporte.Notificacoes.Worker.Consumidores;
using AgenteSuporte.Notificacoes.Worker.Notificacao;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddMensageriaRabbitMq(builder.Configuration);
builder.Services.AddScoped<INotificador, NotificadorLog>();
builder.Services.AddHostedService<ConsumidorTicketAberto>();

builder.Build().Run();
