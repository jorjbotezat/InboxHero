global using System.Security.Claims;
global using System.Text.Json;

global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Extensions;
global using InboxHero.Shared.TenantContext;
global using Keycloak.AuthServices.Authentication;
global using Keycloak.AuthServices.Authorization;
global using Microsoft.AspNetCore.Authentication;
global using Microsoft.AspNetCore.Authorization;
global using Microsoft.AspNetCore.Http;
global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Primitives;
