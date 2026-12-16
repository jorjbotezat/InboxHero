global using FluentAssertions;

global using Grpc.Core;

global using InboxHero.CampaignService.Domain;
global using InboxHero.CampaignService.EventHandlers;
global using InboxHero.CampaignService.Features.Campaigns.Cancel;
global using InboxHero.CampaignService.Features.Campaigns.Create;
global using InboxHero.CampaignService.Features.Campaigns.Get;
global using InboxHero.CampaignService.Features.Campaigns.List;
global using InboxHero.CampaignService.Features.Campaigns.Pause;
global using InboxHero.CampaignService.Features.Campaigns.Resume;
global using InboxHero.CampaignService.Features.Campaigns.Schedule;
global using InboxHero.CampaignService.Grpc.Protos.Campaign;
global using InboxHero.CampaignService.Grpc.Services;
global using InboxHero.CampaignService.Helpers;
global using InboxHero.CampaignService.Infrastructure.DbContexts;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Emails;
global using InboxHero.Shared.Exceptions;

global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.Logging.Abstractions;

global using NSubstitute;

global using Xunit;

global using Campaign = InboxHero.CampaignService.Domain.Campaign;
global using Timestamp = Google.Protobuf.WellKnownTypes.Timestamp;
