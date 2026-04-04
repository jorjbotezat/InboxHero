global using System.ComponentModel;
global using System.ComponentModel.DataAnnotations;
global using System.Diagnostics.CodeAnalysis;
global using System.Text.Json.Serialization;

global using Elastic.Clients.Elasticsearch;
global using Elastic.Clients.Elasticsearch.IndexManagement;
global using Elastic.Clients.Elasticsearch.Mapping;

global using InboxHero.ContactManagement.Domain.ContactAggregate;
global using InboxHero.ContactManagement.Features.Contacts.Get;
global using InboxHero.ContactManagementApi;
global using InboxHero.ContactManagementApi.Events;
global using InboxHero.ContactManagementApi.Infrastructure.DbContexts;
global using InboxHero.ContactManagementApi.Infrastructure.Elasticsearch;
global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Extensions;
global using InboxHero.Shared.Contracts.Contacts;
global using InboxHero.Shared.Ef;
global using InboxHero.Shared.ElasticSearch;
global using InboxHero.Shared.Endpoints;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Kafka;
global using InboxHero.Shared.Kernel.Results;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.Kernel.Serialization;
global using InboxHero.Shared.Outbox;
global using InboxHero.Shared.TenantContext;

global using MediatR;

global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.Azure.Cosmos;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Metadata.Builders;
