namespace InboxHero.ContactManagement.Features.Contacts.Stats;

public sealed record ContactStatsResponse(
    long TotalCount,
    decimal GrowthPercentage,
    DateTime LastUpdatedAt
);
