global using System.Collections.Concurrent;
global using System.Diagnostics;
global using System.Diagnostics.CodeAnalysis;
global using System.Globalization;
global using System.Linq.Expressions;
global using System.Net;
global using System.Reflection;
global using System.Runtime.CompilerServices;
global using System.Security.Claims;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Serialization;

global using Azure;
global using Azure.Storage.Blobs;
global using Azure.Storage.Blobs.Models;

global using Confluent.Kafka;

global using FluentAssertions;

global using InboxHero.Shared.AI;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Contracts.Campaigns;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Contracts.Emails;
global using InboxHero.Shared.Contracts.Journeys;
global using InboxHero.Shared.Contracts.Messaging;
global using InboxHero.Shared.Contracts.Segments;
global using InboxHero.Shared.Contracts.Serialization;
global using InboxHero.Shared.Ef;
global using InboxHero.Shared.ElasticSearch;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Exports;
global using InboxHero.Shared.Kafka;
global using InboxHero.Shared.Kernel.Results;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Kernel.Serialization;
global using InboxHero.Shared.Outbox;
global using InboxHero.Shared.Realtime;
global using InboxHero.Shared.Security;
global using InboxHero.Shared.Storage;
global using InboxHero.Shared.TenantContext;

global using MediatR;

global using Microsoft.AspNetCore.Authorization;
global using Microsoft.AspNetCore.Builder;
global using Microsoft.AspNetCore.Http;
global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.AI;
global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Logging.Abstractions;
global using Microsoft.Extensions.Options;
global using Microsoft.Extensions.Primitives;

global using NSubstitute;
global using NSubstitute.ExceptionExtensions;

global using StackExchange.Redis;

global using Xunit;
