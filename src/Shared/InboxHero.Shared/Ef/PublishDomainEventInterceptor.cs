using System.Collections.Immutable;
using System.Text.Json;

using InboxHero.Shared.Kernel.SeedWork;
using InboxHero.Shared.Outbox;

using Microsoft.EntityFrameworkCore.Diagnostics;

namespace InboxHero.Shared.Ef;
public class PublishDomainEventInterceptor() : SaveChangesInterceptor
{
    private static readonly JsonSerializerOptions jsonSerializerOptions = new(JsonSerializerDefaults.Web);
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            // Publish domain events
            var domainEntites = eventData.Context.ChangeTracker
                .Entries<Entity>()
                .Where(e => e.Entity.DomainEvents.Count != 0)
                .ToImmutableList();

            foreach (var domainEntity in domainEntites)
            {
                var domainEvents = domainEntity.Entity.DomainEvents;

                foreach (var domainEvent in domainEvents)
                {
                    var outboxMessage = new OutboxMessage()
                    {
                        Id = Guid.NewGuid().ToString(),
                        Type = domainEvent.GetType().Name ?? throw new InvalidOperationException("Domain event type cannot be null."),
                        Payload = JsonSerializer.Serialize(domainEvent, domainEvent.GetType(), jsonSerializerOptions),
                        OccurredOn = DateTime.UtcNow,
                        Processed = false,
                        TenantId = domainEntity.Entity.TenantId,

                    };

                    eventData.Context.Add(outboxMessage);
                }
            }

            foreach (var entry in domainEntites)
            {
                entry.Entity.ClearDomainEvents();
            }
        }
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}
