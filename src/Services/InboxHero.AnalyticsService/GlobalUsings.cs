global using InboxHero.AnalyticsService.Domain;
global using InboxHero.AnalyticsService;
global using InboxHero.AnalyticsService.Infrastructure.DbContexts;

global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Contracts.Analytics;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Emails;
global using InboxHero.Shared.Contracts.Segments;
global using InboxHero.Shared.Endpoints;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Extensions;
global using InboxHero.Shared.Kafka;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Kernel.Results;
global using InboxHero.Shared.Outbox;
global using InboxHero.Shared.TenantContext;
global using Microsoft.AspNetCore.Http;
global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.AspNetCore.Mvc;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Metadata.Builders;
global using MediatR;

global using System.Text.Json;
global using System.Text.Json.Serialization;

global using Npgsql;
global using NpgsqlTypes;
global using StackExchange.Redis;
