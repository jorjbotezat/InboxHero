namespace InboxHero.Shared.Contracts.Campaigns;

public sealed record ExtractedLink(
    Guid LinkId,
    string OriginalUrl,
    int Position);
