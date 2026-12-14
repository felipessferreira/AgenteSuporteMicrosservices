using System.Text.Json;
using AgenteSuporte.Auditoria.Worker.Registro;
using AgenteSuporte.Mensageria;
using AgenteSuporte.Mensageria.Consumo;
using Microsoft.Extensions.Options;

namespace AgenteSuporte.Auditoria.Worker.Consumidores;

/// <summary>
/// Consome QUALQUER evento publicado na exchange "agente-suporte.eventos".
/// O binding "#" (curinga da exchange topic) significa "zero ou mais palavras": casa com tudo.
/// O tipo genérico é JsonElement porque a auditoria não precisa conhecer cada contrato:
/// ela guarda o JSON como veio.
/// </summary>
internal sealed class ConsumidorTodosEventos(
    ConexaoRabbitMq conexao,
    IServiceScopeFactory escopos,
    IOptions<OpcoesRabbitMq> opcoes,
    ILogger<ConsumidorTodosEventos> logger)
    : ConsumidorEventosBase<JsonElement>(conexao, escopos, opcoes, logger)
{
    protected override string Fila => "auditoria.todos-eventos";

    protected override IReadOnlyCollection<string> ChavesRoteamento => ["#"];

    protected override Task TratarAsync(JsonElement evento, ContextoMensagem contexto, IServiceProvider servicos, CancellationToken ct)
        => servicos.GetRequiredService<IRegistroAuditoria>().RegistrarAsync(contexto, evento, ct);
}
