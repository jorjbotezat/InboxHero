global using System;
global using System.Collections.Concurrent;
global using System.ComponentModel;
global using System.ComponentModel.DataAnnotations;
global using System.Net;
global using System.Net.Sockets;
global using System.Text;
global using System.Text.Json.Serialization;
global using System.Text.RegularExpressions;
global using System.Threading.Channels;

global using Azure.Storage.Blobs;
global using Azure.Storage.Blobs.Models;

global using Grpc.Core;

global using InboxHero.EmailTemplateService;
global using InboxHero.EmailTemplateService.Domain;
global using InboxHero.EmailTemplateService.Events;
global using InboxHero.EmailTemplateService.Features.Images;
global using InboxHero.EmailTemplateService.Features.Templates;
global using InboxHero.EmailTemplateService.Features.Templates.Create;
global using InboxHero.EmailTemplateService.Features.Templates.GetContent;
global using InboxHero.EmailTemplateService.Features.Templates.Update;
global using InboxHero.EmailTemplateService.Features.Templates.UploadContent;
global using InboxHero.EmailTemplateService.Grpc.Protos.EmailTemplate;
global using InboxHero.EmailTemplateService.Grpc.Protos.Services;
global using InboxHero.EmailTemplateService.Infrastructure.DbContexts;
global using InboxHero.EmailTemplateService.Infrastructure.Storage;
global using InboxHero.EmailTemplateService.Infrastructure.Thumbnails;
global using InboxHero.EmailTemplateService.Serialization;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Contracts.Serialization;
global using InboxHero.Shared.Ef;
global using InboxHero.Shared.Endpoints;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Extensions;
global using InboxHero.Shared.Kafka;
global using InboxHero.Shared.Kernel.Results;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Outbox;
global using InboxHero.Shared.Storage;
global using InboxHero.Shared.TenantContext;
global using InboxHero.Shared.Validation;

global using MediatR;

global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Infrastructure;
global using Microsoft.EntityFrameworkCore.Migrations;
global using Microsoft.Extensions.Options;
global using Microsoft.Playwright;

global using IRequest = MediatR.IRequest;
global using ValidationException = InboxHero.Shared.Exceptions.ValidationException;
