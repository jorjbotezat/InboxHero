using System.Diagnostics;
using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.Shared.TenantContext;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace InboxHero.Shared.Tests;

public class TenantGroupAuthAdversarialTests
{
    private static readonly Guid Tenant1 = Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af");
    private static readonly Guid Tenant2 = Guid.Parse("a0eebc99-9c0b-4ef8-bb6d-6bb9bd380a11");
    private static readonly Guid Tenant3 = Guid.Parse("b1ffcd00-0d1c-5fa9-cc7e-7cc0ce491b22");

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

    #region TenantGroupRoleParser Adversarial & Edge Cases

    [Fact]
    public void ExtractTenantIds_WithFuzzedMalformedStrings_NeverThrowsAndFiltersCorrectly()
    {
        var fuzzedInputs = new[]
        {
            null,
            "",
            " ",
            "\t\r\n",
            "/",
            "//",
            "///",
            "////",
            "/////tenants///",
            "/tenants",
            "/tenants/",
            $"/tenants/{Tenant1}",
            $"/tenants/{Tenant1}/",
            $"/tenants/{Tenant1}/TenantOwner/extra",
            $"/tenants/{Tenant1}/TenantOwner/extra/more",
            $"tenants/{Tenant1}/TenantOwner",
            $"//tenants/{Tenant1}/TenantOwner",
            $"/tenants//{Tenant1}/TenantOwner",
            $"/tenants/{Tenant1}//TenantOwner",
            $"/tenants/{Tenant1}/TenantOwner//",
            $"/TENANTS/{Tenant1}/TENANTOWNER",
            $"/tenants/{Guid.Empty}/TenantOwner",
            "/tenants/not-a-guid/TenantOwner",
            "/tenants/12345/TenantOwner",
            $"/tenants/{{{Tenant1}}}/TenantOwner", // Braces format: Guid.TryParse handles or rejects? Guid.TryParse parses with braces, but split gives {guid}
            $"/tenants/{Tenant1}/InvalidRole",
            $"/tenants/{Tenant1}/PlatformAdmin", // PlatformAdmin is realm role, not assignable tenant role
            $"/tenants/{Tenant1}/SuperAdmin",
            $"/tenants/{Tenant1}/Owner",
            $"/tenants/{Tenant1}/admin",
            "/other/08fa3a83-ceec-411c-90f8-fff7b98f27af/TenantOwner",
            $"/tenants/{Tenant1}/TenantOwner?query=1",
            $"/tenants/{Tenant1}/TenantOwner#fragment",
            $"   /tenants/{Tenant1}/TenantOwner   ",
            $"/tenants/' OR '1'='1/TenantOwner",
            $"/tenants/<script>alert(1)</script>/TenantOwner",
            $"/tenants/../../etc/passwd/TenantOwner"
        };

        var extracted = TenantGroupRoleParser.ExtractTenantIds(fuzzedInputs);

        // Only valid format: /tenants/{guid}/{role} where segments.Length == 4, segments[0] == "", segments[1] == "tenants", segments[2] is valid non-empty GUID, segments[3] in assignable roles
        // Notice /TENANTS/{Tenant1}/TENANTOWNER is valid
        extracted.Should().ContainSingle().Which.Should().Be(Tenant1);
    }

    [Fact]
    public void ExtractRolesForTenant_WithFuzzedMalformedStrings_NeverThrowsAndFiltersCorrectly()
    {
        var fuzzedInputs = new[]
        {
            null,
            "",
            "   ",
            $"/tenants/{Tenant1}/TenantOwner",
            $"/tenants/{Tenant1}/tenantowner",
            $"/tenants/{Tenant1}/CAMPAIGNMANAGER",
            $"/tenants/{Tenant1}/templateDESIGNER",
            $"/tenants/{Tenant1}/ContactManager",
            $"/tenants/{Tenant1}/analyst",
            $"/tenants/{Tenant1}/InvalidRole",
            $"/tenants/{Tenant1}/PlatformAdmin",
            $"/tenants/{Tenant2}/TenantOwner", // Different tenant
            $"/tenants/{Guid.Empty}/TenantOwner",
            $"/tenants/not-a-guid/TenantOwner",
            $"/tenants/{Tenant1}/TenantOwner/extra",
            $"tenants/{Tenant1}/TenantOwner"
        };

        var roles = TenantGroupRoleParser.ExtractRolesForTenant(fuzzedInputs, Tenant1);

        roles.Should().HaveCount(5)
            .And.Contain(InboxHeroRoles.TenantOwner)
            .And.Contain(InboxHeroRoles.CampaignManager)
            .And.Contain(InboxHeroRoles.TemplateDesigner)
            .And.Contain(InboxHeroRoles.ContactManager)
            .And.Contain(InboxHeroRoles.Analyst);
    }

    [Fact]
    public void ExtractRolesForTenant_WhenQueriedForDifferentTenant_ReturnsOnlyThatTenantRoles()
    {
        var groups = new[]
        {
            $"/tenants/{Tenant1}/TenantOwner",
            $"/tenants/{Tenant1}/CampaignManager",
            $"/tenants/{Tenant2}/TemplateDesigner",
            $"/tenants/{Tenant3}/Analyst"
        };

        var roles1 = TenantGroupRoleParser.ExtractRolesForTenant(groups, Tenant1);
        var roles2 = TenantGroupRoleParser.ExtractRolesForTenant(groups, Tenant2);
        var roles3 = TenantGroupRoleParser.ExtractRolesForTenant(groups, Tenant3);
        var rolesUnknown = TenantGroupRoleParser.ExtractRolesForTenant(groups, Guid.NewGuid());

        roles1.Should().BeEquivalentTo([InboxHeroRoles.TenantOwner, InboxHeroRoles.CampaignManager]);
        roles2.Should().BeEquivalentTo([InboxHeroRoles.TemplateDesigner]);
        roles3.Should().BeEquivalentTo([InboxHeroRoles.Analyst]);
        rolesUnknown.Should().BeEmpty();
    }

    [Fact]
    public void TenantGroupRoleParser_StressTest_HighVolumePaths()
    {
        const int count = 50_000;
        var groups = new List<string>(count);

        var tenants = Enumerable.Range(0, 100).Select(_ => Guid.NewGuid()).ToArray();
        var validRoles = new[]
        {
            InboxHeroRoles.TenantOwner,
            InboxHeroRoles.CampaignManager,
            InboxHeroRoles.TemplateDesigner,
            InboxHeroRoles.ContactManager,
            InboxHeroRoles.Analyst
        };

        var rng = new Random(42);
        for (int i = 0; i < count; i++)
        {
            if (i % 5 == 0)
            {
                // Add garbage
                groups.Add($"invalid-group-path-{i}");
            }
            else
            {
                var t = tenants[rng.Next(tenants.Length)];
                var r = validRoles[rng.Next(validRoles.Length)];
                groups.Add($"/tenants/{t}/{r}");
            }
        }

        var sw = Stopwatch.StartNew();
        var extractedTenants = TenantGroupRoleParser.ExtractTenantIds(groups);
        var rolesForTenant0 = TenantGroupRoleParser.ExtractRolesForTenant(groups, tenants[0]);
        sw.Stop();

        extractedTenants.Should().NotBeEmpty();
        extractedTenants.Count.Should().BeLessThanOrEqualTo(100);
        rolesForTenant0.Should().NotBeNull();
        sw.ElapsedMilliseconds.Should().BeLessThan(2000, "Parsing 50,000 paths must execute well under 2 seconds");
    }

    [Fact]
    public void TenantGroupRoleParser_Concurrency_MultiThreadedExecution()
    {
        var groups = new[]
        {
            $"/tenants/{Tenant1}/TenantOwner",
            $"/tenants/{Tenant1}/CampaignManager",
            $"/tenants/{Tenant2}/TemplateDesigner",
            $"/tenants/{Tenant2}/Analyst",
            $"/tenants/{Tenant3}/ContactManager"
        };

        Parallel.For(0, 1000, _ =>
        {
            var tenantIds = TenantGroupRoleParser.ExtractTenantIds(groups);
            tenantIds.Should().HaveCount(3);

            var roles1 = TenantGroupRoleParser.ExtractRolesForTenant(groups, Tenant1);
            roles1.Should().HaveCount(2);

            var roles2 = TenantGroupRoleParser.ExtractRolesForTenant(groups, Tenant2);
            roles2.Should().HaveCount(2);

            var roles3 = TenantGroupRoleParser.ExtractRolesForTenant(groups, Tenant3);
            roles3.Should().HaveCount(1);
        });
    }

    #endregion

    #region TenantMiddleware Adversarial & Edge Cases

    [Fact]
    public async Task TenantMiddleware_WithMultipleTenantIdHeaders_Returns400BadRequest()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "user@inboxhero.local"),
            new Claim("groups", $"/tenants/{Tenant1}/TenantOwner"),
            new Claim("groups", $"/tenants/{Tenant2}/CampaignManager")
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);

        // Multiple X-Tenant-Id headers (StringValues with 2 elements)
        context.Request.Headers["X-Tenant-Id"] = new StringValues([Tenant1.ToString(), Tenant2.ToString()]);

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task TenantMiddleware_PlatformAdminWithMultipleTenantIdHeaders_Returns400BadRequest()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "admin@inboxhero.local"),
            new Claim(ClaimTypes.Role, InboxHeroRoles.PlatformAdmin)
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);

        // Multiple headers
        context.Request.Headers["X-Tenant-Id"] = new StringValues([Tenant1.ToString(), Tenant2.ToString()]);

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Theory]
    [InlineData("/API/T/INVITATIONS")]
    [InlineData("/Api/t/invitations/preview")]
    [InlineData("/ADMIN")]
    [InlineData("/ADMIN/TENANTS")]
    [InlineData("/HEALTH")]
    [InlineData("/ALIVE")]
    [InlineData("/SWAGGER")]
    [InlineData("/OPENAPI")]
    [InlineData("/SCALAR")]
    public async Task TenantMiddleware_PathCasingVariationsOnInfrastructureEndpoints_SkipsMiddleware(string path)
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext(path);

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeTrue();
        _tenantContext.TenantId.Should().Be(Guid.Empty);
    }

    [Theory]
    [InlineData("application/grpc")]
    [InlineData("application/grpc+proto")]
    [InlineData("APPLICATION/GRPC")]
    [InlineData("application/grpc; charset=utf-8")]
    public async Task TenantMiddleware_GrpcContentTypeVariations_SkipsMiddleware(string contentType)
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext("/some/grpc/service");
        context.Request.ContentType = contentType;

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeTrue();
        _tenantContext.TenantId.Should().Be(Guid.Empty);
    }

    [Fact]
    public async Task TenantMiddleware_UserWithValidTenantGroupAndWhitespaceHeader_Returns400BadRequest()
    {
        // Arrange
        var middleware = CreateMiddleware();
        var context = CreateHttpContext();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "user@inboxhero.local"),
            new Claim("groups", $"/tenants/{Tenant1}/TenantOwner")
        ], "TestAuth");
        context.User = new ClaimsPrincipal(identity);
        context.Request.Headers["X-Tenant-Id"] = "   ";

        // Act
        await middleware.InvokeAsync(context, _tenantContext);

        // Assert
        _nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task TenantMiddleware_ConcurrentRequests_MaintainsTenantContextIsolation()
    {
        var middleware = new TenantMiddleware(ctx =>
        {
            // Emulate request processing
            Thread.Sleep(5);
            return Task.CompletedTask;
        }, NullLogger<TenantMiddleware>.Instance);

        var tenants = new[] { Tenant1, Tenant2, Tenant3 };

        var tasks = Enumerable.Range(0, 100).Select(async i =>
        {
            var expectedTenant = tenants[i % tenants.Length];
            var context = CreateHttpContext();
            var identity = new ClaimsIdentity([
                new Claim(ClaimTypes.Name, $"user{i}@inboxhero.local"),
                new Claim("groups", $"/tenants/{expectedTenant}/TenantOwner")
            ], "TestAuth");
            context.User = new ClaimsPrincipal(identity);

            var tenantCtx = new CurrentTenantContext();
            await middleware.InvokeAsync(context, tenantCtx);

            tenantCtx.TenantId.Should().Be(expectedTenant);
            tenantCtx.Roles.Should().ContainSingle().Which.Should().Be(InboxHeroRoles.TenantOwner);
        });

        await Task.WhenAll(tasks);
    }

    #endregion

    #region ClaimsTransformation Adversarial & Edge Cases

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-json")]
    [InlineData("[]")]
    [InlineData("{\"other_key\": 123}")]
    [InlineData("{\"roles\": null}")]
    [InlineData("{\"roles\": []}")]
    [InlineData("{\"roles\": [\"\", \"   \"]}")]
    public async Task ClaimsTransformation_MalformedOrEmptyRealmAccess_DoesNotThrow(string rawRealmAccess)
    {
        var transform = new KeycloakRolesClaimsTransformation();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "testuser"),
            new Claim("realm_access", rawRealmAccess)
        ], "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        var result = await transform.TransformAsync(principal);

        result.Should().NotBeNull();
        result.Identity.Should().NotBeNull();
    }

    [Fact]
    public async Task ClaimsTransformation_IdempotentWhenInvokedMultipleTimes()
    {
        var transform = new KeycloakRolesClaimsTransformation();
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "admin"),
            new Claim("realm_access", "{\"roles\": [\"PlatformAdmin\", \"default-roles-inboxhero\"]}")
        ], "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        var pass1 = await transform.TransformAsync(principal);
        var pass2 = await transform.TransformAsync(pass1);
        var pass3 = await transform.TransformAsync(pass2);

        pass3.FindAll(ClaimTypes.Role).Select(c => c.Value)
            .Should().BeEquivalentTo(["PlatformAdmin", "default-roles-inboxhero"]);
        pass3.IsInRole(InboxHeroRoles.PlatformAdmin).Should().BeTrue();
    }

    #endregion
}
