global using System.ComponentModel.DataAnnotations;
global using System.Text;
global using System.Text.Json;
global using System.Threading.Channels;

global using Elastic.Clients.Elasticsearch;
global using Elastic.Clients.Elasticsearch.QueryDsl;

global using FluentAssertions;

global using Grpc.Core;

global using InboxHero.SegmentationService.Domain;
global using InboxHero.SegmentationService.Events;
global using InboxHero.SegmentationService.Features.Segments.Export.Start;
global using InboxHero.SegmentationService.Features.Segments.Export.Stream;
global using InboxHero.SegmentationService.Grpc;
global using InboxHero.SegmentationService.Grpc.Protos.Segments;
global using InboxHero.SegmentationService.Grpc.Services;
global using InboxHero.SegmentationService.Infrastructure;
global using InboxHero.SegmentationService.Infrastructure.DbContexts;
global using InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;
global using InboxHero.SegmentationService.Infrastructure.Exports;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Exports;
global using InboxHero.Shared.TenantContext;

global using MediatR;

global using Microsoft.AspNetCore.Http;
global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Logging.Abstractions;

global using NSubstitute;

global using Xunit;
