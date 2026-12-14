using System.Diagnostics;
using AgenteSuporte.Agente.Api.IA.Plugins;
using AgenteSuporte.Contratos;
using AgenteSuporte.Contratos.Eventos;
using AgenteSuporte.Mensageria.Publicacao;
using Microsoft.SemanticKernel;

namespace AgenteSuporte.Agente.Api.IA.Filtros;

/// <summary>
/// Filtro do Semantic Kernel executado em TODA chamada de ferramenta feita pelo modelo.
/// É o ponto central para governança: auditoria, métricas, bloqueio de funções sensíveis,
/// pedido de aprovação humana etc. Funciona como um middleware do ASP.NET Core.
///
/// Na versão em microserviços, além do log, ele PUBLICA o evento "agente.ferramenta.executada".
/// O serviço de Auditoria consome e guarda. O Agente não sabe (nem precisa saber) disso.
/// </summary>
internal sealed class FiltroAuditoriaFuncoes(
    IPublicadorEventos publicador,
    TimeProvider relogio,
    ILogger<FiltroAuditoriaFuncoes> logger) : IFunctionInvocationFilter
{
    public async Task OnFunctionInvocationAsync(FunctionInvocationContext context, Func<FunctionInvocationContext, Task> next)
    {
        var nome = $"{context.Function.PluginName}.{context.Function.Name}";
        var argumentos = string.Join(", ", context.Arguments.Select(a => $"{a.Key}={a.Value}"));
        var cronometro = Stopwatch.StartNew();
        var sucesso = false;

        logger.LogInformation("Agente chamou a ferramenta {Ferramenta}({Argumentos})", nome, argumentos);

        try
        {
            await next(context);
            sucesso = context.Result.GetValue<object>() is not ResultadoFerramenta { Sucesso: false };
            logger.LogInformation("Ferramenta {Ferramenta} concluída em {Ms} ms", nome, cronometro.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ferramenta {Ferramenta} falhou após {Ms} ms", nome, cronometro.ElapsedMilliseconds);
            throw;
        }
        finally
        {
            await PublicarAuditoriaAsync(new FerramentaExecutadaEvento(
                nome, argumentos, sucesso, cronometro.ElapsedMilliseconds, relogio.GetUtcNow().UtcDateTime));
        }
    }

    /// <summary>Auditoria é importante, mas NÃO pode derrubar a conversa: se o RabbitMQ falhar, só registra no log.</summary>
    private async Task PublicarAuditoriaAsync(FerramentaExecutadaEvento evento)
    {
        try
        {
            await publicador.PublicarAsync(evento, RotasMensageria.Eventos.FerramentaExecutada);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Não foi possível publicar o evento de auditoria da ferramenta {Ferramenta}.", evento.Ferramenta);
        }
    }
}
