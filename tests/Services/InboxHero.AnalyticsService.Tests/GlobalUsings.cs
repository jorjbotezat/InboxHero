global using System.Collections;
global using System.Data;
global using System.Data.Common;
global using System.Diagnostics.CodeAnalysis;
global using System.Text.Json;
global using System.Threading.Channels;

global using Confluent.Kafka;

global using DocumentFormat.OpenXml.Packaging;
global using DocumentFormat.OpenXml.Spreadsheet;

global using FluentAssertions;

global using Grpc.Core;

global using InboxHero.Analytics.Grpc;
global using InboxHero.AnalyticsService.Domain;
global using InboxHero.AnalyticsService.EventHandlers;
global using InboxHero.AnalyticsService.Features.Contacts.GetContactCampaigns;
global using InboxHero.AnalyticsService.Features.Exports.StartCampaignExcel;
global using InboxHero.AnalyticsService.Features.Exports.StreamExport;
global using InboxHero.AnalyticsService.Features.Links.TrackClick;
global using InboxHero.AnalyticsService.Features.Opens.TrackOpen;
global using InboxHero.AnalyticsService.Features.Recipients.GetCampaignRecipients;
global using InboxHero.AnalyticsService.Features.Snapshots.GetCampaignSnapshot;
global using InboxHero.AnalyticsService.Features.Summaries.GenerateExecutiveSummary;
global using InboxHero.AnalyticsService.Features.Summaries.GetCampaignSummary;
global using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;
global using InboxHero.AnalyticsService.Features.Summaries.GetLinkSummaries;
global using InboxHero.AnalyticsService.Grpc;
global using InboxHero.AnalyticsService.Grpc.Services;
global using InboxHero.AnalyticsService.Infrastructure;
global using InboxHero.AnalyticsService.Infrastructure.AI;
global using InboxHero.AnalyticsService.Infrastructure.DbContexts;
global using InboxHero.AnalyticsService.Infrastructure.Exports;
global using InboxHero.Shared.AI;
global using InboxHero.Shared.Contracts.Analytics;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Emails;
global using InboxHero.Shared.Contracts.Messaging;
global using InboxHero.Shared.Contracts.Segments;
global using InboxHero.Shared.Exports;
global using InboxHero.Shared.Security;
global using InboxHero.Shared.TenantContext;

global using MediatR;

global using Microsoft.AspNetCore.Http;
global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.AI;
global using Microsoft.Extensions.Caching.Hybrid;
global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging.Abstractions;
global using Microsoft.Extensions.Options;

global using NSubstitute;
global using NSubstitute.ExceptionExtensions;

global using Pgvector;

global using StackExchange.Redis;

global using Xunit;

global using GrpcMetadata = global::Grpc.Core.Metadata;
global using GrpcStatus = global::Grpc.Core.Status;
global using Timestamp = global::Google.Protobuf.WellKnownTypes.Timestamp;
