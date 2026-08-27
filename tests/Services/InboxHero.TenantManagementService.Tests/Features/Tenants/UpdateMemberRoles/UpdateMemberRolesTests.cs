using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.Shared.Exceptions;
using InboxHero.Shared.TenantContext;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;
using InboxHero.TenantManagementService.Infrastructure;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Features.Tenants.UpdateMemberRoles;

public sealed class UpdateMemberRolesTests
{
    private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Fact]
    public async Task Handler_replaces_target_tenant_roles_and_persists_canonical_distinct_roles()
    {
        await using var db = CreateDbContext();
        var tenant = AddMember(db);
        var groups = new RecordingTenantGroups([InboxHeroRoles.TenantOwner]);
        var membershipLock = new RecordingLock();
        var handler = new UpdateMemberRolesHandler(
            db, groups, membershipLock, NullLogger<UpdateMemberRolesHandler>.Instance);

        await handler.Handle(
            new UpdateMemberRolesCommand(
                TenantId,
                "user-1",
                ["analyst", "TENANTOWNER", "Analyst"]),
            CancellationToken.None);

        tenant.Memberships.Single().Roles.Should().Equal(
            InboxHeroRoles.Analyst,
            InboxHeroRoles.TenantOwner);
        groups.Replacements.Should().ContainSingle()
            .Which.Roles.Should().Equal(InboxHeroRoles.Analyst, InboxHeroRoles.TenantOwner);
        membershipLock.Acquisitions.Should().ContainSingle()
            .Which.Should().Be((TenantId, "user-1"));
        await db.SaveChangesAsync();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("PlatformAdmin")]
    [InlineData("NotARole")]
    public async Task Handler_rejects_null_empty_or_non_assignable_roles(string? role)
    {
        await using var db = CreateDbContext();
        AddMember(db);
        var handler = new UpdateMemberRolesHandler(
            db,
            new RecordingTenantGroups([]),
            new RecordingLock(),
            NullLogger<UpdateMemberRolesHandler>.Instance);
        IReadOnlyCollection<string>? roles = role is null ? null : role.Length == 0 ? [] : [role];

        var action = () => handler.Handle(
            new UpdateMemberRolesCommand(TenantId, "user-1", roles),
            CancellationToken.None);

        await action.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Handler_returns_not_found_when_membership_does_not_exist()
    {
        await using var db = CreateDbContext();
        db.Tenants.Add(Tenant.Create(TenantId, "Tenant A"));
        await db.SaveChangesAsync();
        var handler = new UpdateMemberRolesHandler(
            db,
            new RecordingTenantGroups([]),
            new RecordingLock(),
            NullLogger<UpdateMemberRolesHandler>.Instance);

        var action = () => handler.Handle(
            new UpdateMemberRolesCommand(TenantId, "absent-user", [InboxHeroRoles.Analyst]),
            CancellationToken.None);

        await action.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handler_does_not_update_sql_when_keycloak_role_replacement_fails()
    {
        await using var db = CreateDbContext();
        var tenant = AddMember(db);
        var handler = new UpdateMemberRolesHandler(
            db,
            new ThrowingTenantGroups(),
            new RecordingLock(),
            NullLogger<UpdateMemberRolesHandler>.Instance);

        var action = () => handler.Handle(
            new UpdateMemberRolesCommand(TenantId, "user-1", [InboxHeroRoles.Analyst]),
            CancellationToken.None);

        await action.Should().ThrowAsync<InvalidOperationException>();
        tenant.Memberships.Single().Roles.Should().Equal(InboxHeroRoles.TenantOwner);
    }

    [Fact]
    public async Task Handler_restores_keycloak_roles_when_sql_persistence_fails()
    {
        var databaseName = Guid.NewGuid().ToString();
        await using (var seedDb = CreateDbContext(databaseName))
        {
            AddMember(seedDb);
        }

        await using var db = CreateDbContext(databaseName, new ThrowingSaveChangesInterceptor());
        var groups = new RecordingTenantGroups([InboxHeroRoles.TenantOwner]);
        var handler = new UpdateMemberRolesHandler(
            db, groups, new RecordingLock(), NullLogger<UpdateMemberRolesHandler>.Instance);

        var action = () => handler.Handle(
            new UpdateMemberRolesCommand(TenantId, "user-1", [InboxHeroRoles.Analyst]),
            CancellationToken.None);

        await action.Should().ThrowAsync<InvalidOperationException>();
        groups.Replacements.Should().HaveCount(2);
        groups.Replacements[0].Roles.Should().Equal(InboxHeroRoles.Analyst);
        groups.Replacements[1].Roles.Should().Equal(InboxHeroRoles.TenantOwner);
    }

    [Fact]
    public async Task Handler_serializes_concurrent_membership_changes_for_different_users_in_the_same_tenant()
    {
        var databaseName = Guid.NewGuid().ToString();
        await using (var seedDb = CreateDbContext(databaseName))
        {
            var tenant = Tenant.Create(TenantId, "Tenant A");
            tenant.AddMembership("user-1", "user-1@example.test", [InboxHeroRoles.TenantOwner]);
            tenant.AddMembership("user-2", "user-2@example.test", [InboxHeroRoles.Analyst]);
            seedDb.Tenants.Add(tenant);
            await seedDb.SaveChangesAsync();
        }

        await using var firstDb = CreateDbContext(databaseName, new TenantVersionOnMembershipSaveInterceptor());
        await using var secondDb = CreateDbContext(databaseName, new TenantVersionOnMembershipSaveInterceptor());
        var membershipLock = new TenantAggregateSerializingLock();
        var groups = new BlockingTenantGroups();
        var firstHandler = new UpdateMemberRolesHandler(
            firstDb, groups, membershipLock, NullLogger<UpdateMemberRolesHandler>.Instance);
        var secondHandler = new UpdateMemberRolesHandler(
            secondDb, groups, membershipLock, NullLogger<UpdateMemberRolesHandler>.Instance);

        var firstTask = firstHandler.Handle(
            new UpdateMemberRolesCommand(TenantId, "user-1", [InboxHeroRoles.Analyst]),
            CancellationToken.None);
        await groups.FirstReplacementStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var secondTask = secondHandler.Handle(
            new UpdateMemberRolesCommand(TenantId, "user-2", [InboxHeroRoles.TenantOwner]),
            CancellationToken.None);
        await membershipLock.SecondAcquisitionStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        groups.AllowFirstReplacement.TrySetResult();
        await Task.WhenAll(firstTask, secondTask);

        groups.MaximumConcurrentReplacements.Should().Be(1);
        membershipLock.Acquisitions.Should().Equal(
            (TenantId, "user-1"),
            (TenantId, "user-2"));

        await using var verifyDb = CreateDbContext(databaseName);
        var memberships = await verifyDb.TenantMemberships
            .Where(m => m.TenantId == TenantId)
            .ToDictionaryAsync(m => m.UserId);
        memberships["user-1"].Roles.Should().Equal(InboxHeroRoles.Analyst);
        memberships["user-2"].Roles.Should().Equal(InboxHeroRoles.TenantOwner);
    }

    [Fact]
    public void Endpoint_maps_the_expected_route_and_owner_policy()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddMediatR(configuration =>
            configuration.RegisterServicesFromAssemblyContaining<UpdateMemberRolesHandler>());
        builder.Services.AddScoped<ITenantContext>(_ => new StubTenantContext(Guid.Empty, []));
        using var app = builder.Build();
        new UpdateMemberRolesEndpoint().MapEndpoint(app);

        var endpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single();

        endpoint.RoutePattern.RawText.Should().Be("/tenants/{tenantId:guid}/members/{userId}/roles");
        endpoint.Metadata.GetMetadata<AuthorizeAttribute>()!.Policy
            .Should().Be(InboxHeroPolicies.RequiresTenantOwner);
    }

    [Fact]
    public async Task Endpoint_forbids_a_route_tenant_that_is_not_the_active_tenant()
    {
        var method = typeof(UpdateMemberRolesEndpoint).GetMethod(
            "HandleAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;

        var result = await (Task<IResult>)method.Invoke(
            null,
            [
                Guid.NewGuid(),
                "user-1",
                new UpdateMemberRolesRequest([InboxHeroRoles.Analyst]),
                null!,
                new StubTenantContext(TenantId, [InboxHeroRoles.TenantOwner]),
                CancellationToken.None
            ])!;

        result.GetType().Name.Should().Be("ForbidHttpResult");
    }

    [Fact]
    public async Task Platform_admin_satisfies_tenant_owner_requirement()
    {
        var tenantContext = new StubTenantContext(TenantId, [InboxHeroRoles.PlatformAdmin]);
        var handler = new TenantRoleHandler(tenantContext);
        var requirement = new TenantRoleRequirement(InboxHeroRoles.TenantOwner);
        var context = new AuthorizationHandlerContext([requirement], new System.Security.Claims.ClaimsPrincipal(), null);

        await handler.HandleAsync(context);

        context.HasSucceeded.Should().BeTrue();
    }

    private static TenantManagementDbContext CreateDbContext(
        string? databaseName = null,
        params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(databaseName ?? Guid.NewGuid().ToString());
        options.AddInterceptors(interceptors);
        return new TenantManagementDbContext(options.Options);
    }

    private static Tenant AddMember(TenantManagementDbContext db)
    {
        var tenant = Tenant.Create(TenantId, "Tenant A");
        tenant.AddMembership("user-1", "user-1@example.test", [InboxHeroRoles.TenantOwner]);
        db.Tenants.Add(tenant);
        db.SaveChanges();
        return tenant;
    }

    private sealed class RecordingTenantGroups(IReadOnlyList<string> previousRoles) : IKeycloakTenantGroupAdministration
    {
        public List<(string UserId, Guid TenantId, IReadOnlyCollection<string> Roles)> Replacements { get; } = [];

        public Task EnsureRoleGroupsAsync(Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<string>> GetUserTenantRoleGroupsAsync(string userId, Guid tenantId, CancellationToken ct) =>
            Task.FromResult(previousRoles);

        public Task<KeycloakTenantRoleMembershipChange> ReplaceUserTenantRoleGroupsAsync(
            string userId, Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct)
        {
            Replacements.Add((userId, tenantId, roles));
            return Task.FromResult(new KeycloakTenantRoleMembershipChange(previousRoles));
        }

        public Task<KeycloakTenantRoleMembershipChange> RemoveUserTenantRoleGroupsAsync(
            string userId, Guid tenantId, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class ThrowingTenantGroups : IKeycloakTenantGroupAdministration
    {
        public Task EnsureRoleGroupsAsync(Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<string>> GetUserTenantRoleGroupsAsync(string userId, Guid tenantId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<string>>([]);

        public Task<KeycloakTenantRoleMembershipChange> ReplaceUserTenantRoleGroupsAsync(
            string userId, Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct) =>
            Task.FromException<KeycloakTenantRoleMembershipChange>(new InvalidOperationException("Keycloak failed"));

        public Task<KeycloakTenantRoleMembershipChange> RemoveUserTenantRoleGroupsAsync(
            string userId, Guid tenantId, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class StubTenantContext(Guid tenantId, IReadOnlyList<string> roles) : ITenantContext
    {
        public Guid TenantId { get; } = tenantId;
        public IReadOnlyList<string> Roles { get; } = roles;
    }

    private sealed class ThrowingSaveChangesInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("SQL persistence failed");
    }

    private sealed class RecordingLock : ITenantMembershipOperationLock
    {
        public List<(Guid TenantId, string UserId)> Acquisitions { get; } = [];

        public Task<IAsyncDisposable> AcquireAsync(Guid tenantId, string userId, CancellationToken ct)
        {
            Acquisitions.Add((tenantId, userId));
            return Task.FromResult<IAsyncDisposable>(new Lease());
        }

        private sealed class Lease : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class TenantAggregateSerializingLock : ITenantMembershipOperationLock
    {
        private readonly Dictionary<Guid, SemaphoreSlim> _tenantLocks = [];
        private readonly object _gate = new();
        private int _acquisitionAttempts;

        public List<(Guid TenantId, string UserId)> Acquisitions { get; } = [];
        public TaskCompletionSource SecondAcquisitionStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<IAsyncDisposable> AcquireAsync(Guid tenantId, string userId, CancellationToken ct)
        {
            SemaphoreSlim tenantLock;
            lock (_gate)
            {
                if (Interlocked.Increment(ref _acquisitionAttempts) == 2)
                {
                    SecondAcquisitionStarted.TrySetResult();
                }

                Acquisitions.Add((tenantId, userId));
                if (!_tenantLocks.TryGetValue(tenantId, out tenantLock!))
                {
                    tenantLock = new SemaphoreSlim(1, 1);
                    _tenantLocks.Add(tenantId, tenantLock);
                }
            }

            await tenantLock.WaitAsync(ct);
            return new Lease(tenantLock);
        }

        private sealed class Lease(SemaphoreSlim tenantLock) : IAsyncDisposable
        {
            public ValueTask DisposeAsync()
            {
                tenantLock.Release();
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class BlockingTenantGroups : IKeycloakTenantGroupAdministration
    {
        private int _replacementCalls;
        private int _activeReplacements;
        private int _maximumConcurrentReplacements;

        public TaskCompletionSource FirstReplacementStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource AllowFirstReplacement { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int MaximumConcurrentReplacements => _maximumConcurrentReplacements;

        public Task EnsureRoleGroupsAsync(Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<string>> GetUserTenantRoleGroupsAsync(
            string userId,
            Guid tenantId,
            CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<string>>([]);

        public async Task<KeycloakTenantRoleMembershipChange> ReplaceUserTenantRoleGroupsAsync(
            string userId,
            Guid tenantId,
            IReadOnlyCollection<string> roles,
            CancellationToken ct)
        {
            var activeReplacements = Interlocked.Increment(ref _activeReplacements);
            UpdateMaximumConcurrentReplacements(activeReplacements);
            try
            {
                if (Interlocked.Increment(ref _replacementCalls) == 1)
                {
                    FirstReplacementStarted.TrySetResult();
                    await AllowFirstReplacement.Task.WaitAsync(ct);
                }

                return new KeycloakTenantRoleMembershipChange([]);
            }
            finally
            {
                Interlocked.Decrement(ref _activeReplacements);
            }
        }

        public Task<KeycloakTenantRoleMembershipChange> RemoveUserTenantRoleGroupsAsync(
            string userId,
            Guid tenantId,
            CancellationToken ct) =>
            throw new NotSupportedException();

        private void UpdateMaximumConcurrentReplacements(int activeReplacements)
        {
            while (true)
            {
                var currentMaximum = _maximumConcurrentReplacements;
                if (activeReplacements <= currentMaximum ||
                    Interlocked.CompareExchange(
                        ref _maximumConcurrentReplacements,
                        activeReplacements,
                        currentMaximum) == currentMaximum)
                {
                    return;
                }
            }
        }
    }

    private sealed class TenantVersionOnMembershipSaveInterceptor : SaveChangesInterceptor
    {
        public override InterceptionResult<int> SavingChanges(
            DbContextEventData eventData,
            InterceptionResult<int> result)
        {
            BumpTenantVersions(eventData.Context);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            BumpTenantVersions(eventData.Context);
            return ValueTask.FromResult(result);
        }

        private static void BumpTenantVersions(DbContext? context)
        {
            if (context is null)
            {
                return;
            }

            var changedTenantIds = context.ChangeTracker.Entries<TenantMembership>()
                .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                .Select(entry => entry.Entity.TenantId)
                .Distinct();

            foreach (var tenantId in changedTenantIds)
            {
                var tenant = context.ChangeTracker.Entries<Tenant>()
                    .Select(entry => entry.Entity)
                    .SingleOrDefault(candidate => candidate.Id == tenantId);
                if (tenant is not null)
                {
                    tenant.Version = Guid.CreateVersion7();
                }
            }
        }
    }
}
