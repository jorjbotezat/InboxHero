global using System.Diagnostics.CodeAnalysis;

global using InboxHero.ContactManagement.Domain.ContactAggregate;
global using InboxHero.ContactManagement.Features.Contacts.Get;
global using InboxHero.ContactManagement.Infrastructure;
global using InboxHero.ContactManagement.Infrastructure.Repositories;
global using InboxHero.ContactManagementApi;
global using InboxHero.ContactManagementApi.Events;
global using InboxHero.Shared.Endpoints;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Kernel.SeedWork;

global using MediatR;

global using Microsoft.AspNetCore.Http.HttpResults;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Metadata.Builders;
