global using System.Diagnostics.Metrics;
global using System.Text.Json;

global using Akka.Actor;
global using Akka.DependencyInjection;
global using Akka.Hosting;
global using Akka.Pattern;
global using Akka.Routing;

global using FluentAssertions;

global using Grpc.Core;

global using InboxHero.AnalyticsService.Grpc;
global using InboxHero.CampaignService.Grpc.Protos.Campaign;
global using InboxHero.EmailSendingService.Actors;
global using InboxHero.EmailSendingService.Actors.Messages;
global using InboxHero.EmailSendingService.EventHandlers;
global using InboxHero.EmailSendingService.Infrastructure;
global using InboxHero.EmailSendingService.Infrastructure.Smtp;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Emails;
global using InboxHero.Shared.Contracts.Journeys;
global using InboxHero.Shared.Security;

global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging.Abstractions;
global using Microsoft.Extensions.Options;
global using Microsoft.FeatureManagement;

global using NSubstitute;

global using StackExchange.Redis;

global using Xunit;
