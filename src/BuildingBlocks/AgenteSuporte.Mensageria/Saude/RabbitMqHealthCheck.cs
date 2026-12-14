using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AgenteSuporte.Mensageria.Saude;

/// <summary>
/// Health check exposto em /health: diz se o serviço está conectado ao RabbitMQ.
/// Orquestradores (Docker, Kubernetes) usam isso para saber se a instância está saudável.
/// </summary>
internal sealed class RabbitMqHealthCheck(ConexaoRabbitMq conexao) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(conexao.EstaConectado
            ? HealthCheckResult.Healthy("Conectado ao RabbitMQ.")
            : HealthCheckResult.Unhealthy("Sem conexão com o RabbitMQ."));
}
