namespace InboxHero.Shared.Tests;

public sealed class AuthServiceCollectionExtensionsTests
{
    [Theory]
    [InlineData(InboxHeroRoles.ContactManager)]
    [InlineData(InboxHeroRoles.CampaignManager)]
    [InlineData(InboxHeroRoles.Analyst)]
    [InlineData(InboxHeroRoles.TenantOwner)]
    [InlineData(InboxHeroRoles.PlatformAdmin)]
    public async Task RequiresContactSchemaReader_AllowsAuthorizedRoles(string role)
    {
        var result = await AuthorizeWithRoleAsync(InboxHeroPolicies.RequiresContactSchemaReader, role);

        result.Succeeded.Should().BeTrue($"role '{role}' should satisfy {InboxHeroPolicies.RequiresContactSchemaReader}");
    }

    [Theory]
    [InlineData(InboxHeroRoles.TemplateDesigner)]
    [InlineData("")]
    public async Task RequiresContactSchemaReader_RejectsUnauthorizedRoles(string role)
    {
        var result = await AuthorizeWithRoleAsync(InboxHeroPolicies.RequiresContactSchemaReader, role);

        result.Succeeded.Should().BeFalse($"role '{role}' should not satisfy {InboxHeroPolicies.RequiresContactSchemaReader}");
    }

    private static async Task<AuthorizationResult> AuthorizeWithRoleAsync(string policyName, string role)
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Keycloak:realm"] = "inboxhero",
                ["Keycloak:auth-server-url"] = "http://localhost:8080/",
                ["Keycloak:resource"] = "inboxhero-api",
                ["Keycloak:ssl-required"] = "none"
            })
            .Build();

        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(Environments.Development);

        services.AddLogging();
        services.AddInboxHeroAuth(configuration, environment);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var tenantContext = scope.ServiceProvider.GetRequiredService<CurrentTenantContext>();
        IReadOnlyList<string> roles = string.IsNullOrEmpty(role) ? [] : [role];
        tenantContext.SetTenantId(Guid.NewGuid());
        tenantContext.SetRoles(roles);

        var authService = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "test-user")], "TestAuth"));

        return await authService.AuthorizeAsync(user, resource: null, policyName);
    }
}
