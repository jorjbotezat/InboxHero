global using System.Text.Json;

global using FluentAssertions;

global using Grpc.Core;

global using InboxHero.CampaignService.Domain;
global using InboxHero.CampaignService.EventHandlers;
global using InboxHero.CampaignService.Events;
global using InboxHero.CampaignService.Infrastructure.DbContexts;
global using InboxHero.CampaignService.Infrastructure.Workers;
global using InboxHero.SegmentationService.Grpc.Protos.Segments;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Outbox;

global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Logging.Abstractions;

global using NSubstitute;

global using StackExchange.Redis;

global using Xunit;

global using GetHtmlEmailTemplateRequest = InboxHero.CampaignService.Grpc.Protos.EmailTemplate.GetHtmlEmailTemplateRequest;
global using GetHtmlEmailTemplateResponse = InboxHero.CampaignService.Grpc.Protos.EmailTemplate.GetHtmlEmailTemplateResponse;
global using GetHtmlEmailTemplateService = InboxHero.CampaignService.Grpc.Protos.EmailTemplate.GetHtmlEmailTemplateService;
