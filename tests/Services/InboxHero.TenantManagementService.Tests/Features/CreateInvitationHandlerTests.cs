using System.Net;
using System.Text;
using FluentAssertions;
using InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;
using InboxHero.TenantManagementService.Infrastructure;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Features;

public sealed class CreateInvitationHandlerTests
{
    [Fact]
    public async Task Handle_creates_a_disabled_shadow_user_and_verifies_it_before_saving_the_invitation()
    {
        await using var db = CreateDb();
        var keycloak = new ShadowUserHandler(
            firstLookup: [],
            createStatus: HttpStatusCode.Created,
            subsequentLookup: [new KeycloakUser("user-1", "invitee@example.test", false)]);
        var handler = CreateHandler(db, keycloak);

        await handler.Handle(Command(), CancellationToken.None);

        keycloak.CreateCalls.Should().Be(1);
        keycloak.LookupCalls.Should().Be(1);
        (await db.Invitations.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Handle_treats_a_concurrent_create_conflict_as_idempotent_after_retrieving_the_user()
    {
        await using var db = CreateDb();
        var keycloak = new ShadowUserHandler(
            firstLookup: [],
            createStatus: HttpStatusCode.Conflict,
            subsequentLookup: [new KeycloakUser("user-1", "invitee@example.test", false)]);
        var handler = CreateHandler(db, keycloak);

        await handler.Handle(Command(), CancellationToken.None);

        keycloak.CreateCalls.Should().Be(1);
        keycloak.LookupCalls.Should().Be(2);
        (await db.Invitations.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Handle_does_not_save_an_invitation_when_keycloak_does_not_confirm_the_created_user()
    {
        await using var db = CreateDb();
        var keycloak = new ShadowUserHandler([], HttpStatusCode.Created, []);
        var handler = CreateHandler(db, keycloak);

        var action = () => handler.Handle(Command(), CancellationToken.None);

        await action.Should().ThrowAsync<KeycloakShadowUserProvisioningException>()
            .WithMessage("*did not confirm*");
        keycloak.LookupCalls.Should().Be(1);
        (await db.Invitations.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Handle_does_not_save_an_invitation_when_keycloak_rejects_user_creation()
    {
        await using var db = CreateDb();
        var keycloak = new ShadowUserHandler([], HttpStatusCode.BadRequest, []);
        var handler = CreateHandler(db, keycloak);

        var action = () => handler.Handle(Command(), CancellationToken.None);

        await action.Should().ThrowAsync<KeycloakShadowUserProvisioningException>()
            .WithMessage("*could not create*");
        (await db.Invitations.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Handle_translates_an_upstream_keycloak_timeout_when_the_caller_has_not_cancelled()
    {
        await using var db = CreateDb();
        var handler = CreateHandler(db, new TimeoutHandler());

        var action = () => handler.Handle(Command(), CancellationToken.None);

        await action.Should().ThrowAsync<KeycloakShadowUserProvisioningException>()
            .WithMessage("*timed out*");
        (await db.Invitations.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Handle_translates_a_resilience_timeout_when_the_caller_has_not_cancelled()
    {
        await using var db = CreateDb();
        var handler = CreateHandler(db, new ResilienceTimeoutHandler());

        var action = () => handler.Handle(Command(), CancellationToken.None);

        await action.Should().ThrowAsync<KeycloakShadowUserProvisioningException>()
            .WithMessage("*timed out*");
        (await db.Invitations.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Handle_preserves_caller_cancellation()
    {
        await using var db = CreateDb();
        var handler = CreateHandler(db, new TimeoutHandler());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var action = () => handler.Handle(Command(), cancellation.Token);

        await action.Should().ThrowAsync<OperationCanceledException>();
        (await db.Invitations.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Handle_deletes_only_the_shadow_user_created_by_this_request_when_persistence_fails()
    {
        await using var db = CreateDb(new ThrowOnSaveChangesInterceptor(new InvalidOperationException("SQL unavailable")));
        var keycloak = new ShadowUserHandler(
            firstLookup: [],
            createStatus: HttpStatusCode.Created,
            subsequentLookup: [new KeycloakUser("user-1", "invitee@example.test", false)]);
        var handler = CreateHandler(db, keycloak);

        var action = () => handler.Handle(Command(), CancellationToken.None);

        await action.Should().ThrowAsync<InvalidOperationException>().WithMessage("SQL unavailable");
        keycloak.DeleteCalls.Should().Be(1);
        (await db.Invitations.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Handle_deletes_the_created_shadow_user_when_persistence_is_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        await using var db = CreateDb(new CancelAndThrowSaveChangesInterceptor(cancellation));
        var keycloak = new ShadowUserHandler(
            firstLookup: [],
            createStatus: HttpStatusCode.Created,
            subsequentLookup: [new KeycloakUser("user-1", "invitee@example.test", false)]);
        var handler = CreateHandler(db, keycloak);

        var action = () => handler.Handle(Command(), cancellation.Token);

        await action.Should().ThrowAsync<OperationCanceledException>();
        keycloak.DeleteCalls.Should().Be(1);
        (await db.Invitations.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Handle_does_not_delete_an_existing_user_when_persistence_fails()
    {
        await using var db = CreateDb(new ThrowOnSaveChangesInterceptor(new InvalidOperationException("SQL unavailable")));
        var keycloak = new ShadowUserHandler(
            firstLookup: [new KeycloakUser("existing-user", "invitee@example.test", false)],
            createStatus: HttpStatusCode.Created,
            subsequentLookup: []);
        var handler = CreateHandler(db, keycloak);

        var action = () => handler.Handle(Command(), CancellationToken.None);

        await action.Should().ThrowAsync<InvalidOperationException>().WithMessage("SQL unavailable");
        keycloak.CreateCalls.Should().Be(0);
        keycloak.DeleteCalls.Should().Be(0);
    }

    [Fact]
    public async Task Handle_aggregates_a_shadow_user_compensation_failure_with_the_persistence_failure()
    {
        await using var db = CreateDb(new ThrowOnSaveChangesInterceptor(new InvalidOperationException("SQL unavailable")));
        var keycloak = new ShadowUserHandler(
            firstLookup: [],
            createStatus: HttpStatusCode.Created,
            subsequentLookup: [new KeycloakUser("user-1", "invitee@example.test", false)],
            deleteStatus: HttpStatusCode.InternalServerError);
        var handler = CreateHandler(db, keycloak);

        var action = () => handler.Handle(Command(), CancellationToken.None);

        var exception = await action.Should().ThrowAsync<AggregateException>();
        exception.Which.InnerExceptions.Should().ContainSingle(e => e.Message == "SQL unavailable");
        exception.Which.InnerExceptions.Should().ContainSingle(e => e is HttpRequestException);
    }

    private static CreateInvitationHandler CreateHandler(TenantManagementDbContext db, HttpMessageHandler keycloak) =>
        new(
            db,
            new SingleClientFactory(new HttpClient(keycloak) { BaseAddress = new Uri("https://keycloak.test") }),
            Options.Create(new KeycloakAdminOptions { Realm = "inboxhero" }),
            Options.Create(new TenantManagementOptions { FrontendBaseUrl = "https://web.test" }),
            new NoOpProvisioningLock(),
            NullLogger<CreateInvitationHandler>.Instance);

    private static CreateInvitationCommand Command() =>
        new(Guid.NewGuid(), "invitee@example.test", ["Analyst"]);

    private static TenantManagementDbContext CreateDb(SaveChangesInterceptor? interceptor = null)
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString());
        if (interceptor is not null)
        {
            options.AddInterceptors(interceptor);
        }

        return new TenantManagementDbContext(options.Options);
    }

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class NoOpProvisioningLock : IKeycloakShadowUserProvisioningLock
    {
        public Task<IAsyncDisposable> AcquireAsync(string realm, string normalizedEmail, CancellationToken ct) =>
            Task.FromResult<IAsyncDisposable>(new Lease());

        private sealed class Lease : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class ShadowUserHandler(
        KeycloakUser[] firstLookup,
        HttpStatusCode createStatus,
        KeycloakUser[] subsequentLookup,
        HttpStatusCode deleteStatus = HttpStatusCode.NoContent) : HttpMessageHandler
    {
        public int CreateCalls { get; private set; }
        public int DeleteCalls { get; private set; }
        public int LookupCalls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method == HttpMethod.Get &&
                request.RequestUri!.AbsolutePath.EndsWith("/users/user-1", StringComparison.Ordinal))
            {
                var user = subsequentLookup.FirstOrDefault();
                return Task.FromResult(user is null
                    ? new HttpResponseMessage(HttpStatusCode.NotFound)
                    : Json(user));
            }

            if (request.Method == HttpMethod.Get)
            {
                LookupCalls++;
                return Task.FromResult(Json(LookupCalls == 1 ? firstLookup : subsequentLookup));
            }

            if (request.Method == HttpMethod.Post)
            {
                CreateCalls++;
                var response = new HttpResponseMessage(createStatus);
                if ((int)createStatus is >= 200 and < 300)
                {
                    response.Headers.Location = new Uri("/admin/realms/inboxhero/users/user-1", UriKind.Relative);
                }

                return Task.FromResult(response);
            }

            if (request.Method == HttpMethod.Delete)
            {
                DeleteCalls++;
                return Task.FromResult(new HttpResponseMessage(deleteStatus));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static HttpResponseMessage Json(KeycloakUser[] users) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                System.Text.Json.JsonSerializer.Serialize(users),
                Encoding.UTF8,
                "application/json")
        };

        private static HttpResponseMessage Json(KeycloakUser user) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                System.Text.Json.JsonSerializer.Serialize(user),
                Encoding.UTF8,
                "application/json")
        };
    }

    private sealed class TimeoutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromException<HttpResponseMessage>(new TaskCanceledException("Keycloak request timed out"));
    }

    private sealed class ResilienceTimeoutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromException<HttpResponseMessage>(
                new Polly.Timeout.TimeoutRejectedException("Keycloak resilience timeout"));
    }

    private sealed class ThrowOnSaveChangesInterceptor(Exception exception) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken ct = default) =>
            ValueTask.FromException<InterceptionResult<int>>(exception);
    }

    private sealed class CancelAndThrowSaveChangesInterceptor(CancellationTokenSource cancellation)
        : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken ct = default)
        {
            cancellation.Cancel();
            return ValueTask.FromException<InterceptionResult<int>>(
                new OperationCanceledException(cancellation.Token));
        }
    }

    private sealed record KeycloakUser(string Id, string Email, bool Enabled);
}
