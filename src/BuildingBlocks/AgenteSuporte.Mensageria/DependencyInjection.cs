using AgenteSuporte.Mensageria.Publicacao;
using AgenteSuporte.Mensageria.Rpc;
using AgenteSuporte.Mensageria.Saude;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AgenteSuporte.Mensageria;

public static class DependencyInjection
{
    /// <summary>
    /// Registra a mensageria no container de DI. Tudo Singleton: conexão e canais são
    /// caros e feitos para serem reaproveitados durante toda a vida do serviço.
    /// </summary>
    public static IServiceCollection AddMensageriaRabbitMq(this IServiceCollection services, IConfiguration configuracao)
    {
        services.Configure<OpcoesRabbitMq>(configuracao.GetSection(OpcoesRabbitMq.Secao));
        services.AddSingleton<ConexaoRabbitMq>();
        services.AddSingleton<IPublicadorEventos, PublicadorEventosRabbitMq>();
        services.AddSingleton<IClienteRpc, ClienteRpcRabbitMq>();

        services.AddHealthChecks().AddCheck<RabbitMqHealthCheck>("rabbitmq");
        return services;
    }
}
