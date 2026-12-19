global using System.Collections.Concurrent;
global using System.ComponentModel;
global using System.ComponentModel.DataAnnotations;
global using System.Diagnostics;
global using System.Diagnostics.CodeAnalysis;
global using System.Diagnostics.Metrics;
global using System.Globalization;
global using System.Runtime.CompilerServices;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using System.Text.RegularExpressions;
global using System.Threading.Channels;

global using Akka.Actor;
global using Akka.DependencyInjection;
global using Akka.Event;
global using Akka.Hosting;
global using Akka.Routing;

global using Azure;
global using Azure.Data.Tables;

global using Confluent.Kafka;

global using CsvHelper;

global using Elastic.Clients.Elasticsearch;
global using Elastic.Clients.Elasticsearch.Core.Search;
global using Elastic.Clients.Elasticsearch.IndexManagement;
global using Elastic.Clients.Elasticsearch.Mapping;

global using Google.Protobuf;

global using Grpc.Core;

global using InboxHero.ContactManagement.Domain.ContactAggregate;
global using InboxHero.ContactManagement.Features.Contacts.Create;
global using InboxHero.ContactManagement.Features.Contacts.Get;
global using InboxHero.ContactManagement.Features.Contacts.Stats;
global using InboxHero.ContactManagementApi;
global using InboxHero.ContactManagementApi.Domain.ContactSchemaAggregate;
global using InboxHero.ContactManagementApi.Events;
global using InboxHero.ContactManagementApi.Features.Contacts.Export.Start;
global using InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;
global using InboxHero.ContactManagementApi.Features.Contacts.Import.GetConflicts;
global using InboxHero.ContactManagementApi.Features.Contacts.Import.ResolveConflicts;
global using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;
global using InboxHero.ContactManagementApi.Features.Contacts.Import.StreamProgress;
global using InboxHero.ContactManagementApi.Features.Contacts.Update;
global using InboxHero.ContactManagementApi.Features.Schema.Upsert;
global using InboxHero.ContactManagementApi.Infrastructure;
global using InboxHero.ContactManagementApi.Infrastructure.DbContexts;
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
global using InboxHero.Shared.Contracts.Messaging;
global using InboxHero.Shared.Contracts.Serialization;
global using InboxHero.Shared.Ef;
global using InboxHero.Shared.ElasticSearch;
global using InboxHero.Shared.Endpoints;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Exports;
global using InboxHero.Shared.Extensions;
global using InboxHero.Shared.Kafka;
global using InboxHero.Shared.Kernel.Results;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Kernel.Serialization;
global using InboxHero.Shared.Outbox;
global using InboxHero.Shared.Realtime;
global using InboxHero.Shared.TenantContext;

global using MediatR;

global using Microsoft.AspNetCore.Authorization;
global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.AspNetCore.Mvc;
global using Microsoft.Azure.Cosmos;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Metadata.Builders;
global using Microsoft.Extensions.AI;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;

global using Npgsql;

global using Pgvector;
global using Pgvector.EntityFrameworkCore;

global using StackExchange.Redis;

global using AkkaStatus = global::Akka.Actor.Status;
global using GrpcStatus = global::Grpc.Core.Status;
