using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace AgenteSuporte.Mensageria;

/// <summary>
/// Mantém UMA conexão TCP com o RabbitMQ por serviço (registrada como Singleton).
///
/// Por que só uma? Conexão é cara (TCP + handshake + autenticação). O RabbitMQ recomenda
/// uma conexão por aplicação e vários CANAIS (IChannel) dentro dela: canal é leve, é uma
/// "sessão lógica" multiplexada na mesma conexão.
/// </summary>
public sealed class ConexaoRabbitMq : IAsyncDisposable
{
    private readonly ConnectionFactory _fabrica;
    private readonly ILogger<ConexaoRabbitMq> _logger;
    private readonly SemaphoreSlim _trava = new(1, 1);
    private IConnection? _conexao;

    public ConexaoRabbitMq(IOptions<OpcoesRabbitMq> opcoes, ILogger<ConexaoRabbitMq> logger)
    {
        var o = opcoes.Value;
        _logger = logger;
        _fabrica = new ConnectionFactory
        {
            HostName = o.Host,
            Port = o.Porta,
            UserName = o.Usuario,
            Password = o.Senha,
            VirtualHost = o.VirtualHost,
            ClientProvidedName = o.NomeAplicacao,

            // Se a rede cair ou o RabbitMQ reiniciar, o cliente reconecta sozinho
            // e recria filas, bindings e consumidores (topology recovery).
            AutomaticRecoveryEnabled = true,
            TopologyRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(5)
        };
    }

    /// <summary>
    /// Devolve a conexão, criando na primeira chamada. Se o RabbitMQ ainda não subiu
    /// (comum ao iniciar tudo junto), tenta de novo com espera crescente (backoff).
    /// </summary>
    public async Task<IConnection> ObterAsync(CancellationToken ct = default)
    {
        if (_conexao is not null) return _conexao;

        // Double-checked locking: só UMA thread cria a conexão, as outras esperam e reaproveitam.
        await _trava.WaitAsync(ct);
        try
        {
            if (_conexao is not null) return _conexao;

            for (var tentativa = 1; ; tentativa++)
            {
                try
                {
                    var conexao = await _fabrica.CreateConnectionAsync(ct);
                    await Topologia.DeclararExchangesAsync(conexao, ct);

                    _logger.LogInformation("Conectado ao RabbitMQ em {Host}:{Porta}", _fabrica.HostName, _fabrica.Port);
                    return _conexao = conexao;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    var espera = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, tentativa)));
                    _logger.LogWarning("RabbitMQ indisponível (tentativa {Tentativa}): {Erro}. Nova tentativa em {Espera}s.",
                        tentativa, ex.Message, espera.TotalSeconds);
                    await Task.Delay(espera, ct);
                }
            }
        }
        finally
        {
            _trava.Release();
        }
    }

    public bool EstaConectado => _conexao is { IsOpen: true };

    public async ValueTask DisposeAsync()
    {
        if (_conexao is not null)
        {
            await _conexao.CloseAsync();
            _conexao.Dispose();
        }
        _trava.Dispose();
    }
}
