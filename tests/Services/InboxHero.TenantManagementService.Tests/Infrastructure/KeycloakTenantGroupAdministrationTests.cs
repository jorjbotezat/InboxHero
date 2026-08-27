using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using InboxHero.Shared.Auth;
using InboxHero.TenantManagementService.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Infrastructure;

public sealed class KeycloakTenantGroupAdministrationTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public void RolePath_builds_the_canonical_leaf_group_path()
    {
        KeycloakTenantGroupPaths.RolePath(TenantA, "tenantowner")
            .Should().Be($"/tenants/{TenantA:D}/TenantOwner");
    }

    [Fact]
    public async Task ReplaceUserTenantRoleGroups_replaces_only_the_requested_tenant_role_groups()
    {
        var handler = new RecordingKeycloakHandler(TenantA, TenantB);
        var groups = new KeycloakTenantGroupAdministration(
            new SingleClientFactory(new HttpClient(handler) { BaseAddress = new Uri("https://keycloak.test") }),
            Options.Create(new KeycloakAdminOptions { Realm = "inboxhero" }),
            NullLogger<KeycloakTenantGroupAdministration>.Instance);

        var change = await groups.ReplaceUserTenantRoleGroupsAsync(
            "user-1", TenantA, [InboxHeroRoles.CampaignManager], CancellationToken.None);

        change.PreviousRoles.Should().BeEquivalentTo([InboxHeroRoles.TenantOwner]);
        handler.Requests.Should().Contain("PUT /admin/realms/inboxhero/users/user-1/groups/a-campaign");
        handler.Requests.Should().Contain("DELETE /admin/realms/inboxhero/users/user-1/groups/a-owner");
        handler.Requests.Should().NotContain(request => request.Contains("b-analyst", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EnsureRoleGroups_refetches_the_exact_path_after_a_concurrent_create_conflict()
    {
        var handler = new ConcurrentCreateHandler(TenantA);
        var groups = new KeycloakTenantGroupAdministration(
            new SingleClientFactory(new HttpClient(handler) { BaseAddress = new Uri("https://keycloak.test") }),
            Options.Create(new KeycloakAdminOptions { Realm = "inboxhero" }),
            NullLogger<KeycloakTenantGroupAdministration>.Instance);

        await groups.EnsureRoleGroupsAsync(TenantA, [InboxHeroRoles.Analyst], CancellationToken.None);

        handler.RoleCreateAttempts.Should().Be(1);
        handler.RoleLookups.Should().BeGreaterThanOrEqualTo(2);
    }

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class RecordingKeycloakHandler(Guid tenantA, Guid tenantB) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.PathAndQuery;
            Requests.Add($"{request.Method} {path}");

            object payload = path switch
            {
                var value when value.StartsWith("/admin/realms/inboxhero/users/user-1/groups", StringComparison.Ordinal)
                    => new[]
                    {
                        Group("a-owner", "TenantOwner", $"/tenants/{tenantA:D}/TenantOwner"),
                        Group("b-analyst", "Analyst", $"/tenants/{tenantB:D}/Analyst")
                    },
                var value when value.StartsWith("/admin/realms/inboxhero/groups?search=tenants", StringComparison.Ordinal)
                    => new[] { Group("tenants", "tenants", "/tenants") },
                var value when value.StartsWith("/admin/realms/inboxhero/groups/tenants/children?search=", StringComparison.Ordinal)
                    => new[] { Group("tenant-a", tenantA.ToString("D"), $"/tenants/{tenantA:D}") },
                var value when value.StartsWith("/admin/realms/inboxhero/groups/tenant-a/children?search=CampaignManager", StringComparison.Ordinal)
                    => new[] { Group("a-campaign", "CampaignManager", $"/tenants/{tenantA:D}/CampaignManager") },
                _ => Array.Empty<object>()
            };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            });
        }

        private static object Group(string id, string name, string path) => new { id, name, path };
    }

    private sealed class ConcurrentCreateHandler(Guid tenantId) : HttpMessageHandler
    {
        public int RoleCreateAttempts { get; private set; }
        public int RoleLookups { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.PathAndQuery;
            if (path.StartsWith("/admin/realms/inboxhero/groups?search=tenants", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(new[] { Group("tenants", "tenants", "/tenants") }));
            }

            if (path.StartsWith("/admin/realms/inboxhero/groups/tenants/children?search=", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(new[] { Group("tenant-a", tenantId.ToString("D"), $"/tenants/{tenantId:D}") }));
            }

            if (path.StartsWith("/admin/realms/inboxhero/groups/tenant-a/children?search=Analyst", StringComparison.Ordinal))
            {
                RoleLookups++;
                return Task.FromResult(Json(RoleLookups == 1
                    ? Array.Empty<object>()
                    : new[] { Group("analyst", "Analyst", $"/tenants/{tenantId:D}/Analyst") }));
            }

            if (request.Method == HttpMethod.Post &&
                request.RequestUri!.AbsolutePath.EndsWith("/groups/tenant-a/children", StringComparison.Ordinal))
            {
                RoleCreateAttempts++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Conflict));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json")
        };

        private static object Group(string id, string name, string path) => new { id, name, path };
    }
}
