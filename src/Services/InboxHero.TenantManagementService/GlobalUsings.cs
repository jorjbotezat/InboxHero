global using System;
global using System.ComponentModel.DataAnnotations;
global using System.Net.Http.Headers;
global using System.Security.Claims;
global using System.Security.Cryptography;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Serialization;

global using Grpc.Core;

global using InboxHero.Shared.Aspire;
global using InboxHero.Shared.Auth;
global using InboxHero.Shared.Ef;
global using InboxHero.Shared.Endpoints;
global using InboxHero.Shared.Exceptions;
global using InboxHero.Shared.Extensions;
global using InboxHero.Shared.Kernel.SeedWork;
global using InboxHero.Shared.TenantContext;
global using InboxHero.TenantManagementService;
global using InboxHero.TenantManagementService.Domain;
global using InboxHero.TenantManagementService.Domain.Events;
global using InboxHero.TenantManagementService.Features.Admin.GetAllTenants;
global using InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;
global using InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;
global using InboxHero.TenantManagementService.Features.Invitations.GetInvitationPreview;
global using InboxHero.TenantManagementService.Features.Invitations.StartHostedPasswordSetup;
global using InboxHero.TenantManagementService.Features.Tenants.GetMembers;
global using InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;
global using InboxHero.TenantManagementService.Infrastructure;
global using InboxHero.TenantManagementService.Infrastructure.DbContexts;
global using InboxHero.TenantManagementService.Infrastructure.Keycloak;
global using InboxHero.TenantManagementService.Serialization;

global using MediatR;

global using Microsoft.AspNetCore.Authorization;
global using Microsoft.AspNetCore.Mvc;
global using Microsoft.AspNetCore.WebUtilities;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.ChangeTracking;
global using Microsoft.EntityFrameworkCore.Design;
global using Microsoft.EntityFrameworkCore.Infrastructure;
global using Microsoft.EntityFrameworkCore.Metadata.Builders;
global using Microsoft.EntityFrameworkCore.Migrations;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Options;
