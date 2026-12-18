global using System.Text.Json;
global using System.Text.Json.Nodes;
global using System.Threading.RateLimiting;

global using InboxHero.ApiGateway.Extensions;
global using InboxHero.ApiGateway.OpenApi;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Exports;

global using Microsoft.AspNetCore.Diagnostics.HealthChecks;
global using Microsoft.AspNetCore.Mvc;
global using Microsoft.AspNetCore.RateLimiting;
global using Microsoft.Extensions.Caching.Memory;

global using Scalar.AspNetCore;

global using Yarp.ReverseProxy.Configuration;
