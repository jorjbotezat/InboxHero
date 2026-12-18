global using System.Collections.Concurrent;
global using System.Diagnostics.Metrics;
global using System.Globalization;
global using System.Linq.Expressions;
global using System.Runtime.CompilerServices;
global using System.Text;
global using System.Text.Json;
global using System.Threading.Channels;

global using Akka.Actor;
global using Akka.DependencyInjection;

global using Azure;
global using Azure.Data.Tables;

global using Elastic.Clients.Elasticsearch;

global using FluentAssertions;

global using Grpc.Core;

global using InboxHero.ContactManagement.Domain.ContactAggregate;
global using InboxHero.ContactManagement.Features.Contacts.Get;
global using InboxHero.ContactManagementApi.Domain.ContactSchemaAggregate;
global using InboxHero.ContactManagementApi.Events;
global using InboxHero.ContactManagementApi.Features.Contacts.Export.Start;
global using InboxHero.ContactManagementApi.Features.Contacts.Export.Stream;
global using InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;
global using InboxHero.ContactManagementApi.Features.Contacts.Import.ResolveConflicts;
global using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;
global using InboxHero.ContactManagementApi.Features.Contacts.Import.StreamProgress;
global using InboxHero.ContactManagementApi.Features.Contacts.List;
global using InboxHero.ContactManagementApi.Features.Schema.Get;
global using InboxHero.ContactManagementApi.Grpc;
global using InboxHero.ContactManagementApi.Grpc.Services;
global using InboxHero.ContactManagementApi.Infrastructure;
global using InboxHero.ContactManagementApi.Infrastructure.DbContexts;
global using InboxHero.ContactManagementApi.Infrastructure.Elasticsearch;
global using InboxHero.ContactManagementApi.Infrastructure.Export;
global using InboxHero.ContactManagementApi.Infrastructure.Import;
global using InboxHero.ContactManagementApi.Infrastructure.Import.Actors;
global using InboxHero.ContactManagementApi.Infrastructure.Import.Actors.Messages;
global using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;
global using InboxHero.ContactManagementApi.Serialization;
global using InboxHero.Contacts.Grpc;
global using InboxHero.Shared.AI;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Serialization;
global using InboxHero.Shared.Ef;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Exports;
global using InboxHero.Shared.Outbox;
global using InboxHero.Shared.TenantContext;

global using MediatR;

global using Microsoft.AspNetCore.Authorization;
global using Microsoft.AspNetCore.Builder;
global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.AspNetCore.WebUtilities;
global using Microsoft.Azure.Cosmos;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.AI;
global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging.Abstractions;

global using NSubstitute;
global using NSubstitute.ExceptionExtensions;

global using Pgvector;

global using StackExchange.Redis;

global using Xunit;

global using GrpcMetadata = global::Grpc.Core.Metadata;
global using GrpcStatus = global::Grpc.Core.Status;
