global using System;
global using System.ComponentModel.DataAnnotations;
global using System.Text.Json;
global using System.Text.Json.Serialization;

global using Grpc.Core;

global using InboxHero.CampaignService;
global using InboxHero.CampaignService.Domain;
global using InboxHero.CampaignService.Events;
global using InboxHero.CampaignService.Features.Campaigns;
global using InboxHero.CampaignService.Features.Campaigns.Create;
global using InboxHero.CampaignService.Features.Campaigns.Schedule;
global using InboxHero.CampaignService.Grpc.Services;
global using InboxHero.CampaignService.Infrastructure.DbContexts;
global using InboxHero.CampaignService.Infrastructure.Workers;
global using InboxHero.CampaignService.Serialization;
global using InboxHero.SegmentationService.Grpc.Protos.Segments;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Journeys;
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

global using Microsoft.AspNetCore.Authorization;
global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.AspNetCore.Mvc;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Infrastructure;
global using Microsoft.EntityFrameworkCore.Metadata.Builders;
global using Microsoft.EntityFrameworkCore.Migrations;

global using StackExchange.Redis;

global using CreateOrUpdateJourneyStepCampaignRequest = InboxHero.CampaignService.Grpc.Protos.Campaign.CreateOrUpdateJourneyStepCampaignRequest;
global using GetHtmlEmailTemplateRequest = InboxHero.EmailTemplateService.Grpc.Protos.EmailTemplate.GetHtmlEmailTemplateRequest;
global using GetHtmlEmailTemplateService = InboxHero.EmailTemplateService.Grpc.Protos.EmailTemplate.GetHtmlEmailTemplateService;
global using JourneyCampaignsService = InboxHero.CampaignService.Grpc.Protos.Campaign.JourneyCampaignsService;
global using JourneyStepCacheHydratedResponse = InboxHero.CampaignService.Grpc.Protos.Campaign.JourneyStepCacheHydratedResponse;
global using JourneyStepCampaignActionRequest = InboxHero.CampaignService.Grpc.Protos.Campaign.JourneyStepCampaignActionRequest;
global using JourneyStepCampaignResponse = InboxHero.CampaignService.Grpc.Protos.Campaign.JourneyStepCampaignResponse;
global using ListCampaignsBatch = InboxHero.CampaignService.Grpc.Protos.Campaign.ListCampaignsBatch;
global using ListCampaignsRequest = InboxHero.CampaignService.Grpc.Protos.Campaign.ListCampaignsRequest;
global using ListCampaignsService = InboxHero.CampaignService.Grpc.Protos.Campaign.ListCampaignsService;
