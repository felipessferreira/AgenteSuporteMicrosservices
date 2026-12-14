namespace AgenteSuporte.Mensageria.Publicacao;

/// <summary>
/// Publica um evento na exchange de eventos. Quem publica NÃO sabe quem vai consumir:
/// pode ser zero, um ou dez serviços. É o RabbitMQ que distribui pelas filas ligadas (bindings).
/// </summary>
public interface IPublicadorEventos
{
    Task PublicarAsync<TEvento>(TEvento evento, string chaveRoteamento, CancellationToken ct = default)
        where TEvento : notnull;
}
