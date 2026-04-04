global using System.ComponentModel.DataAnnotations;
global using System.Text.Json;
global using System.Text.Json.Serialization;

global using Elastic.Clients.Elasticsearch;
global using Elastic.Clients.Elasticsearch.QueryDsl;

global using InboxHero.SegmentationService.Domain;
global using InboxHero.SegmentationService.Events;
global using InboxHero.SegmentationService.Infrastructure.DbContexts;
global using InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;
global using InboxHero.SegmentationService.Infrastructure.Services;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Endpoints;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Extensions;
global using InboxHero.Shared.Kernel.Results;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Outbox;
global using InboxHero.Shared.TenantContext;

global using MediatR;

global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Metadata.Builders;
