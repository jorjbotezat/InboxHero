global using System.Text.Json;
global using System.Text.Json.Serialization;

global using Confluent.Kafka;

global using Elastic.Clients.Elasticsearch;
global using Elastic.Clients.Elasticsearch.IndexManagement;

global using InboxHero.EngagementProjectionService;
global using InboxHero.EngagementProjectionService.Domain;
global using InboxHero.EngagementProjectionService.Infrastructure;
global using InboxHero.EngagementProjectionService.Infrastructure.Elasticsearch;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Contracts.Analytics;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Emails;
global using InboxHero.Shared.Contracts.Messaging;
global using InboxHero.Shared.ElasticSearch;
global using InboxHero.Shared.Kafka;
global using InboxHero.Shared.Outbox;

global using MediatR;

global using Microsoft.Extensions.Logging;
