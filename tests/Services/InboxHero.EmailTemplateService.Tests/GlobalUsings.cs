global using System.Net;
global using System.Net.Sockets;
global using System.Text;

global using Azure;
global using Azure.Storage.Blobs;
global using Azure.Storage.Blobs.Models;

global using FluentAssertions;

global using InboxHero.EmailTemplateService.Domain;
global using InboxHero.EmailTemplateService.Events;
global using InboxHero.EmailTemplateService.Features.Templates;
global using InboxHero.EmailTemplateService.Features.Templates.UploadContent;
global using InboxHero.EmailTemplateService.Infrastructure.DbContexts;
global using InboxHero.EmailTemplateService.Infrastructure.Storage;
global using InboxHero.EmailTemplateService.Infrastructure.Thumbnails;
global using InboxHero.Shared.Exceptions;

global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Logging.Abstractions;
global using Microsoft.Extensions.Options;
global using Microsoft.Playwright;

global using NSubstitute;
global using NSubstitute.ExceptionExtensions;

global using Xunit;
