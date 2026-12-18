global using System.Net;
global using System.Text;
global using System.Text.Json;

global using FluentAssertions;

global using InboxHero.ApiGateway.Extensions;
global using InboxHero.ApiGateway.OpenApi;
global using InboxHero.Shared.Exports;

global using Microsoft.AspNetCore.Builder;
global using Microsoft.AspNetCore.Http;
global using Microsoft.AspNetCore.TestHost;
global using Microsoft.Extensions.Caching.Memory;
global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Diagnostics.HealthChecks;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging.Abstractions;
global using Microsoft.Extensions.Options;
global using Microsoft.Extensions.Primitives;

global using NSubstitute;

global using Xunit;

global using Yarp.ReverseProxy.Configuration;
