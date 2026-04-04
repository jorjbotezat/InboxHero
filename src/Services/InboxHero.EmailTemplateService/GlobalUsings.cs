global using System.ComponentModel;
global using System.ComponentModel.DataAnnotations;
global using System.Text;
global using System.Text.Json;
global using System.Text.RegularExpressions;

global using Azure.Storage.Blobs;

global using InboxHero.EmailTemplateService;
global using InboxHero.EmailTemplateService.Domain;
global using InboxHero.EmailTemplateService.Grpc.Protos.Services;
global using InboxHero.EmailTemplateService.Infrastructure.DbContexts;
global using InboxHero.Shared.Ef;
global using InboxHero.Shared.Endpoints;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Extensions;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Kafka;
global using InboxHero.Shared.Kernel.Results;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Outbox;
global using InboxHero.Shared.TenantContext;
global using InboxHero.EmailTemplateService.Features.Images;
global using MediatR;

global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.EntityFrameworkCore;
