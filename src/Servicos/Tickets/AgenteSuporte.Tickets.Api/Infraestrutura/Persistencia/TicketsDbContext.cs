using AgenteSuporte.Tickets.Domain.Comum;
using AgenteSuporte.Tickets.Domain.Tickets;
using Microsoft.EntityFrameworkCore;

namespace AgenteSuporte.Tickets.Api.Infraestrutura.Persistencia;

/// <summary>DbContext do serviço de Tickets. Também é o Unit of Work (SaveChanges = commit).</summary>
public sealed class TicketsDbContext(DbContextOptions<TicketsDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<Ticket> Tickets => Set<Ticket>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(TicketsDbContext).Assembly);

    public Task<int> SalvarAlteracoesAsync(CancellationToken ct = default) => SaveChangesAsync(ct);
}
