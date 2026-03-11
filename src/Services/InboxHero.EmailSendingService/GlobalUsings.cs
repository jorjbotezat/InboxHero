global using Akka.Actor;
global using Akka.DependencyInjection;
global using Akka.Event;
global using Akka.Hosting;
global using Akka.Routing;

global using InboxHero.EmailSendingService;
global using InboxHero.EmailSendingService.Actors;
global using InboxHero.EmailSendingService.Actors.Messages;
global using InboxHero.EmailSendingService.Events;
global using InboxHero.EmailSendingService.Infrastructure;

global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Kafka;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Outbox;

global using MediatR;

global using System.Text.Json.Serialization;
