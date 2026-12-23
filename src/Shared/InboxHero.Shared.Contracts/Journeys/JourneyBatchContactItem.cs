namespace InboxHero.Shared.Contracts.Journeys;

public sealed record JourneyBatchContactItem(
    ContactSearchDocument Contact,
    Guid JourneyEnrollmentId);
