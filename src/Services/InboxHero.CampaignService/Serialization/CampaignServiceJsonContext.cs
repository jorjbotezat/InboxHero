using InboxHero.CampaignService.Features.Campaigns;
using InboxHero.CampaignService.Features.Campaigns.Create;
using InboxHero.CampaignService.Features.Campaigns.Schedule;
using InboxHero.CampaignService.Features.Journeys;
using InboxHero.CampaignService.Features.Journeys.Create;
using InboxHero.CampaignService.Features.Journeys.Update;

namespace InboxHero.CampaignService.Serialization;

/// <summary>
/// Source-generated JSON context for CampaignService domain events and DTOs.
/// </summary>
[JsonSerializable(typeof(CampaignCreatedDomainEvent))]
[JsonSerializable(typeof(CampaignScheduledDomainEvent))]
[JsonSerializable(typeof(CampaignPausedDomainEvent))]
[JsonSerializable(typeof(CampaignResumedDomainEvent))]
[JsonSerializable(typeof(CampaignCompletedDomainEvent))]
[JsonSerializable(typeof(CampaignCancelledDomainEvent))]
[JsonSerializable(typeof(CampaignFailedDomainEvent))]
[JsonSerializable(typeof(CampaignStartedDomainEvent))]
[JsonSerializable(typeof(CampaignStartingDomainEvent))]
[JsonSerializable(typeof(EmailTemplateDeletedDomainEvent))]
[JsonSerializable(typeof(CampaignResponse))]
[JsonSerializable(typeof(CreateCampaignRequest))]
[JsonSerializable(typeof(ScheduleCampaignRequest))]
[JsonSerializable(typeof(JourneyResponse))]
[JsonSerializable(typeof(CreateJourneyRequest))]
[JsonSerializable(typeof(UpdateJourneyRequest))]
[JsonSerializable(typeof(PaginatedResult<JourneyResponse>))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class CampaignServiceJsonContext : JsonSerializerContext;
