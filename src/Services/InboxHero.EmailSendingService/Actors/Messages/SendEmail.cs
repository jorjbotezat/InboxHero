using Fluid;

using InboxHero.Shared.Contracts.Campaigns;
using InboxHero.Shared.Contracts.Contacts;

namespace InboxHero.EmailSendingService.Actors.Messages;

// IFluidTemplate is the parsed Fluid AST — immutable and thread-safe.
// Parse once per campaign in CampaignCoordinatorActor; pass to all EmailSenderActor instances.
// Do NOT route this message to remote actors — IFluidTemplate is not wire-serializable.
public sealed record SendEmail(
    Guid CampaignId,
    Guid TenantId,
    ContactSearchDocument Contact,
    string FromName,
    string FromEmail,
    string Subject,
    IFluidTemplate ParsedTemplate,
    IReadOnlyList<ExtractedLink> Links);
