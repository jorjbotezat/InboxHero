global using System.Text.Json;

global using Confluent.Kafka;

global using Elastic.Clients.Elasticsearch;

global using FluentAssertions;

global using Google.Protobuf;

global using Grpc.Core;

global using InboxHero.AzureFunctions;
global using InboxHero.AzureFunctions.Maintenance;
global using InboxHero.AzureFunctions.Models;
global using InboxHero.ContactManagementApi.Grpc;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Messaging;

global using Microsoft.Azure.Functions.Worker;
global using Microsoft.DurableTask;
global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Logging.Abstractions;

global using NSubstitute;

global using Xunit;

global using GrpcMetadata = global::Grpc.Core.Metadata;
