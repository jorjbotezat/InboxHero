global using System.Text.Json;
global using System.Text.Json.Serialization;

global using Confluent.Kafka;
global using Elastic.Clients.Elasticsearch;
global using Elastic.Clients.Elasticsearch.IndexManagement;
global using MediatR;

global using InboxHero.EngagementProjectionService;
global using InboxHero.EngagementProjectionService.Domain;
global using InboxHero.EngagementProjectionService.Infrastructure;
global using InboxHero.EngagementProjectionService.Infrastructure.Elasticsearch;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Contracts.Analytics;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Emails;
global using InboxHero.Shared.Contracts.Messaging;
global using InboxHero.Shared.ElasticSearch;
global using InboxHero.Shared.Endpoints;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Extensions;
global using InboxHero.Shared.Kafka;
global using InboxHero.Shared.Kernel.Results;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Outbox;
global using InboxHero.Shared.TenantContext;

global using Microsoft.AspNetCore.Http;
global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.AspNetCore.Mvc;
global using Microsoft.Extensions.Logging;
