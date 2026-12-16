global using System.Net;

global using FluentAssertions;

global using Grpc.Core;

global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Exceptions;
global using InboxHero.TenantManagementService.Domain;
global using InboxHero.TenantManagementService.Domain.Events;
global using InboxHero.TenantManagementService.Features.Admin.GetAllTenants;
global using InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;
global using InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;
global using InboxHero.TenantManagementService.Features.Invitations.GetInvitationPreview;
global using InboxHero.TenantManagementService.Features.Invitations.RevokeInvitation;
global using InboxHero.TenantManagementService.Features.Invitations.StartHostedPasswordSetup;
global using InboxHero.TenantManagementService.Features.Tenants.GetMembers;
global using InboxHero.TenantManagementService.Features.Tenants.RemoveMember;
global using InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;
global using InboxHero.TenantManagementService.Grpc;
global using InboxHero.TenantManagementService.Grpc.Services;
global using InboxHero.TenantManagementService.Infrastructure;
global using InboxHero.TenantManagementService.Infrastructure.DbContexts;
global using InboxHero.TenantManagementService.Infrastructure.Keycloak;

global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Logging.Abstractions;
global using Microsoft.Extensions.Options;

global using NSubstitute;

global using Xunit;
