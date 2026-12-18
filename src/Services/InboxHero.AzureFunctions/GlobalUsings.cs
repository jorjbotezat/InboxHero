global using System.Diagnostics;
global using System.Globalization;
global using System.Text.Json;
global using System.Text.Json.Serialization;

global using Confluent.Kafka;

global using Elastic.Clients.Elasticsearch;

global using Google.Protobuf;

global using Grpc.Core;

global using InboxHero.AnalyticsService.Grpc;
global using InboxHero.AzureFunctions.Models;
global using InboxHero.ContactManagementApi.Grpc;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Messaging;
global using InboxHero.Shared.ElasticSearch;

global using Microsoft.Azure.Functions.Worker;
global using Microsoft.Azure.Functions.Worker.Builder;
global using Microsoft.Azure.Functions.Worker.Http;
global using Microsoft.Azure.Functions.Worker.OpenTelemetry;
global using Microsoft.DurableTask;
global using Microsoft.DurableTask.Client;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
