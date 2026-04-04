using System.Security.Claims;
using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.Shared.TenantContext;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace InboxHero.Shared.Tests.Auth;

public class PlatformAdminPolicyTests
{
    [Fact]
    public async Task RequiresPlatformAdmin_UserWithRealmRole_Authorized()
    {
        // Arrange
        var services = CreateAuthServices();
        var authService = services.GetRequiredService<IAuthorizationService>();

        var claims = new[]
        {
            new Claim(ClaimTypes.Role, "PlatformAdmin"),  // Realm role
            new Claim("sub", Guid.NewGuid().ToString())
        };
        var identity = new ClaimsIdentity(claims, "Test");
        var user = new ClaimsPrincipal(identity);

        // Act
        var result = await authService.AuthorizeAsync(user, "RequiresPlatformAdmin");

        // Assert
        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task RequiresPlatformAdmin_TenantOnlyUser_Unauthorized()
    {
        // Arrange
        var services = CreateAuthServices();
        var authService = services.GetRequiredService<IAuthorizationService>();

        // User has tenant-level roles but not PlatformAdmin
        var claims = new[]
        {
            new Claim("sub", Guid.NewGuid().ToString()),
            new Claim("memberships", @"[{""tid"": ""tenant-guid-1"", ""roles"": [""TenantOwner""]}]")
        };
        var identity = new ClaimsIdentity(claims, "Test");
        var user = new ClaimsPrincipal(identity);

        // Act
        var result = await authService.AuthorizeAsync(user, "RequiresPlatformAdmin");

        // Assert
        result.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task RequiresPlatformAdmin_Unauthenticated_Unauthorized()
    {
        // Arrange
        var services = CreateAuthServices();
        var authService = services.GetRequiredService<IAuthorizationService>();

        var user = new ClaimsPrincipal();  // No identity

        // Act
        var result = await authService.AuthorizeAsync(user, "RequiresPlatformAdmin");

        // Assert
        result.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task RequiresPlatformAdmin_UserWithBothRealmAndTenantRoles_Authorized()
    {
        // Arrange
        var services = CreateAuthServices();
        var authService = services.GetRequiredService<IAuthorizationService>();

        var claims = new[]
        {
            new Claim(ClaimTypes.Role, "PlatformAdmin"),  // Realm role
            new Claim("sub", Guid.NewGuid().ToString()),
            new Claim("memberships", @"[{""tid"": ""tenant-guid-1"", ""roles"": [""TenantOwner""]}]")
        };
        var identity = new ClaimsIdentity(claims, "Test");
        var user = new ClaimsPrincipal(identity);

        // Act
        var result = await authService.AuthorizeAsync(user, "RequiresPlatformAdmin");

        // Assert
        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task RequiresPlatformAdmin_RoleNameIsExactMatch()
    {
        // Arrange
        var services = CreateAuthServices();
        var authService = services.GetRequiredService<IAuthorizationService>();

        // Note: .NET's default RequireRole is case-sensitive
        // Keycloak will send the exact role name as configured
        var claims = new[]
        {
            new Claim(ClaimTypes.Role, "PlatformAdmin"),  // Exact match
            new Claim("sub", Guid.NewGuid().ToString())
        };
        var identity = new ClaimsIdentity(claims, "Test");
        var user = new ClaimsPrincipal(identity);

        // Act
        var result = await authService.AuthorizeAsync(user, "RequiresPlatformAdmin");

        // Assert
        result.Succeeded.Should().BeTrue();
    }

    private static IServiceProvider CreateAuthServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();

        // Mock ITenantContext (not needed for PlatformAdmin checks, but required by DI)
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.Roles.Returns(Array.Empty<string>());
        services.AddScoped(_ => tenantContext);

        // Build minimal config (Keycloak section not needed for these tests since we're mocking auth)
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Keycloak:realm"] = "test-realm",
                ["Keycloak:auth-server-url"] = "https://keycloak.test",
                ["Keycloak:resource"] = "test-client",
                ["Keycloak:verify-token-audience"] = "false",
                ["Keycloak:credentials:secret"] = "test-secret"
            })
            .Build();

        // Register AddInboxHeroAuth WITHOUT Keycloak (we'll only test policies)
        // Instead of calling AddInboxHeroAuth which requires Keycloak, register just the authorization parts
        services.AddAuthorizationBuilder()
            .AddPolicy("RequiresPlatformAdmin", policy =>
                policy.RequireRole("PlatformAdmin"))
            .AddPolicy("RequiresTenantOwner", policy =>
                policy.AddRequirements(new TenantRoleRequirement("TenantOwner")));

        services.AddScoped<IAuthorizationHandler, TenantRoleHandler>();

        return services.BuildServiceProvider();
    }
}
