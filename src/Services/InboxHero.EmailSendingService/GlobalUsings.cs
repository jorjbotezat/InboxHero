global using Akka.Actor;
global using Akka.DependencyInjection;
global using Akka.Event;
global using Akka.Hosting;
global using Akka.Routing;

global using InboxHero.EmailSendingService;
global using InboxHero.EmailSendingService.Actors;
global using InboxHero.EmailSendingService.Actors.Messages;
global using InboxHero.EmailSendingService.Helpers;
global using InboxHero.EmailSendingService.Infrastructure;

global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Emails;
global using InboxHero.Shared.Contracts.Journeys;
global using InboxHero.Shared.Kafka;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Outbox;

global using MediatR;

global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Options;

global using StackExchange.Redis;

global using System.Text.Json;
global using System.Text.Json.Serialization;
global using System.Text.RegularExpressions;
