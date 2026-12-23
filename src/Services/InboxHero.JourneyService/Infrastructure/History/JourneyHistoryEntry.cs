namespace InboxHero.JourneyService.Infrastructure.History;

public sealed record JourneyHistoryEntry(
    Guid JourneyId,
    string Name,
    string? Description,
    JourneyStatus Status,
    ReEnrollmentPolicy ReEnrollmentPolicy,
    int? ActiveVersionNumber,
    DateTime ValidFromUtc,
    DateTime ValidToUtc,
    DateTime? PublishedAt,
    DateTime? StoppedAt);
