using Microsoft.EntityFrameworkCore;

namespace InboxHero.Shared.Outbox;

/// <summary>
/// Marks a <see cref="DbContext"/> that contains an <see cref="OutboxMessage"/> table
/// eligible for polling by <see cref="SqlOutboxProcessor{TContext}"/>.
/// </summary>
public interface IOutboxDbContext
{
    DbSet<OutboxMessage> OutboxMessages { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
