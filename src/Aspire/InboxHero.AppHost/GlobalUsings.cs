global using System.Globalization;
global using System.Net.Http;
global using System.Net.Security;

global using Aspire.Hosting;
global using Aspire.Hosting.ApplicationModel;
global using Aspire.Hosting.Azure;
global using Aspire.Hosting.Dotnet;
global using Aspire.Hosting.JavaScript;

global using Bogus;

global using Confluent.Kafka;
global using Confluent.Kafka.Admin;

global using InboxHero.AppHost.Extensions;
global using InboxHero.AppHost.Infrastructure;
global using InboxHero.AppHost.Kafka;
global using InboxHero.AppHost.Keycloak;
global using InboxHero.AppHost.Services;
global using InboxHero.AppHost.Topology;
global using InboxHero.ContactManagementApi.Grpc;
global using InboxHero.SegmentationService.Grpc;
global using InboxHero.Shared.Aspire;
global using InboxHero.TenantManagementService.Grpc;

global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
