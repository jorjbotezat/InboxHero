using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.Shared.TenantContext;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace InboxHero.Shared.Tests.Auth;

public class TenantMiddlewareTests
{
    private readonly ILogger<TenantMiddleware> _logger;
    private readonly RequestDelegate _next;

    public TenantMiddlewareTests()
    {
        _logger = Substitute.For<ILogger<TenantMiddleware>>();
        _next = Substitute.For<RequestDelegate>();
    }

    [Fact]
    public async Task InvokeAsync_ValidTenantId_PopulatesTenantContext()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var memberships = new List<MembershipClaim>
        {
            new(tenantId.ToString(), new[] { "CampaignManager", "Analyst" })
        };
        var context = CreateContext(
            isAuthenticated: true,
            tenantIdHeader: tenantId.ToString(),
            memberships: memberships);
        var tenantContext = new CurrentTenantContext();
        var middleware = new TenantMiddleware(_next, _logger);

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        await _next.Received(1).Invoke(context);
        tenantContext.TenantId.Should().Be(tenantId);
        tenantContext.Roles.Should().BeEquivalentTo("CampaignManager", "Analyst");
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task InvokeAsync_TenantIdNotInMemberships_Returns403()
    {
        // Arrange
        var requestedTenantId = Guid.NewGuid();
        var actualMembership = Guid.NewGuid();
        var memberships = new List<MembershipClaim>
        {
            new(actualMembership.ToString(), new[] { "CampaignManager" })
        };
        var context = CreateContext(
            isAuthenticated: true,
            tenantIdHeader: requestedTenantId.ToString(),
            memberships: memberships);
        var tenantContext = new CurrentTenantContext();
        var middleware = new TenantMiddleware(_next, _logger);

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        await _next.DidNotReceive().Invoke(Arg.Any<HttpContext>());
        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }

    [Fact]
    public async Task InvokeAsync_MissingHeader_SingleMembership_AutoInjectsTenantId()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var memberships = new List<MembershipClaim>
        {
            new(tenantId.ToString(), new[] { "TenantOwner" })
        };
        var context = CreateContext(
            isAuthenticated: true,
            tenantIdHeader: null,  // No header provided
            memberships: memberships);
        var tenantContext = new CurrentTenantContext();
        var middleware = new TenantMiddleware(_next, _logger);

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        await _next.Received(1).Invoke(context);
        tenantContext.TenantId.Should().Be(tenantId);
        tenantContext.Roles.Should().BeEquivalentTo("TenantOwner");
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task InvokeAsync_MissingHeader_MultipleMemberships_Returns400()
    {
        // Arrange
        var memberships = new List<MembershipClaim>
        {
            new(Guid.NewGuid().ToString(), new[] { "CampaignManager" }),
            new(Guid.NewGuid().ToString(), new[] { "Analyst" })
        };
        var context = CreateContext(
            isAuthenticated: true,
            tenantIdHeader: null,  // No header provided
            memberships: memberships);
        var tenantContext = new CurrentTenantContext();
        var middleware = new TenantMiddleware(_next, _logger);

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        await _next.DidNotReceive().Invoke(Arg.Any<HttpContext>());
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task InvokeAsync_NoMembershipsClaim_Returns403()
    {
        // Arrange
        var context = CreateContext(
            isAuthenticated: true,
            tenantIdHeader: Guid.NewGuid().ToString(),
            memberships: null);  // No memberships claim
        var tenantContext = new CurrentTenantContext();
        var middleware = new TenantMiddleware(_next, _logger);

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        await _next.DidNotReceive().Invoke(Arg.Any<HttpContext>());
        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }

    [Fact]
    public async Task InvokeAsync_AnonymousEndpoint_SkipsValidation()
    {
        // Arrange
        var context = CreateContext(
            isAuthenticated: true,
            tenantIdHeader: null,
            memberships: null,
            isAnonymous: true);
        var tenantContext = new CurrentTenantContext();
        var middleware = new TenantMiddleware(_next, _logger);

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        await _next.Received(1).Invoke(context);
        tenantContext.TenantId.Should().Be(Guid.Empty);  // Not populated
    }

    [Fact]
    public async Task InvokeAsync_UnauthenticatedUser_SkipsValidation()
    {
        // Arrange
        var context = CreateContext(
            isAuthenticated: false,
            tenantIdHeader: null,
            memberships: null);
        var tenantContext = new CurrentTenantContext();
        var middleware = new TenantMiddleware(_next, _logger);

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        await _next.Received(1).Invoke(context);
        tenantContext.TenantId.Should().Be(Guid.Empty);  // Not populated
    }

    [Fact]
    public async Task InvokeAsync_InvalidTenantIdFormat_Returns400()
    {
        // Arrange
        var memberships = new List<MembershipClaim>
        {
            new(Guid.NewGuid().ToString(), new[] { "CampaignManager" })
        };
        var context = CreateContext(
            isAuthenticated: true,
            tenantIdHeader: "not-a-guid",
            memberships: memberships);
        var tenantContext = new CurrentTenantContext();
        var middleware = new TenantMiddleware(_next, _logger);

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        await _next.DidNotReceive().Invoke(Arg.Any<HttpContext>());
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task InvokeAsync_EmptyGuid_Returns400()
    {
        // Arrange
        var memberships = new List<MembershipClaim>
        {
            new(Guid.NewGuid().ToString(), new[] { "CampaignManager" })
        };
        var context = CreateContext(
            isAuthenticated: true,
            tenantIdHeader: Guid.Empty.ToString(),
            memberships: memberships);
        var tenantContext = new CurrentTenantContext();
        var middleware = new TenantMiddleware(_next, _logger);

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        await _next.DidNotReceive().Invoke(Arg.Any<HttpContext>());
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task InvokeAsync_HealthEndpoint_SkipsValidation()
    {
        // Arrange
        var context = CreateContext(
            isAuthenticated: true,
            tenantIdHeader: null,
            memberships: null);
        context.Request.Path = "/health";
        var tenantContext = new CurrentTenantContext();
        var middleware = new TenantMiddleware(_next, _logger);

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        await _next.Received(1).Invoke(context);
        tenantContext.TenantId.Should().Be(Guid.Empty);  // Not populated
    }

    [Fact]
    public async Task InvokeAsync_TrackingEndpoint_SkipsValidation()
    {
        // Arrange
        var context = CreateContext(
            isAuthenticated: true,
            tenantIdHeader: null,
            memberships: null);
        context.Request.Path = "/t/open/some-token";  // Tracking endpoints are at /t/, not /api/t/
        var tenantContext = new CurrentTenantContext();
        var middleware = new TenantMiddleware(_next, _logger);

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        await _next.Received(1).Invoke(context);
        tenantContext.TenantId.Should().Be(Guid.Empty);  // Not populated
    }

    private static DefaultHttpContext CreateContext(
        bool isAuthenticated = true,
        string? tenantIdHeader = null,
        List<MembershipClaim>? memberships = null,
        bool isAnonymous = false)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();  // Enable response writing

        if (tenantIdHeader != null)
            context.Request.Headers["X-Tenant-Id"] = tenantIdHeader;

        if (isAuthenticated)
        {
            var claims = new List<Claim>
            {
                new("sub", Guid.NewGuid().ToString())
            };

            if (memberships != null)
            {
                claims.Add(new Claim("memberships", JsonSerializer.Serialize(memberships)));
            }

            var identity = new ClaimsIdentity(claims, "Test");
            context.User = new ClaimsPrincipal(identity);
        }

        if (isAnonymous)
        {
            var endpoint = new Endpoint(
                null,
                new EndpointMetadataCollection(new AllowAnonymousAttribute()),
                "Anonymous");
            context.SetEndpoint(endpoint);
        }

        return context;
    }
}
