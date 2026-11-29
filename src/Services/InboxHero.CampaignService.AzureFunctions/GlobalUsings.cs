global using System.Diagnostics;
global using System.Text.Json;

global using Confluent.Kafka;

global using Grpc.Core;

global using InboxHero.CampaignService.AzureFunctions.Grpc.Protos.Campaign;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Contracts.Messaging;

global using Microsoft.Azure.Functions.Worker;
global using Microsoft.Azure.Functions.Worker.Builder;
global using Microsoft.Azure.Functions.Worker.OpenTelemetry;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
