global using System.Text;
global using System.Text.Json;

global using Confluent.Kafka;

global using Elastic.Clients.Elasticsearch;
global using Elastic.Transport;

global using FluentAssertions;

global using InboxHero.EngagementProjectionService.EventHandlers;
global using InboxHero.EngagementProjectionService.Infrastructure;
global using InboxHero.EngagementProjectionService.Infrastructure.Elasticsearch;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Contracts.Analytics;
global using InboxHero.Shared.Contracts.Emails;
global using InboxHero.Shared.Contracts.Messaging;

global using Microsoft.Extensions.Logging.Abstractions;

global using NSubstitute;

global using Xunit;
