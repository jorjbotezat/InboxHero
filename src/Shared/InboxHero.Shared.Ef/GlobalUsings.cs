global using System.Collections.Immutable;
global using System.Text.Json;

global using InboxHero.Shared.Contracts.Serialization;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Outbox;
global using InboxHero.Shared.TenantContext;

global using Microsoft.AspNetCore.Builder;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Diagnostics;
global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
