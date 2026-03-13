using System.Text.Json.Serialization;

using InboxHero.CampaignService.Domain;
using InboxHero.CampaignService.Events;
using InboxHero.CampaignService.Features.Campaigns;
using InboxHero.CampaignService.Features.Campaigns.Create;
using InboxHero.CampaignService.Features.Campaigns.Schedule;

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
[JsonSerializable(typeof(CampaignResponse))]
[JsonSerializable(typeof(CreateCampaignRequest))]
[JsonSerializable(typeof(ScheduleCampaignRequest))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class CampaignServiceJsonContext : JsonSerializerContext;
