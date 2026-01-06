global using System.ComponentModel;
global using System.ComponentModel.DataAnnotations;
global using System.Text.Json;

global using Confluent.Kafka;

global using InboxHero.CampaignService;
global using InboxHero.CampaignService.Domain;
global using InboxHero.CampaignService.Infrastructure.DbContexts;
global using InboxHero.CampaignService.Infrastructure.Repositories;
global using InboxHero.Shared.Ef;
global using InboxHero.Shared.Endpoints;
global using InboxHero.Shared.Exceptions;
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
