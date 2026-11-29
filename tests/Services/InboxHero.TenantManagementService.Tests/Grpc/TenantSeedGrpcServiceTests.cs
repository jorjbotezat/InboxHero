using FluentAssertions;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using InboxHero.Shared.Auth;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Grpc;
using InboxHero.TenantManagementService.Grpc.Services;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Grpc;

public sealed class TenantSeedGrpcServiceTests
{
    private static TenantManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TenantManagementDbContext(options);
    }

    [Fact]
    public async Task CreateDemoTenant_ValidRequest_CreatesTenantInKeycloakAndDatabase()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var keycloakService = Substitute.For<IKeycloakService>();
        var user = new KeycloakUser("u-owner-1", "owner@inboxhero.local", "owner@inboxhero.local", true, true, []);
        keycloakService.EnsureUserExistsByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(user);

        var service = new TenantSeedGrpcService(dbContext, keycloakService, NullLogger<TenantSeedGrpcService>.Instance);
        var context = CreateTestCallContext();

        var request = new CreateDemoTenantRequest
        {
            TenantName = "Test Demo Tenant",
            OwnerEmail = "owner@inboxhero.local"
        };

        // Act
        var response = await service.CreateDemoTenant(request, context);

        // Assert
        response.Success.Should().BeTrue();
        response.TenantId.Should().NotBeNullOrWhiteSpace();
        response.TenantName.Should().Be("Test Demo Tenant");
        response.OwnerEmail.Should().Be("owner@inboxhero.local");

        var tenantGuid = Guid.Parse(response.TenantId);
        var savedTenant = await dbContext.Tenants.Include(t => t.Memberships).FirstOrDefaultAsync(t => t.Id == tenantGuid, cancellationToken: TestContext.Current.CancellationToken);
        savedTenant.Should().NotBeNull();
        savedTenant.Name.Should().Be("Test Demo Tenant");
        savedTenant.Memberships.Should().HaveCount(1);
        savedTenant.Memberships[0].UserEmail.Should().Be("owner@inboxhero.local");
        savedTenant.Memberships[0].Roles.Should().Contain(InboxHeroRoles.TenantOwner);

        await keycloakService.Received(1).EnsureUserExistsByEmailAsync("owner@inboxhero.local", Arg.Any<CancellationToken>());
        await keycloakService.Received(1).EnsureTenantRoleGroupsAsync(tenantGuid, Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>());
        await keycloakService.Received(1).SetUserTenantRolesAsync("u-owner-1", tenantGuid, Arg.Is<IEnumerable<string>>(r => r.Contains(InboxHeroRoles.TenantOwner)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetTenants_ReturnsSavedTenants()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var keycloakService = Substitute.For<IKeycloakService>();

        var tenant1 = Tenant.Create(Guid.NewGuid(), "Tenant One");
        var tenant2 = Tenant.Create(Guid.NewGuid(), "Tenant Two");
        dbContext.Tenants.AddRange(tenant1, tenant2);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = new TenantSeedGrpcService(dbContext, keycloakService, NullLogger<TenantSeedGrpcService>.Instance);
        var context = CreateTestCallContext();

        // Act
        var response = await service.GetTenants(new GetTenantsRequest(), context);

        // Assert
        response.Tenants.Should().HaveCount(2);
        response.Tenants.Select(t => t.Name).Should().Contain(["Tenant One", "Tenant Two"]);
    }

    private static ServerCallContext CreateTestCallContext() => new TestServerCallContext();

    private sealed class TestServerCallContext : ServerCallContext
    {
        protected override string MethodCore => "TestMethod";
        protected override string HostCore => "localhost";
        protected override string PeerCore => "127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override Metadata RequestHeadersCore => [];
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override Metadata ResponseTrailersCore => [];
        protected override Status StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotImplementedException();
        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
    }
}
