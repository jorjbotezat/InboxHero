global using System;
global using System.Collections.Concurrent;
global using System.ComponentModel;
global using System.Data;
global using System.Data.Common;
global using System.Diagnostics;
global using System.Globalization;
global using System.Runtime.CompilerServices;
global using System.Runtime.InteropServices;
global using System.Security.Cryptography;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using System.Threading.Channels;
global using System.Xml;

global using Confluent.Kafka;

global using DocumentFormat.OpenXml;
global using DocumentFormat.OpenXml.Packaging;
global using DocumentFormat.OpenXml.Spreadsheet;

global using Google.Protobuf;

global using Grpc.Core;

global using InboxHero.Analytics.Grpc;
global using InboxHero.AnalyticsService;
global using InboxHero.AnalyticsService.Domain;
global using InboxHero.AnalyticsService.Features.Exports.StartCampaignExcel;
global using InboxHero.AnalyticsService.Features.Snapshots.GetCampaignSnapshot;
global using InboxHero.AnalyticsService.Features.Summaries;
global using InboxHero.AnalyticsService.Features.Summaries.GenerateExecutiveSummary;
global using InboxHero.AnalyticsService.Features.Summaries.GetCampaignSummary;
global using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;
global using InboxHero.AnalyticsService.Features.Summaries.GetLinkSummaries;
global using InboxHero.AnalyticsService.Infrastructure;
global using InboxHero.AnalyticsService.Infrastructure.AI;
global using InboxHero.AnalyticsService.Infrastructure.DbContexts;
global using InboxHero.AnalyticsService.Infrastructure.Exports;
global using InboxHero.AnalyticsService.Serialization;
global using InboxHero.Shared.AI;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Contracts.Analytics;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Emails;
global using InboxHero.Shared.Contracts.Messaging;
global using InboxHero.Shared.Contracts.Segments;
global using InboxHero.Shared.Contracts.Serialization;
global using InboxHero.Shared.Ef;
global using InboxHero.Shared.Endpoints;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Exports;
global using InboxHero.Shared.Extensions;
global using InboxHero.Shared.Kafka;
global using InboxHero.Shared.Kernel.Results;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Outbox;
global using InboxHero.Shared.Realtime;
global using InboxHero.Shared.Security;
global using InboxHero.Shared.TenantContext;

global using MediatR;

global using Microsoft.AspNetCore.Http;
global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.AspNetCore.Mvc;
global using Microsoft.AspNetCore.Mvc.ModelBinding;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Infrastructure;
global using Microsoft.EntityFrameworkCore.Metadata.Builders;
global using Microsoft.EntityFrameworkCore.Migrations;
global using Microsoft.Extensions.AI;
global using Microsoft.Extensions.Caching.Hybrid;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Options;

global using Npgsql;

global using NpgsqlTypes;

global using Pgvector;
global using Pgvector.EntityFrameworkCore;

global using StackExchange.Redis;

global using Timestamp = Google.Protobuf.WellKnownTypes.Timestamp;
