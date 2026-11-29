global using System.Collections.Concurrent;
global using System.Diagnostics.Metrics;
global using System.Globalization;
global using System.Linq.Expressions;
global using System.Text;
global using System.Text.Json;

global using Akka.Actor;
global using Akka.DependencyInjection;

global using Azure;
global using Azure.Data.Tables;

global using Elastic.Clients.Elasticsearch;

global using FluentAssertions;

global using Grpc.Core;

global using InboxHero.ContactManagement.Domain.ContactAggregate;
global using InboxHero.ContactManagementApi.Domain.ContactSchemaAggregate;
global using InboxHero.ContactManagementApi.Events;
global using InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;
global using InboxHero.ContactManagementApi.Features.Contacts.Import.ResolveConflicts;
global using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;
global using InboxHero.ContactManagementApi.Features.Contacts.Import.StreamProgress;
global using InboxHero.ContactManagementApi.Features.Contacts.List;
global using InboxHero.ContactManagementApi.Grpc;
global using InboxHero.ContactManagementApi.Grpc.Services;
global using InboxHero.ContactManagementApi.Infrastructure;
global using InboxHero.ContactManagementApi.Infrastructure.DbContexts;
global using InboxHero.ContactManagementApi.Infrastructure.Elasticsearch;
global using InboxHero.ContactManagementApi.Infrastructure.Import;
global using InboxHero.ContactManagementApi.Infrastructure.Import.Actors;
global using InboxHero.ContactManagementApi.Infrastructure.Import.Actors.Messages;
global using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;
global using InboxHero.ContactManagementApi.Serialization;
global using InboxHero.Shared.AI;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Serialization;
global using InboxHero.Shared.Ef;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Outbox;

global using Microsoft.Azure.Cosmos;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.AI;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging.Abstractions;

global using NSubstitute;

global using Pgvector;

global using Xunit;

global using GrpcMetadata = global::Grpc.Core.Metadata;
global using GrpcStatus = global::Grpc.Core.Status;
