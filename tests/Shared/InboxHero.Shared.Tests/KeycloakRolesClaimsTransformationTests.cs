using System.Security.Claims;
using FluentAssertions;
using InboxHero.Shared.Auth;
using Xunit;

namespace InboxHero.Shared.Tests;

public class KeycloakRolesClaimsTransformationTests
{
    private readonly KeycloakRolesClaimsTransformation _sut = new();

    [Fact]
    public async Task TransformAsync_WithNoRealmAccessClaim_ReturnsOriginalPrincipal()
    {
        // Arrange
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "testuser")], "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        // Act
        var result = await _sut.TransformAsync(principal);

        // Assert
        result.Should().BeSameAs(principal);
        result.FindAll(ClaimTypes.Role).Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task TransformAsync_WithEmptyOrWhitespaceRealmAccessClaim_ReturnsOriginalPrincipal(string realmAccess)
    {
        // Arrange
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "testuser"),
            new Claim("realm_access", realmAccess)
        ], "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        // Act
        var result = await _sut.TransformAsync(principal);

        // Assert
        result.Should().BeSameAs(principal);
    }

    [Fact]
    public async Task TransformAsync_WithMalformedJson_ReturnsOriginalPrincipalWithoutThrowing()
    {
        // Arrange
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "testuser"),
            new Claim("realm_access", "{ not-valid-json }")
        ], "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        // Act
        var result = await _sut.TransformAsync(principal);

        // Assert
        result.Should().BeSameAs(principal);
        result.FindAll(ClaimTypes.Role).Should().BeEmpty();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"roles\": null}")]
    [InlineData("{\"roles\": []}")]
    public async Task TransformAsync_WithEmptyOrNullRolesArray_ReturnsOriginalPrincipal(string realmAccessJson)
    {
        // Arrange
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "testuser"),
            new Claim("realm_access", realmAccessJson)
        ], "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        // Act
        var result = await _sut.TransformAsync(principal);

        // Assert
        result.Should().BeSameAs(principal);
        result.FindAll(ClaimTypes.Role).Should().BeEmpty();
    }

    [Fact]
    public async Task TransformAsync_WithValidRoles_AddsRoleClaimsAndEnablesIsInRole()
    {
        // Arrange
        var json = "{\"roles\": [\"PlatformAdmin\", \"default-roles-inboxhero\"]}";
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "admin@inboxhero.local"),
            new Claim("realm_access", json)
        ], "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        // Act
        var result = await _sut.TransformAsync(principal);

        // Assert
        result.Should().NotBeSameAs(principal);
        result.IsInRole("PlatformAdmin").Should().BeTrue();
        result.IsInRole("default-roles-inboxhero").Should().BeTrue();
        result.FindAll(ClaimTypes.Role).Select(c => c.Value).Should().Contain(["PlatformAdmin", "default-roles-inboxhero"]);
    }

    [Fact]
    public async Task TransformAsync_WithExistingRoles_PreservesExistingAndAppendsNewWithoutDuplicates()
    {
        // Arrange
        var json = "{\"roles\": [\"PlatformAdmin\", \"CustomRole\"]}";
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "admin@inboxhero.local"),
            new Claim(ClaimTypes.Role, "ExistingRole"),
            new Claim(ClaimTypes.Role, "PlatformAdmin"), // Duplicate
            new Claim("realm_access", json)
        ], "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        // Act
        var result = await _sut.TransformAsync(principal);

        // Assert
        result.IsInRole("ExistingRole").Should().BeTrue();
        result.IsInRole("PlatformAdmin").Should().BeTrue();
        result.IsInRole("CustomRole").Should().BeTrue();
        result.FindAll(ClaimTypes.Role).Select(c => c.Value)
            .Should().BeEquivalentTo(["ExistingRole", "PlatformAdmin", "CustomRole"]);
    }

    [Fact]
    public async Task TransformAsync_WhenAllRolesAlreadyExist_ReturnsOriginalPrincipal()
    {
        // Arrange
        var json = "{\"roles\": [\"PlatformAdmin\"]}";
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "admin@inboxhero.local"),
            new Claim(ClaimTypes.Role, "PlatformAdmin"),
            new Claim("realm_access", json)
        ], "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        // Act
        var result = await _sut.TransformAsync(principal);

        // Assert
        result.Should().BeSameAs(principal);
    }
}
