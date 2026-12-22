global using System.Text.Json;

global using FluentAssertions;

global using Grpc.Core;

global using InboxHero.CampaignService.Domain;
global using InboxHero.CampaignService.EventHandlers;
global using InboxHero.CampaignService.Events;
global using InboxHero.CampaignService.Features.Campaigns.Cancel;
global using InboxHero.CampaignService.Features.Campaigns.Create;
global using InboxHero.CampaignService.Features.Campaigns.Get;
global using InboxHero.CampaignService.Features.Campaigns.List;
global using InboxHero.CampaignService.Features.Campaigns.Pause;
global using InboxHero.CampaignService.Features.Campaigns.Resume;
global using InboxHero.CampaignService.Features.Campaigns.Schedule;
global using InboxHero.CampaignService.Grpc.Protos.Campaign;
global using InboxHero.CampaignService.Grpc.Services;
global using InboxHero.CampaignService.Infrastructure.DbContexts;
global using InboxHero.CampaignService.Infrastructure.Workers;
global using InboxHero.SegmentationService.Grpc.Protos.Segments;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Emails;
global using InboxHero.Shared.Contracts.Journeys;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Outbox;

global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Logging.Abstractions;

global using NSubstitute;

global using StackExchange.Redis;

global using Xunit;

global using Campaign = InboxHero.CampaignService.Domain.Campaign;
global using GetHtmlEmailTemplateRequest = InboxHero.EmailTemplateService.Grpc.Protos.EmailTemplate.GetHtmlEmailTemplateRequest;
global using GetHtmlEmailTemplateResponse = InboxHero.EmailTemplateService.Grpc.Protos.EmailTemplate.GetHtmlEmailTemplateResponse;
global using GetHtmlEmailTemplateService = InboxHero.EmailTemplateService.Grpc.Protos.EmailTemplate.GetHtmlEmailTemplateService;
global using Timestamp = Google.Protobuf.WellKnownTypes.Timestamp;
