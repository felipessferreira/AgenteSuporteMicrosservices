using AgenteSuporte.Contratos;
using AgenteSuporte.Contratos.Eventos;
using AgenteSuporte.Mensageria;
using AgenteSuporte.Mensageria.Consumo;
using AgenteSuporte.Notificacoes.Worker.Notificacao;
using Microsoft.Extensions.Options;

namespace AgenteSuporte.Notificacoes.Worker.Consumidores;

/// <summary>
/// Reage ao evento "ticket.aberto".
///
/// Fila própria: "notificacoes.ticket-aberto". O serviço de Auditoria tem OUTRA fila ligada ao
/// mesmo evento, então cada um recebe a SUA cópia (pub/sub). Se este worker estiver desligado,
/// as mensagens esperam na fila e são processadas quando ele voltar: ninguém perde notificação.
/// </summary>
internal sealed class ConsumidorTicketAberto(
    ConexaoRabbitMq conexao,
    IServiceScopeFactory escopos,
    IOptions<OpcoesRabbitMq> opcoes,
    ILogger<ConsumidorTicketAberto> logger)
    : ConsumidorEventosBase<TicketAbertoEvento>(conexao, escopos, opcoes, logger)
{
    protected override string Fila => "notificacoes.ticket-aberto";

    protected override IReadOnlyCollection<string> ChavesRoteamento => [RotasMensageria.Eventos.TicketAberto];

    protected override async Task TratarAsync(TicketAbertoEvento evento, ContextoMensagem contexto, IServiceProvider servicos, CancellationToken ct)
    {
        var notificador = servicos.GetRequiredService<INotificador>();

        // Regra de roteamento da notificação: prioridade alta/crítica vai para o plantão.
        var urgente = evento.Prioridade is "Alta" or "Critica";
        var destino = urgente ? "plantao-suporte@empresa.com" : "fila-suporte@empresa.com";
        var assunto = urgente ? $"URGENTE: ticket #{evento.TicketId}" : $"Novo ticket #{evento.TicketId}";

        await notificador.EnviarAsync(destino, assunto,
            $"\"{evento.Titulo}\" (prioridade {evento.Prioridade}, aberto via {evento.Origem} em {evento.AbertoEmUtc:dd/MM HH:mm} UTC)", ct);
    }
}
