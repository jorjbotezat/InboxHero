using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.Shared.TenantContext;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace InboxHero.Shared.Tests;

public class TenantMiddlewareTests
{
    private static readonly Guid Tenant1 = Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af");
    private static readonly Guid Tenant2 = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid UnknownTenant = Guid.Parse("99999999-9999-9999-9999-999999999999");

    private readonly CurrentTenantContext _tenantContext = new();
    private bool _nextCalled;

    private TenantMiddleware CreateMiddleware() =>
        new(_ =>
        {
            _nextCalled = true;
            return Task.CompletedTask;
        }, NullLogger<TenantMiddleware>.Instance);

    private static DefaultHttpContext CreateHttpContext(string path = "/api/campaigns")
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        return context;
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/alive")]
    [InlineData("/openapi")]
    [InlineData("/swagger")]
    [InlineData("/scalar")]
    [InlineData("/api/t/invitations")]
    [InlineData("/api/images/logo.png")]
    [InlineData("/api/admin/tenants")]
    [InlineData("/admin")]
    [InlineData("/admin/tenants")]
    public async Task InvokeAsync_OnInfrastructureEndpoints_SkipsMiddleware(string endpointPath)
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext(endpointPath);

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeTrue();
        _tenantContext.TenantId.Should().Be(Guid.Empty);
    }

    [Fact]
    public async Task InvokeAsync_OnGrpcRequest_SkipsMiddleware()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        context.Request.ContentType = "application/grpc";

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeTrue();
        _tenantContext.TenantId.Should().Be(Guid.Empty);
    }

    [Fact]
    public async Task InvokeAsync_OnAllowAnonymousEndpoint_SkipsMiddleware()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var endpoint = new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new AllowAnonymousAttribute()),
            "AnonymousEndpoint");
        context.SetEndpoint(endpoint);

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeTrue();
        _tenantContext.TenantId.Should().Be(Guid.Empty);
    }

    [Fact]
    public async Task InvokeAsync_UnauthenticatedUser_Returns401ProblemDetails()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity()); // IsAuthenticated = false

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);

        var problem = await ReadProblemResponseAsync(context);
        problem.Status.Should().Be(401);
        problem.Title.Should().Be("Unauthorized");
        problem.Detail.Should().Be("Authentication required");
        problem.Type.Should().Be("https://httpstatuses.com/401");
        problem.Instance.Should().Be(context.Request.Path);
    }

    [Fact]
    public async Task InvokeAsync_PlatformAdminWithValidTenantHeader_SetsTenantAndRoleAndCallsNext()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "admin@inboxhero.local"),
            new Claim(ClaimTypes.Role, InboxHeroRoles.PlatformAdmin)
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);
        context.Request.Headers["X-Tenant-Id"] = Tenant1.ToString();

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeTrue();
        _tenantContext.TenantId.Should().Be(Tenant1);
        _tenantContext.Roles.Should().ContainSingle().Which.Should().Be(InboxHeroRoles.PlatformAdmin);
    }

    [Fact]
    public async Task InvokeAsync_PlatformAdminMissingHeader_Returns400ProblemDetails()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "admin@inboxhero.local"),
            new Claim(ClaimTypes.Role, InboxHeroRoles.PlatformAdmin)
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);

        var problem = await ReadProblemResponseAsync(context);
        problem.Status.Should().Be(400);
        problem.Title.Should().Be("Bad Request");
        problem.Detail.Should().Be("Missing or invalid X-Tenant-Id header");
    }

    [Fact]
    public async Task InvokeAsync_PlatformAdminInvalidHeader_Returns400ProblemDetails()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "admin@inboxhero.local"),
            new Claim(ClaimTypes.Role, InboxHeroRoles.PlatformAdmin)
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);
        context.Request.Headers["X-Tenant-Id"] = "invalid-guid";

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);

        var problem = await ReadProblemResponseAsync(context);
        problem.Status.Should().Be(400);
        problem.Title.Should().Be("Bad Request");
        problem.Detail.Should().Be("Missing or invalid X-Tenant-Id header");
    }

    [Fact]
    public async Task InvokeAsync_PlatformAdminEmptyGuidHeader_Returns400ProblemDetails()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "admin@inboxhero.local"),
            new Claim(ClaimTypes.Role, InboxHeroRoles.PlatformAdmin)
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);
        context.Request.Headers["X-Tenant-Id"] = Guid.Empty.ToString();

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task InvokeAsync_UserWithNoGroupsClaim_Returns403ProblemDetails()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "user@inboxhero.local")
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        var problem = await ReadProblemResponseAsync(context);
        problem.Status.Should().Be(403);
        problem.Title.Should().Be("Forbidden");
        problem.Detail.Should().Be("User has no tenant memberships");
    }

    [Fact]
    public async Task InvokeAsync_UserWithInvalidRolePaths_Returns403ProblemDetails()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "user@inboxhero.local"),
            new Claim("groups", "/other/path/role")
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        var problem = await ReadProblemResponseAsync(context);
        problem.Status.Should().Be(403);
        problem.Title.Should().Be("Forbidden");
        problem.Detail.Should().Be("User has no tenant memberships");
    }

    [Fact]
    public async Task InvokeAsync_UserWithLegacyMembershipClaim_AutoInjectsTenantIdAndRoles()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var legacyMemberships = JsonSerializer.Serialize(new[]
        {
            new MembershipClaim(Tenant1.ToString(), [InboxHeroRoles.TenantOwner, InboxHeroRoles.PlatformAdmin])
        });
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "user@inboxhero.local"),
            new Claim("memberships", legacyMemberships)
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeTrue();
        _tenantContext.TenantId.Should().Be(Tenant1);
        _tenantContext.Roles.Should().ContainSingle().Which.Should().Be(InboxHeroRoles.TenantOwner);
    }

    [Fact]
    public async Task InvokeAsync_UserWithGroupAndLegacyMembershipClaims_UsesGroupRoles()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var legacyMemberships = JsonSerializer.Serialize(new[]
        {
            new MembershipClaim(Tenant1.ToString(), [InboxHeroRoles.TenantOwner])
        });
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "user@inboxhero.local"),
            new Claim("groups", $"/tenants/{Tenant1}/Analyst"),
            new Claim("memberships", legacyMemberships)
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeTrue();
        _tenantContext.Roles.Should().ContainSingle().Which.Should().Be(InboxHeroRoles.Analyst);
    }

    [Fact]
    public async Task InvokeAsync_UserSingleTenant_AutoInjectsTenantIdAndRoles()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "user@inboxhero.local"),
            new Claim("groups", $"/tenants/{Tenant1}/TenantOwner"),
            new Claim("groups", $"/tenants/{Tenant1}/CampaignManager")
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeTrue();
        _tenantContext.TenantId.Should().Be(Tenant1);
        _tenantContext.Roles.Should().BeEquivalentTo(InboxHeroRoles.TenantOwner, InboxHeroRoles.CampaignManager);
    }

    [Fact]
    public async Task InvokeAsync_UserMultipleTenantsMissingHeader_Returns400ProblemDetails()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "user@inboxhero.local"),
            new Claim("groups", $"/tenants/{Tenant1}/TenantOwner"),
            new Claim("groups", $"/tenants/{Tenant2}/Analyst")
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);

        var problem = await ReadProblemResponseAsync(context);
        problem.Status.Should().Be(400);
        problem.Title.Should().Be("Bad Request");
        problem.Detail.Should().Be("Missing required header: X-Tenant-Id. User has access to multiple tenants.");
    }

    [Fact]
    public async Task InvokeAsync_UserMultipleTenantsWithValidHeader_ResolvesTenantAndRoles()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "user@inboxhero.local"),
            new Claim("groups", $"/tenants/{Tenant1}/TenantOwner"),
            new Claim("groups", $"/tenants/{Tenant2}/Analyst")
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);
        context.Request.Headers["X-Tenant-Id"] = Tenant2.ToString();

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeTrue();
        _tenantContext.TenantId.Should().Be(Tenant2);
        _tenantContext.Roles.Should().ContainSingle().Which.Should().Be(InboxHeroRoles.Analyst);
    }

    [Fact]
    public async Task InvokeAsync_UserWithInvalidGuidHeader_Returns400ProblemDetails()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "user@inboxhero.local"),
            new Claim("groups", $"/tenants/{Tenant1}/TenantOwner")
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);
        context.Request.Headers["X-Tenant-Id"] = "not-a-valid-guid";

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);

        var problem = await ReadProblemResponseAsync(context);
        problem.Status.Should().Be(400);
        problem.Title.Should().Be("Bad Request");
        problem.Detail.Should().Be("Invalid X-Tenant-Id header value. Must be a valid non-empty GUID.");
    }

    [Fact]
    public async Task InvokeAsync_UserHeaderForUnassignedTenant_Returns403ProblemDetails()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "user@inboxhero.local"),
            new Claim("groups", $"/tenants/{Tenant1}/TenantOwner")
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);
        context.Request.Headers["X-Tenant-Id"] = UnknownTenant.ToString();

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        var problem = await ReadProblemResponseAsync(context);
        problem.Status.Should().Be(403);
        problem.Title.Should().Be("Forbidden");
        problem.Detail.Should().Be($"User does not have access to tenant {UnknownTenant}");
    }

    private static async Task<ProblemResponseDto> ReadProblemResponseAsync(HttpContext context)
    {
        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(context.Response.Body);
        var json = await reader.ReadToEndAsync(context.RequestAborted);
        return JsonSerializer.Deserialize<ProblemResponseDto>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        })!;
    }

    private sealed record ProblemResponseDto(
        string Type,
        string Title,
        int Status,
        string Detail,
        string Instance);
}
