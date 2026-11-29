global using System.Text.Json;

global using Azure;
global using Azure.Storage.Blobs;
global using Azure.Storage.Blobs.Models;
global using FluentAssertions;
global using ValidationException = InboxHero.Shared.Exceptions.ValidationException;
global using NSubstitute;
global using Xunit;

global using InboxHero.Shared.Validation;
global using InboxHero.TemplateCatalogService.Domain;
global using InboxHero.TemplateCatalogService.Features.Catalog.Models;
global using InboxHero.TemplateCatalogService.Features.Catalog.Seed;
global using InboxHero.TemplateCatalogService.Infrastructure.DbContexts;
global using InboxHero.TemplateCatalogService.Infrastructure.Storage;
global using InboxHero.TemplateCatalogService.Serialization;

global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
