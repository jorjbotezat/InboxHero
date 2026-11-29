global using System.Text.Json.Serialization;

global using Elastic.Clients.Elasticsearch;

global using InboxHero.Shared.Contracts.Serialization;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Extensions;

global using Microsoft.AspNetCore.Builder;
global using Microsoft.AspNetCore.Diagnostics.HealthChecks;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Diagnostics.HealthChecks;
global using Microsoft.Extensions.Logging;

global using OpenTelemetry;
global using OpenTelemetry.Metrics;
global using OpenTelemetry.Trace;
