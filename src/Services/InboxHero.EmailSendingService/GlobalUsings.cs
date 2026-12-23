global using System.Diagnostics;
global using System.Diagnostics.Metrics;
global using System.Net.Sockets;
global using System.Security.Cryptography;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using System.Text.RegularExpressions;

global using Akka.Actor;
global using Akka.DependencyInjection;
global using Akka.Event;
global using Akka.Hosting;
global using Akka.Pattern;
global using Akka.Routing;

global using Azure.Core;
global using Azure.Core.Pipeline;
global using Azure.Data.AppConfiguration;

global using Confluent.Kafka;

global using Fluid;

global using InboxHero.AnalyticsService.Grpc;
global using InboxHero.EmailSendingService;
global using InboxHero.EmailSendingService.Actors;
global using InboxHero.EmailSendingService.Actors.Messages;
global using InboxHero.EmailSendingService.Infrastructure;
global using InboxHero.EmailSendingService.Infrastructure.Smtp;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Emails;
global using InboxHero.Shared.Contracts.Journeys;
global using InboxHero.Shared.Contracts.Messaging;
global using InboxHero.Shared.Kafka;
global using InboxHero.Shared.Outbox;
global using InboxHero.Shared.Security;

global using MailKit;
global using MailKit.Net.Smtp;
global using MailKit.Security;

global using MediatR;

global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.Configuration.AzureAppConfiguration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Options;
global using Microsoft.FeatureManagement;

global using MimeKit;
global using MimeKit.Text;

global using StackExchange.Redis;

global using JourneyCampaignsService = InboxHero.CampaignService.Grpc.Protos.Campaign.JourneyCampaignsService;
global using JourneyStepCampaignActionRequest = InboxHero.CampaignService.Grpc.Protos.Campaign.JourneyStepCampaignActionRequest;
global using Timestamp = Google.Protobuf.WellKnownTypes.Timestamp;
