using Microsoft.EntityFrameworkCore;

namespace AgenteSuporte.Tickets.Api.Infraestrutura.Persistencia;

internal static class InicializadorBanco
{
    /// <summary>
    /// Cria o banco se não existir. Atalho para estudo: em um projeto real use migrations
    /// (dotnet ef migrations add ...) aplicadas no pipeline de deploy.
    /// </summary>
    public static async Task CriarBancoSeNecessarioAsync(this WebApplication app)
    {
        using var escopo = app.Services.CreateScope();
        var db = escopo.ServiceProvider.GetRequiredService<TicketsDbContext>();

        // O LocalDB/SQL em container pode demorar a aceitar conexões logo após iniciar: tenta algumas vezes.
        const int tentativas = 5;
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                await db.Database.EnsureCreatedAsync();
                return;
            }
            catch (Exception ex) when (tentativa < tentativas)
            {
                app.Logger.LogWarning("Banco indisponível (tentativa {Tentativa}/{Total}): {Erro}", tentativa, tentativas, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(3 * tentativa));
            }
        }
    }
}
