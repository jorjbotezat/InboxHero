global using System;
global using System.ComponentModel.DataAnnotations;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using System.Text.RegularExpressions;

global using Azure.Storage.Blobs;

global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Ef;
global using InboxHero.Shared.Endpoints;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Kernel.Results;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Storage;
global using InboxHero.Shared.Validation;
global using InboxHero.TemplateCatalogService;
global using InboxHero.TemplateCatalogService.Domain;
global using InboxHero.TemplateCatalogService.Features.Catalog.Create;
global using InboxHero.TemplateCatalogService.Features.Catalog.Get;
global using InboxHero.TemplateCatalogService.Features.Catalog.GetContent;
global using InboxHero.TemplateCatalogService.Features.Catalog.Seed;
global using InboxHero.TemplateCatalogService.Features.Catalog.Update;
global using InboxHero.TemplateCatalogService.Features.Catalog.UploadContent;
global using InboxHero.TemplateCatalogService.Infrastructure.DbContexts;
global using InboxHero.TemplateCatalogService.Infrastructure.Storage;
global using InboxHero.TemplateCatalogService.Serialization;

global using MediatR;

global using Microsoft.AspNetCore.Builder;
global using Microsoft.AspNetCore.Http;
global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.AspNetCore.Routing;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Infrastructure;
global using Microsoft.EntityFrameworkCore.Migrations;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;

global using ValidationException = InboxHero.Shared.Exceptions.ValidationException;
