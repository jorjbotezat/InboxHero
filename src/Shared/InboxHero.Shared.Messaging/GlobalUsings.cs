global using System.Collections.Concurrent;
global using System.Diagnostics;
global using System.Reflection;
global using System.Text;
global using System.Text.Json;

global using Confluent.Kafka;

global using InboxHero.Shared.Contracts.Messaging;
global using InboxHero.Shared.Contracts.Serialization;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Outbox;

global using MediatR;

global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
