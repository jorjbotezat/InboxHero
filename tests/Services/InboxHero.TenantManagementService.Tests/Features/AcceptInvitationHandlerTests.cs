using System.Net;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;
using InboxHero.TenantManagementService.Infrastructure;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Features;

public sealed class AcceptInvitationHandlerTests
{
    [Fact]
    public async Task Handle_rejects_invalid_roles_before_looking_up_or_enabling_a_user()
    {
        await using var db = CreateDb();
        const string token = "invalid-role-token";
        db.Invitations.Add(Invitation(token, roles: ["NotARole"]));
        await db.SaveChangesAsync();
        var http = new RecordingHttpHandler();
        var handler = CreateHandler(db, http, new ThrowingGroups(), new NoOpLock());

        var action = () => handler.Handle(new AcceptInvitationCommand(token), CancellationToken.None);

        await action.Should().ThrowAsync<InboxHero.Shared.Exceptions.ValidationException>();
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_runs_the_non_mutating_domain_guard_before_any_keycloak_request()
    {
        await using var db = CreateDb();
        const string token = "expired-invitation-token";
        var invitation = Invitation(token);
        invitation = new Invitation
        {
            TenantId = invitation.TenantId,
            InviteeEmail = invitation.InviteeEmail,
            Roles = invitation.Roles,
            Token = invitation.Token,
            ExpiresAt = DateTime.UtcNow.AddMinutes(-1)
        };
        db.Invitations.Add(invitation);
        await db.SaveChangesAsync();
        var http = new RecordingHttpHandler();
        var handler = CreateHandler(db, http, new ThrowingGroups(), new NoOpLock());

        var action = () => handler.Handle(new AcceptInvitationCommand(token), CancellationToken.None);

        await action.Should().ThrowAsync<InboxHero.Shared.Exceptions.BadRequestException>();
        http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_restores_previously_disabled_account_when_group_sync_fails()
    {
        await using var db = CreateDb();
        const string token = "restore-enabled-token";
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(Tenant.Create(tenantId, "Test tenant"));
        db.Invitations.Add(Invitation(token, tenantId, [InboxHero.Shared.Auth.InboxHeroRoles.Analyst]));
        await db.SaveChangesAsync();

        var http = new RecordingHttpHandler();
        var handler = CreateHandler(db, http, new ThrowingGroups(), new NoOpLock());

        var action = () => handler.Handle(new AcceptInvitationCommand(token), CancellationToken.None);

        await action.Should().ThrowAsync<HttpRequestException>();
        http.EnabledUpdates.Should().Equal(true, false);
    }

    [Fact]
    public async Task Handle_restores_enabled_state_when_enable_request_fails_after_applying()
    {
        await using var db = CreateDb();
        const string token = "enable-timeout-token";
        var tenantId = Guid.NewGuid();
        db.Invitations.Add(Invitation(token, tenantId));
        await db.SaveChangesAsync();
        var http = new RecordingHttpHandler(failFirstEnable: true);
        var handler = CreateHandler(db, http, new NoOpGroups(), new NoOpLock());

        var action = () => handler.Handle(new AcceptInvitationCommand(token), CancellationToken.None);

        await action.Should().ThrowAsync<HttpRequestException>();
        http.EnabledUpdates.Should().Equal(true, false);
    }

    [Fact]
    public async Task Handle_reloads_invitation_after_membership_lock_and_rejects_a_concurrent_second_acceptance()
    {
        const string token = "concurrent-accept-token";
        var databaseName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        await using (var seed = CreateDb(databaseName))
        {
            var tenant = Tenant.Create(tenantId, "Test tenant");
            tenant.AddMembership("user-1", "invitee@example.test", [InboxHero.Shared.Auth.InboxHeroRoles.Analyst]);
            seed.Tenants.Add(tenant);
            seed.Invitations.Add(Invitation(token, tenantId, [InboxHero.Shared.Auth.InboxHeroRoles.Analyst]));
            await seed.SaveChangesAsync();
        }

        await using var firstDb = CreateDb(databaseName);
        await using var secondDb = CreateDb(databaseName);
        var membershipLock = new SerializingLock();
        var groups = new BlockingSuccessfulGroups();
        var first = CreateHandler(firstDb, new RecordingHttpHandler(), groups, membershipLock);
        var second = CreateHandler(secondDb, new RecordingHttpHandler(), groups, membershipLock);

        var firstTask = first.Handle(new AcceptInvitationCommand(token), CancellationToken.None);
        await groups.FirstReplacementStarted.Task;
        var secondTask = second.Handle(new AcceptInvitationCommand(token), CancellationToken.None);
        await membershipLock.SecondWaiterStarted.Task;
        groups.AllowFirstReplacement.TrySetResult();

        await firstTask;
        var secondAction = () => secondTask;

        await secondAction.Should().ThrowAsync<InboxHero.Shared.Exceptions.ConflictException>();
        groups.ReplacementCalls.Should().Be(1);
    }

    private static AcceptInvitationHandler CreateHandler(
        TenantManagementDbContext db,
        RecordingHttpHandler http,
        IKeycloakTenantGroupAdministration groups,
        ITenantMembershipOperationLock membershipLock) =>
        new(
            db,
            new SingleClientFactory(new HttpClient(http) { BaseAddress = new Uri("https://keycloak.test") }),
            Options.Create(new KeycloakAdminOptions { Realm = "inboxhero" }),
            groups,
            membershipLock,
            NullLogger<AcceptInvitationHandler>.Instance);

    private static TenantManagementDbContext CreateDb(string? databaseName = null) =>
        new(new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(databaseName ?? Guid.NewGuid().ToString())
            .Options);

    private static Invitation Invitation(string token, Guid? tenantId = null, string[]? roles = null) =>
        new()
        {
            TenantId = tenantId ?? Guid.NewGuid(),
            InviteeEmail = "invitee@example.test",
            Roles = roles ?? [InboxHero.Shared.Auth.InboxHeroRoles.Analyst],
            Token = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))),
            ExpiresAt = DateTime.UtcNow.AddHours(1)
        };

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class RecordingHttpHandler(bool failFirstEnable = false) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        public List<bool> EnabledUpdates { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            if (request.Method == HttpMethod.Get)
            {
                return Json("""[{"id":"user-1","enabled":false}]""");
            }

            if (request.Method == HttpMethod.Put && request.RequestUri!.AbsolutePath.EndsWith("/users/user-1", StringComparison.Ordinal))
            {
                var body = await request.Content!.ReadAsStringAsync(ct);
                EnabledUpdates.Add(body.Contains("\"enabled\":true", StringComparison.Ordinal));
                if (failFirstEnable && EnabledUpdates.Count == 1)
                {
                    throw new HttpRequestException("Keycloak enable request timed out after applying.");
                }
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    private sealed class ThrowingGroups : IKeycloakTenantGroupAdministration
    {
        public Task EnsureRoleGroupsAsync(Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct) => throw new HttpRequestException("Keycloak unavailable");
        public Task<IReadOnlyList<string>> GetUserTenantRoleGroupsAsync(string userId, Guid tenantId, CancellationToken ct) => throw new NotImplementedException();
        public Task<KeycloakTenantRoleMembershipChange> ReplaceUserTenantRoleGroupsAsync(string userId, Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct) => throw new HttpRequestException("Keycloak unavailable");
        public Task<KeycloakTenantRoleMembershipChange> RemoveUserTenantRoleGroupsAsync(string userId, Guid tenantId, CancellationToken ct) => throw new NotImplementedException();
    }

    private sealed class NoOpGroups : IKeycloakTenantGroupAdministration
    {
        public Task EnsureRoleGroupsAsync(Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct) => Task.CompletedTask;
        public Task<IReadOnlyList<string>> GetUserTenantRoleGroupsAsync(string userId, Guid tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<KeycloakTenantRoleMembershipChange> ReplaceUserTenantRoleGroupsAsync(string userId, Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct) => Task.FromResult(new KeycloakTenantRoleMembershipChange([]));
        public Task<KeycloakTenantRoleMembershipChange> RemoveUserTenantRoleGroupsAsync(string userId, Guid tenantId, CancellationToken ct) => Task.FromResult(new KeycloakTenantRoleMembershipChange([]));
    }

    private sealed class NoOpLock : ITenantMembershipOperationLock
    {
        public Task<IAsyncDisposable> AcquireAsync(Guid tenantId, string userId, CancellationToken ct) =>
            Task.FromResult<IAsyncDisposable>(new NoOpLease());

        private sealed class NoOpLease : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class SerializingLock : ITenantMembershipOperationLock
        {
            private readonly SemaphoreSlim _semaphore = new(1, 1);
            private int _acquisitions;
            public TaskCompletionSource SecondWaiterStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public async Task<IAsyncDisposable> AcquireAsync(Guid tenantId, string userId, CancellationToken ct)
            {
                if (Interlocked.Increment(ref _acquisitions) == 2)
                {
                    SecondWaiterStarted.TrySetResult();
                }

                await _semaphore.WaitAsync(ct);
                return new Lease(_semaphore);
            }

            private sealed class Lease(SemaphoreSlim semaphore) : IAsyncDisposable
            {
                public ValueTask DisposeAsync()
                {
                    semaphore.Release();
                    return ValueTask.CompletedTask;
                }
            }
        }

    private sealed class BlockingSuccessfulGroups : IKeycloakTenantGroupAdministration
        {
            public int ReplacementCalls { get; private set; }
            public TaskCompletionSource FirstReplacementStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource AllowFirstReplacement { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task EnsureRoleGroupsAsync(Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct) =>
                Task.CompletedTask;

            public Task<IReadOnlyList<string>> GetUserTenantRoleGroupsAsync(string userId, Guid tenantId, CancellationToken ct) =>
                Task.FromResult<IReadOnlyList<string>>([]);

            public async Task<KeycloakTenantRoleMembershipChange> ReplaceUserTenantRoleGroupsAsync(
                string userId, Guid tenantId, IReadOnlyCollection<string> roles, CancellationToken ct)
            {
                ReplacementCalls++;
                if (ReplacementCalls == 1)
                {
                    FirstReplacementStarted.TrySetResult();
                    await AllowFirstReplacement.Task.WaitAsync(ct);
                }

                return new KeycloakTenantRoleMembershipChange([]);
            }

            public Task<KeycloakTenantRoleMembershipChange> RemoveUserTenantRoleGroupsAsync(
                string userId, Guid tenantId, CancellationToken ct) =>
                Task.FromResult(new KeycloakTenantRoleMembershipChange([]));
    }
}
