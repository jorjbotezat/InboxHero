global using System.ComponentModel.DataAnnotations;
global using System.Text.Json;
global using System.Text.Json.Serialization;

global using Grpc.Core;

global using InboxHero.CampaignService;
global using InboxHero.CampaignService.Domain;
global using InboxHero.CampaignService.Events;
global using InboxHero.CampaignService.Grpc.Protos.EmailTemplate;
global using InboxHero.CampaignService.Grpc.Services;
global using InboxHero.CampaignService.Helpers;
global using InboxHero.CampaignService.Infrastructure.DbContexts;
global using InboxHero.CampaignService.Serialization;
global using InboxHero.SegmentationService.Grpc.Protos.Segments;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Segments;
global using InboxHero.Shared.Contracts.Serialization;
global using InboxHero.Shared.Ef;
global using InboxHero.Shared.Endpoints;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Extensions;
global using InboxHero.Shared.Kafka;
global using InboxHero.Shared.Kernel.Results;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Outbox;
global using InboxHero.Shared.TenantContext;

global using MediatR;

global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.AspNetCore.Mvc;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Metadata.Builders;

global using StackExchange.Redis;
