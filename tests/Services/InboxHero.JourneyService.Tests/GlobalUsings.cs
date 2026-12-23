global using System.Diagnostics.Metrics;
global using System.Text.Json;

global using FluentAssertions;

global using Grpc.Core;

global using InboxHero.Analytics.Grpc;
global using InboxHero.CampaignService.Grpc.Protos.Campaign;
global using InboxHero.Contacts.Grpc;
global using InboxHero.JourneyService.Domain;
global using InboxHero.JourneyService.Domain.Graph;
global using InboxHero.JourneyService.EventHandlers;
global using InboxHero.JourneyService.Features.Journeys;
global using InboxHero.JourneyService.Features.Journeys.Create;
global using InboxHero.JourneyService.Features.Journeys.ExitEnrollment;
global using InboxHero.JourneyService.Features.Journeys.Get;
global using InboxHero.JourneyService.Features.Journeys.GetHistory;
global using InboxHero.JourneyService.Features.Journeys.GetMetrics;
global using InboxHero.JourneyService.Features.Journeys.List;
global using InboxHero.JourneyService.Features.Journeys.ListEnrollments;
global using InboxHero.JourneyService.Features.Journeys.Pause;
global using InboxHero.JourneyService.Features.Journeys.Publish;
global using InboxHero.JourneyService.Features.Journeys.Resume;
global using InboxHero.JourneyService.Features.Journeys.Stop;
global using InboxHero.JourneyService.Features.Journeys.UpdateDraft;
global using InboxHero.JourneyService.Infrastructure.Clients;
global using InboxHero.JourneyService.Infrastructure.DbContexts;
global using InboxHero.JourneyService.Infrastructure.Execution;
global using InboxHero.JourneyService.Infrastructure.History;
global using InboxHero.JourneyService.Infrastructure.Observability;
global using InboxHero.JourneyService.Infrastructure.Realtime;
global using InboxHero.JourneyService.Infrastructure.Workers;
global using InboxHero.JourneyService.Serialization;
global using InboxHero.SegmentationService.Grpc.Protos.Segments;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Contracts.Analytics;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Emails;
global using InboxHero.Shared.Contracts.Journeys;
global using InboxHero.Shared.Contracts.Segments;
global using InboxHero.Shared.Contracts.Serialization;
global using InboxHero.Shared.Exceptions;

global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging.Abstractions;

global using NSubstitute;

global using StackExchange.Redis;

global using Xunit;
