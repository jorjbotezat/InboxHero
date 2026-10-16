using System.Diagnostics;
using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.Shared.Exceptions;
using InboxHero.Shared.TenantContext;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using NSubstitute;
using Xunit;

namespace InboxHero.Shared.Tests;

/// <summary>
/// Empirical Challenger 2 Adversarial Stress Test Suite for Milestone M1.
/// Tests multi-tenant isolation, PlatformAdmin bypass semantics, RFC 7807 compliance,
/// and edge-case resiliency under hostile/adversarial inputs.
/// </summary>
public class Challenger2AdversarialSecurityTests
{
    private static readonly Guid TenantA = Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af");
    private static readonly Guid TenantB = Guid.Parse("22222222-3333-4444-5555-666666666666");
    private static readonly Guid TenantC = Guid.Parse("33333333-4444-5555-6666-777777777777");
    private static readonly Guid AdversaryTenant = Guid.Parse("deadbeef-dead-beef-dead-beefdeadbeef");

    private readonly CurrentTenantContext _tenantContext = new();
    private bool _pipelineNextInvoked;

    private TenantMiddleware CreateMiddleware() =>
        new(_ =>
        {
            _pipelineNextInvoked = true;
            return Task.CompletedTask;
        }, NullLogger<TenantMiddleware>.Instance);

    private static DefaultHttpContext CreateHttpContext(string path = "/api/campaigns")
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        return context;
    }

    #region 1. Multi-Tenant Isolation & Boundary Security

    [Fact]
    public async Task Adversarial_TenantMemberCannotCrossTenantBoundaries_Returns403WithRfc7807()
    {
        // Arrange: User has TenantOwner and CampaignManager permissions ONLY on TenantA
        var middleware = CreateMiddleware();
        var context = CreateHttpContext("/api/campaigns/delete");
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "victim_member@tenant-a.com"),
            new Claim("groups", $"/tenants/{TenantA}/TenantOwner"),
            new Claim("groups", $"/tenants/{TenantA}/CampaignManager")
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);

        // Attacker attempts to target TenantB or AdversaryTenant by setting X-Tenant-Id header
        context.Request.Headers["X-Tenant-Id"] = TenantB.ToString();

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _pipelineNextInvoked.Should().BeFalse("Pipeline execution MUST be blocked when crossing tenant boundaries");
        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        var problem = await ParseProblemDetailsAsync(context);
        problem.Status.Should().Be(StatusCodes.Status403Forbidden);
        problem.Type.Should().Be("https://httpstatuses.com/403");
        problem.Title.Should().Be("Forbidden");
        problem.Detail.Should().Contain(TenantB.ToString());
        problem.Instance.Should().Be("/api/campaigns/delete");
    }

    [Theory]
    [InlineData("08fa3a83-ceec-411c-90f8-fff7b98f27af")] // Lowercase
    [InlineData("08FA3A83-CEEC-411C-90F8-FFF7B98F27AF")] // Uppercase
    [InlineData("08Fa3A83-cEeC-411C-90F8-Fff7B98F27aF")] // Mixed case
    public async Task Adversarial_GuidCasingVariations_CorrectlyResolvesTenant(string headerGuid)
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "user@test.local"),
            new Claim("groups", $"/tenants/{TenantA}/TenantOwner")
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);
        context.Request.Headers["X-Tenant-Id"] = headerGuid;

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _pipelineNextInvoked.Should().BeTrue();
        _tenantContext.TenantId.Should().Be(TenantA);
        _tenantContext.Roles.Should().Contain(InboxHeroRoles.TenantOwner);
    }

    [Fact]
    public async Task Adversarial_MultiTenantUser_AmbiguousHeaderResolution_RejectsWith400()
    {
        // Arrange: User has memberships in TenantA and TenantB
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "multi_tenant_user@example.com"),
            new Claim("groups", $"/tenants/{TenantA}/Analyst"),
            new Claim("groups", $"/tenants/{TenantB}/TemplateDesigner")
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);

        // Missing X-Tenant-Id header
        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _pipelineNextInvoked.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);

        var problem = await ParseProblemDetailsAsync(context);
        problem.Status.Should().Be(StatusCodes.Status400BadRequest);
        problem.Title.Should().Be("Bad Request");
        problem.Detail.Should().Contain("Missing required header: X-Tenant-Id");
    }

    [Fact]
    public void Adversarial_FakeOrPrivilegedRolesInGroupPaths_AreIgnoredByParser()
    {
        // Attacker attempts to forge paths with unauthorized / elevated roles
        var forgedPaths = new[]
        {
            $"/tenants/{TenantA}/PlatformAdmin",     // PlatformAdmin is a realm role, not a tenant role
            $"/tenants/{TenantA}/SuperAdmin",
            $"/tenants/{TenantA}/Root",
            $"/tenants/{TenantA}/Administrator",
            $"/tenants/{TenantA}/SystemAdmin",
            $"/tenants/{TenantA}/Owner",              // Only canonical 'TenantOwner' is valid
            $"/tenants/{TenantA}/Designer",           // Only 'TemplateDesigner' is valid
            $"/tenants/{TenantA}/Manager",
            $"/tenants/{TenantA}/TenantOwner\0evil",   // Null byte injection
            $"/tenants/{TenantA}/TenantOwner ",       // Trailing space
            $" /tenants/{TenantA}/TenantOwner",       // Leading space
            $"/tenants/{TenantA}/tenantowner"         // Valid (canonical case-insensitive)
        };

        var extractedRoles = TenantGroupRoleParser.ExtractRolesForTenant(forgedPaths, TenantA);

        // Only canonical 'TenantOwner' should be accepted
        extractedRoles.Should().ContainSingle().Which.Should().Be(InboxHeroRoles.TenantOwner);
    }

    [Fact]
    public void Adversarial_PathTraversalInGroupPaths_RejectedSafely()
    {
        var traversalPaths = new[]
        {
            $"/tenants/../{TenantA}/TenantOwner",
            $"/tenants/{TenantA}/../TenantOwner",
            $"/tenants/{TenantA}/TenantOwner/..",
            $"/tenants/{TenantA}/TenantOwner/extra/path",
            $"tenants/{TenantA}/TenantOwner",
            $"/{TenantA}/TenantOwner",
            $"/tenants/{TenantA}",
            $"//tenants//{TenantA}//TenantOwner//"
        };

        var tenantIds = TenantGroupRoleParser.ExtractTenantIds(traversalPaths);
        var roles = TenantGroupRoleParser.ExtractRolesForTenant(traversalPaths, TenantA);

        tenantIds.Should().BeEmpty();
        roles.Should().BeEmpty();
    }

    #endregion

    #region 2. PlatformAdmin Bypass & Policy Enforcement

    [Fact]
    public async Task Adversarial_PlatformAdmin_RequiresExplicitTenantHeader()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "admin@inboxhero.local"),
            new Claim(ClaimTypes.Role, InboxHeroRoles.PlatformAdmin)
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);

        // Omit X-Tenant-Id header
        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _pipelineNextInvoked.Should().BeFalse("PlatformAdmin without target tenant ID must be rejected");
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);

        var problem = await ParseProblemDetailsAsync(context);
        problem.Status.Should().Be(400);
        problem.Title.Should().Be("Bad Request");
        problem.Detail.Should().Be("Missing or invalid X-Tenant-Id header");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Adversarial_PlatformAdmin_WithInvalidTenantHeader_RejectsWith400(string invalidHeader)
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "admin@inboxhero.local"),
            new Claim(ClaimTypes.Role, InboxHeroRoles.PlatformAdmin)
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);
        context.Request.Headers["X-Tenant-Id"] = invalidHeader;

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _pipelineNextInvoked.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task Adversarial_PlatformAdmin_BypassesAllTenantPoliciesIndependently()
    {
        // Arrange: TenantContext populated by middleware for PlatformAdmin
        var mockContext = Substitute.For<ITenantContext>();
        mockContext.TenantId.Returns(TenantA);
        mockContext.Roles.Returns([InboxHeroRoles.PlatformAdmin]);

        var user = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "platform_admin"),
            new Claim(ClaimTypes.Role, InboxHeroRoles.PlatformAdmin)
        ], "TestAuth"));

        var handler = new TenantRoleHandler(mockContext);

        var allPolicies = new[]
        {
            new TenantRoleRequirement(InboxHeroRoles.TenantOwner),
            new TenantRoleRequirement(InboxHeroRoles.CampaignManager),
            new TenantRoleRequirement(InboxHeroRoles.TemplateDesigner),
            new TenantRoleRequirement(InboxHeroRoles.ContactManager),
            new TenantRoleRequirement(InboxHeroRoles.Analyst),
            new TenantRoleRequirement(InboxHeroRoles.CampaignManager, InboxHeroRoles.TenantOwner),
            new TenantRoleRequirement(InboxHeroRoles.Analyst, InboxHeroRoles.TenantOwner)
        };

        foreach (var req in allPolicies)
        {
            var authContext = new AuthorizationHandlerContext([req], user, null);
            await handler.HandleAsync(authContext);
            authContext.HasSucceeded.Should().BeTrue($"PlatformAdmin must bypass requirement {string.Join(',', req.Roles)}");
        }
    }

    [Fact]
    public async Task Adversarial_StandardUserWithoutPlatformAdmin_CannotBypassTenantPolicies()
    {
        // Arrange: User with only Analyst role
        var mockContext = Substitute.For<ITenantContext>();
        mockContext.TenantId.Returns(TenantA);
        mockContext.Roles.Returns([InboxHeroRoles.Analyst]);

        var user = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "analyst_user")
        ], "TestAuth"));

        var handler = new TenantRoleHandler(mockContext);

        // TenantOwner policy
        var ownerReq = new TenantRoleRequirement(InboxHeroRoles.TenantOwner);
        var authOwner = new AuthorizationHandlerContext([ownerReq], user, null);
        await handler.HandleAsync(authOwner);
        authOwner.HasSucceeded.Should().BeFalse("Analyst should NOT satisfy TenantOwner policy");

        // TemplateDesigner policy
        var designerReq = new TenantRoleRequirement(InboxHeroRoles.TemplateDesigner);
        var authDesigner = new AuthorizationHandlerContext([designerReq], user, null);
        await handler.HandleAsync(authDesigner);
        authDesigner.HasSucceeded.Should().BeFalse("Analyst should NOT satisfy TemplateDesigner policy");

        // AnalystOrTenantOwner policy
        var analystReq = new TenantRoleRequirement(InboxHeroRoles.Analyst, InboxHeroRoles.TenantOwner);
        var authAnalyst = new AuthorizationHandlerContext([analystReq], user, null);
        await handler.HandleAsync(authAnalyst);
        authAnalyst.HasSucceeded.Should().BeTrue("Analyst MUST satisfy AnalystOrTenantOwner policy");

        // TemplateReader policy (TemplateDesigner, CampaignManager, TenantOwner)
        var templateReaderReq = new TenantRoleRequirement(
            InboxHeroRoles.TemplateDesigner,
            InboxHeroRoles.CampaignManager,
            InboxHeroRoles.TenantOwner);
        var authReaderAnalyst = new AuthorizationHandlerContext([templateReaderReq], user, null);
        await handler.HandleAsync(authReaderAnalyst);
        authReaderAnalyst.HasSucceeded.Should().BeFalse("Analyst should NOT satisfy TemplateReader policy");

        // CampaignManager user satisfies TemplateReader policy
        var cmContext = Substitute.For<ITenantContext>();
        cmContext.TenantId.Returns(TenantA);
        cmContext.Roles.Returns([InboxHeroRoles.CampaignManager]);
        var cmHandler = new TenantRoleHandler(cmContext);
        var authReaderCm = new AuthorizationHandlerContext([templateReaderReq], user, null);
        await cmHandler.HandleAsync(authReaderCm);
        authReaderCm.HasSucceeded.Should().BeTrue("CampaignManager MUST satisfy TemplateReader policy");

        // ContactManager policy (ContactManager, TenantOwner)
        var contactManagerReq = new TenantRoleRequirement(
            InboxHeroRoles.ContactManager,
            InboxHeroRoles.TenantOwner);

        var ownerContext = Substitute.For<ITenantContext>();
        ownerContext.TenantId.Returns(TenantA);
        ownerContext.Roles.Returns([InboxHeroRoles.TenantOwner]);
        var ownerHandler = new TenantRoleHandler(ownerContext);
        var authContactOwner = new AuthorizationHandlerContext([contactManagerReq], user, null);
        await ownerHandler.HandleAsync(authContactOwner);
        authContactOwner.HasSucceeded.Should().BeTrue("TenantOwner MUST satisfy ContactManager policy");
    }

    #endregion

    #region 3. RFC 7807 Problem Detail Conformance

    [Fact]
    public async Task Adversarial_UnauthenticatedRequest_ReturnsCompliantRfc7807()
    {
        var middleware = CreateMiddleware();
        var context = CreateHttpContext("/api/v1/contacts");
        context.User = new ClaimsPrincipal(new ClaimsIdentity()); // Unauthenticated

        await middleware.InvokeAsync(context, _tenantContext);

        _pipelineNextInvoked.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);

        var problem = await ParseProblemDetailsAsync(context);
        problem.Type.Should().Be("https://httpstatuses.com/401");
        problem.Title.Should().Be("Unauthorized");
        problem.Status.Should().Be(401);
        problem.Detail.Should().Be("Authentication required");
        problem.Instance.Should().Be("/api/v1/contacts");
    }

    [Fact]
    public async Task Adversarial_GlobalExceptionHandler_FormatsRfc7807InDevAndProd()
    {
        var logger = NullLogger<GlobalExceptionHandler>.Instance;

        // Test Development Environment
        var devEnv = Substitute.For<IHostEnvironment>();
        devEnv.EnvironmentName.Returns(Environments.Development);

        var devHandler = new GlobalExceptionHandler(logger, devEnv);
        var devContext = CreateHttpContext("/api/error-test");
        var ex = new InvalidOperationException("Sensitive DB error message");

        var handled = await devHandler.TryHandleAsync(devContext, ex, CancellationToken.None);
        handled.Should().BeTrue();
        devContext.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);

        var devProblem = await ParseProblemDetailsAsync(devContext);
        devProblem.Type.Should().Be("https://httpstatuses.com/500");
        devProblem.Title.Should().Be("Internal Server Error");
        devProblem.Status.Should().Be(500);
        devProblem.Detail.Should().Be("Sensitive DB error message");

        // Test Production Environment
        var prodEnv = Substitute.For<IHostEnvironment>();
        prodEnv.EnvironmentName.Returns(Environments.Production);

        var prodHandler = new GlobalExceptionHandler(logger, prodEnv);
        var prodContext = CreateHttpContext("/api/error-test");

        var prodHandled = await prodHandler.TryHandleAsync(prodContext, ex, CancellationToken.None);
        prodHandled.Should().BeTrue();
        prodContext.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);

        var prodProblem = await ParseProblemDetailsAsync(prodContext);
        prodProblem.Detail.Should().Be("An unexpected error occurred. Please try again later.",
            "Production problem details must not leak sensitive exception messages");
    }

    #endregion

    #region 4. High-Concurrency Stress & Non-Interference

    [Fact]
    public async Task Adversarial_ConcurrentMultiTenantLoad_NoRaceConditionsOrContextLeak()
    {
        var middleware = new TenantMiddleware(ctx =>
        {
            // Simulate async I/O work
            return Task.Delay(1);
        }, NullLogger<TenantMiddleware>.Instance);

        var tenants = new[] { TenantA, TenantB, TenantC };
        var roles = new[] { InboxHeroRoles.TenantOwner, InboxHeroRoles.CampaignManager, InboxHeroRoles.Analyst };

        var tasks = Enumerable.Range(0, 500).Select(async i =>
        {
            var targetTenant = tenants[i % tenants.Length];
            var targetRole = roles[i % roles.Length];

            var context = CreateHttpContext();
            var identity = new ClaimsIdentity([
                new Claim(ClaimTypes.Name, $"load_user_{i}@domain.com"),
                new Claim("groups", $"/tenants/{targetTenant}/{targetRole}")
            ], "TestAuth");
            context.User = new ClaimsPrincipal(identity);

            var scopedContext = new CurrentTenantContext();
            await middleware.InvokeAsync(context, scopedContext);

            scopedContext.TenantId.Should().Be(targetTenant);
            scopedContext.Roles.Should().ContainSingle().Which.Should().Be(targetRole);
        });

        var sw = Stopwatch.StartNew();
        await Task.WhenAll(tasks);
        sw.Stop();

        sw.ElapsedMilliseconds.Should().BeLessThan(5000, "500 concurrent requests should process within 5 seconds");
    }

    #endregion

    #region Helper Methods

    private static async Task<ProblemDetailsDto> ParseProblemDetailsAsync(HttpContext context)
    {
        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(context.Response.Body);
        var json = await reader.ReadToEndAsync();
        return JsonSerializer.Deserialize<ProblemDetailsDto>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        })!;
    }

    private sealed record ProblemDetailsDto(
        string Type,
        string Title,
        int Status,
        string Detail,
        string Instance);

    #endregion
}
