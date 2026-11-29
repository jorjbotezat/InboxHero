using System.Net;
using System.Text.Json;
using FluentAssertions;
using InboxHero.TenantManagementService.Infrastructure;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Infrastructure;

public sealed class KeycloakServiceTests
{
    private readonly KeycloakAdminOptions _options = new()
    {
        AuthServerUrl = "https://keycloak.local",
        Realm = "inboxhero",
        Resource = "inboxhero-api"
    };

    private sealed class MockHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(handler(request));
        }
    }

    private KeycloakService CreateService(Func<HttpRequestMessage, HttpResponseMessage> handler)
    {
        var mockHandler = new MockHttpMessageHandler(handler);
        var httpClient = new HttpClient(mockHandler)
        {
            BaseAddress = new Uri(_options.AuthServerUrl)
        };

        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("keycloak-admin").Returns(httpClient);

        var options = Options.Create(_options);
        var logger = Substitute.For<ILogger<KeycloakService>>();

        return new KeycloakService(factory, options, logger);
    }

    [Fact]
    public async Task GetUserByEmailAsync_WhenUserExists_ParsesAndReturnsKeycloakUser()
    {
        var service = CreateService(req =>
        {
            if (req.RequestUri!.PathAndQuery.Contains("/users?email=test%40example.com"))
            {
                var json = """
                [
                    {
                        "id": "kc-user-123",
                        "email": "test@example.com",
                        "username": "test@example.com",
                        "enabled": true,
                        "emailVerified": true,
                        "requiredActions": ["UPDATE_PASSWORD"]
                    }
                ]
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var user = await service.GetUserByEmailAsync("test@example.com", TestContext.Current.CancellationToken);

        user.Should().NotBeNull();
        user.Id.Should().Be("kc-user-123");
        user.Email.Should().Be("test@example.com");
        user.Enabled.Should().BeTrue();
        user.EmailVerified.Should().BeTrue();
        user.RequiredActions.Should().ContainSingle(a => a == "UPDATE_PASSWORD");
    }

    [Fact]
    public async Task GetUserByEmailAsync_WhenUserNotFound_ReturnsNull()
    {
        var service = CreateService(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[]", System.Text.Encoding.UTF8, "application/json")
        });

        var user = await service.GetUserByEmailAsync("notfound@example.com", TestContext.Current.CancellationToken);

        user.Should().BeNull();
    }

    [Fact]
    public async Task EnsureUserExistsByEmailAsync_WhenUserDoesNotExist_CreatesAndReturnsUser()
    {
        var created = false;
        var service = CreateService(req =>
        {
            if (req.Method == HttpMethod.Get && req.RequestUri!.PathAndQuery.Contains("/users?email=new%40example.com"))
            {
                if (!created)
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("[]", System.Text.Encoding.UTF8, "application/json")
                    };
                }
                var json = """
                [
                    {
                        "id": "new-user-id",
                        "email": "new@example.com",
                        "username": "new@example.com",
                        "enabled": true,
                        "emailVerified": true,
                        "requiredActions": []
                    }
                ]
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Post && req.RequestUri!.PathAndQuery.Contains("/users"))
            {
                created = true;
                return new HttpResponseMessage(HttpStatusCode.Created);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var user = await service.EnsureUserExistsByEmailAsync("new@example.com", TestContext.Current.CancellationToken);

        user.Should().NotBeNull();
        user.Id.Should().Be("new-user-id");
        user.Email.Should().Be("new@example.com");
        user.Enabled.Should().BeTrue();
        user.EmailVerified.Should().BeTrue();
    }

    [Fact]
    public async Task RequiresPasswordSetupAsync_WithUpdatePasswordAction_ReturnsTrue()
    {
        var service = CreateService(req =>
        {
            if (req.RequestUri!.PathAndQuery.Contains("/users/user-1"))
            {
                var json = """
                {
                    "id": "user-1",
                    "email": "u1@example.com",
                    "username": "u1",
                    "enabled": true,
                    "emailVerified": true,
                    "requiredActions": ["UPDATE_PASSWORD"]
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var result = await service.RequiresPasswordSetupAsync("user-1", TestContext.Current.CancellationToken);

        result.Should().BeTrue();
    }

    [Fact]
    public async Task RequiresPasswordSetupAsync_WithoutPasswordCredential_ReturnsTrue()
    {
        var service = CreateService(req =>
        {
            if (req.RequestUri!.PathAndQuery.Contains("/users/user-2/credentials"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("[]", System.Text.Encoding.UTF8, "application/json")
                };
            }
            if (req.RequestUri.PathAndQuery.Contains("/users/user-2"))
            {
                var json = """
                {
                    "id": "user-2",
                    "email": "u2@example.com",
                    "username": "u2",
                    "enabled": true,
                    "emailVerified": true,
                    "requiredActions": []
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var result = await service.RequiresPasswordSetupAsync("user-2", TestContext.Current.CancellationToken);

        result.Should().BeTrue();
    }

    [Fact]
    public async Task RequiresPasswordSetupAsync_WithConfiguredPassword_ReturnsFalse()
    {
        var service = CreateService(req =>
        {
            if (req.RequestUri!.PathAndQuery.Contains("/users/user-3/credentials"))
            {
                var json = """
                [
                    {
                        "id": "cred-1",
                        "type": "password",
                        "userLabel": "My Password"
                    }
                ]
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }
            if (req.RequestUri.PathAndQuery.Contains("/users/user-3"))
            {
                var json = """
                {
                    "id": "user-3",
                    "email": "u3@example.com",
                    "username": "u3",
                    "enabled": true,
                    "emailVerified": true,
                    "requiredActions": []
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var result = await service.RequiresPasswordSetupAsync("user-3", TestContext.Current.CancellationToken);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task SendExecuteActionsEmailAsync_SendsPutRequest()
    {
        HttpRequestMessage? capturedRequest = null;
        var service = CreateService(req =>
        {
            if (req.RequestUri!.PathAndQuery.Contains("/execute-actions-email"))
            {
                capturedRequest = req;
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        await service.SendExecuteActionsEmailAsync("user-1", "inboxhero-api", "https://app.local/callback", ["UPDATE_PASSWORD"], TestContext.Current.CancellationToken);

        capturedRequest.Should().NotBeNull();
        capturedRequest.Method.Should().Be(HttpMethod.Put);
        capturedRequest.RequestUri!.PathAndQuery.Should().Contain("client_id=inboxhero-api");
        capturedRequest.RequestUri.PathAndQuery.Should().Contain("redirect_uri=https%3A%2F%2Fapp.local%2Fcallback");
    }

    [Fact]
    public async Task EnsureTenantRoleGroupsAsync_CreatesHierarchyAndHandles409Conflict()
    {
        var tenantId = Guid.NewGuid();
        var service = CreateService(req =>
        {
            var path = req.RequestUri!.PathAndQuery;

            if (req.Method == HttpMethod.Get && path.Contains("/groups?search=tenants&exact=true"))
            {
                var json = """[ { "id": "g-tenants", "name": "tenants", "path": "/tenants" } ]""";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Get && path.Contains("/groups/g-tenants/children"))
            {
                var json = $$"""[ { "id": "g-t1", "name": "{{tenantId}}", "path": "/tenants/{{tenantId}}" } ]""";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Get && path.Contains("/groups/g-t1/children"))
            {
                var json = $$"""[ { "id": "g-owner", "name": "TenantOwner", "path": "/tenants/{{tenantId}}/TenantOwner" } ]""";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Post)
            {
                // Test 409 conflict handling
                return new HttpResponseMessage(HttpStatusCode.Conflict);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var act = async () => await service.EnsureTenantRoleGroupsAsync(tenantId, ["TenantOwner"]);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task SetUserTenantRolesAsync_SynchronizesGroups()
    {
        var tenantId = Guid.NewGuid();
        var deletedGroups = new List<string>();
        var addedGroups = new List<string>();

        var service = CreateService(req =>
        {
            var path = req.RequestUri!.PathAndQuery;

            if (req.Method == HttpMethod.Get && path.Contains("/groups?search=tenants&exact=true"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""[ { "id": "g-tenants", "name": "tenants", "path": "/tenants" } ]""", System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Get && path.Contains("/groups/g-tenants/children"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""[ { "id": "g-t1", "name": "{{tenantId}}", "path": "/tenants/{{tenantId}}" } ]""", System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Get && path.Contains("/groups/g-t1/children"))
            {
                var json = $$"""
                [
                    { "id": "g-owner", "name": "TenantOwner", "path": "/tenants/{{tenantId}}/TenantOwner" },
                    { "id": "g-analyst", "name": "Analyst", "path": "/tenants/{{tenantId}}/Analyst" }
                ]
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Get && path.Contains("/users/u1/groups"))
            {
                var json = $$"""
                [
                    { "id": "g-analyst", "name": "Analyst", "path": "/tenants/{{tenantId}}/Analyst" }
                ]
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Delete && path.Contains("/users/u1/groups/"))
            {
                deletedGroups.Add(path.Split('/')[^1]);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (req.Method == HttpMethod.Put && path.Contains("/users/u1/groups/"))
            {
                addedGroups.Add(path.Split('/')[^1]);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        await service.SetUserTenantRolesAsync("u1", tenantId, ["TenantOwner"], TestContext.Current.CancellationToken);

        deletedGroups.Should().Contain("g-analyst");
        addedGroups.Should().Contain("g-owner");
    }

    [Fact]
    public async Task RemoveUserFromTenantAsync_RemovesUserFromTenantGroups()
    {
        var tenantId = Guid.NewGuid();
        var deletedGroups = new List<string>();

        var service = CreateService(req =>
        {
            var path = req.RequestUri!.PathAndQuery;

            if (req.Method == HttpMethod.Get && path.Contains("/users/u1/groups"))
            {
                var json = $$"""
                [
                    { "id": "g-owner", "name": "TenantOwner", "path": "/tenants/{{tenantId}}/TenantOwner" },
                    { "id": "g-other", "name": "Other", "path": "/other-group" }
                ]
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Delete && path.Contains("/users/u1/groups/"))
            {
                deletedGroups.Add(path.Split('/')[^1]);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        await service.RemoveUserFromTenantAsync("u1", tenantId, TestContext.Current.CancellationToken);

        deletedGroups.Should().ContainSingle(g => g == "g-owner");
        deletedGroups.Should().NotContain("g-other");
    }

    [Fact]
    public async Task EnsureTenantRoleGroupsAsync_WhenRootAndChildAndRolesAllConflict409_SuccessfullyHandlesAllConflicts()
    {
        var tenantId = Guid.NewGuid();
        var postCount = 0;

        var service = CreateService(req =>
        {
            var path = req.RequestUri!.PathAndQuery;

            if (req.Method == HttpMethod.Get && path.Contains("/groups?search=tenants&exact=true"))
            {
                if (postCount == 0)
                {
                    // Not found initially
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("[]", System.Text.Encoding.UTF8, "application/json")
                    };
                }
                var json = """[ { "id": "g-tenants-root", "name": "tenants", "path": "/tenants" } ]""";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Get && path.Contains("/groups/g-tenants-root/children"))
            {
                if (postCount <= 1)
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("[]", System.Text.Encoding.UTF8, "application/json")
                    };
                }
                var json = $$"""[ { "id": "g-t1", "name": "{{tenantId}}", "path": "/tenants/{{tenantId}}" } ]""";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Get && path.Contains("/groups/g-t1/children"))
            {
                if (postCount <= 2)
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("[]", System.Text.Encoding.UTF8, "application/json")
                    };
                }
                var json = $$"""[ { "id": "g-owner", "name": "TenantOwner", "path": "/tenants/{{tenantId}}/TenantOwner" } ]""";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Post)
            {
                postCount++;
                // Simulate 409 Conflict returned by Keycloak when created concurrently
                return new HttpResponseMessage(HttpStatusCode.Conflict);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var act = async () => await service.EnsureTenantRoleGroupsAsync(tenantId, ["TenantOwner"]);

        await act.Should().NotThrowAsync();
        postCount.Should().Be(3); // 1 for root, 1 for tenantId, 1 for TenantOwner
    }

    [Fact]
    public async Task EnsureTenantRoleGroupsAsync_WithEmptyGuid_ThrowsArgumentException()
    {
        var service = CreateService(_ => new HttpResponseMessage(HttpStatusCode.OK));

        var act = async () => await service.EnsureTenantRoleGroupsAsync(Guid.Empty, ["TenantOwner"]);

        await act.Should().ThrowAsync<ArgumentException>().WithMessage("*TenantId cannot be empty*");
    }

    [Fact]
    public async Task SetUserTenantRolesAsync_WhenUserInMultipleTenants_OnlyModifiesTargetTenant()
    {
        var tenantId1 = Guid.NewGuid();
        var tenantId2 = Guid.NewGuid();
        var deletedGroups = new List<string>();
        var addedGroups = new List<string>();

        var service = CreateService(req =>
        {
            var path = req.RequestUri!.PathAndQuery;

            if (req.Method == HttpMethod.Get && path.Contains("/groups?search=tenants&exact=true"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""[ { "id": "g-tenants", "name": "tenants", "path": "/tenants" } ]""", System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Get && path.Contains("/groups/g-tenants/children"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""
                    [
                        { "id": "g-t1", "name": "{{tenantId1}}", "path": "/tenants/{{tenantId1}}" },
                        { "id": "g-t2", "name": "{{tenantId2}}", "path": "/tenants/{{tenantId2}}" }
                    ]
                    """, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Get && path.Contains("/groups/g-t1/children"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""
                    [
                        { "id": "g-t1-analyst", "name": "Analyst", "path": "/tenants/{{tenantId1}}/Analyst" },
                        { "id": "g-t1-owner", "name": "TenantOwner", "path": "/tenants/{{tenantId1}}/TenantOwner" }
                    ]
                    """, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Get && path.Contains("/users/u1/groups"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""
                    [
                        { "id": "g-t1-analyst", "name": "Analyst", "path": "/tenants/{{tenantId1}}/Analyst" },
                        { "id": "g-t2-analyst", "name": "Analyst", "path": "/tenants/{{tenantId2}}/Analyst" },
                        { "id": "g-unrelated", "name": "Developers", "path": "/developers" }
                    ]
                    """, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Delete && path.Contains("/users/u1/groups/"))
            {
                deletedGroups.Add(path.Split('/')[^1]);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (req.Method == HttpMethod.Put && path.Contains("/users/u1/groups/"))
            {
                addedGroups.Add(path.Split('/')[^1]);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        await service.SetUserTenantRolesAsync("u1", tenantId1, ["TenantOwner"], TestContext.Current.CancellationToken);

        // Only tenant 1's Analyst group was removed
        deletedGroups.Should().ContainSingle(g => g == "g-t1-analyst");
        deletedGroups.Should().NotContain("g-t2-analyst");
        deletedGroups.Should().NotContain("g-unrelated");

        // Only tenant 1's TenantOwner group was added
        addedGroups.Should().ContainSingle(g => g == "g-t1-owner");
    }

    [Fact]
    public async Task SetUserTenantRolesAsync_WhenUserAlreadyHasTargetRole_DoesNotIssueRedundantPut()
    {
        var tenantId = Guid.NewGuid();
        var putCount = 0;
        var deleteCount = 0;

        var service = CreateService(req =>
        {
            var path = req.RequestUri!.PathAndQuery;

            if (req.Method == HttpMethod.Get && path.Contains("/groups?search=tenants&exact=true"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""[ { "id": "g-tenants", "name": "tenants", "path": "/tenants" } ]""", System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Get && path.Contains("/groups/g-tenants/children"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""[ { "id": "g-t1", "name": "{{tenantId}}", "path": "/tenants/{{tenantId}}" } ]""", System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Get && path.Contains("/groups/g-t1/children"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""[ { "id": "g-owner", "name": "TenantOwner", "path": "/tenants/{{tenantId}}/TenantOwner" } ]""", System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Get && path.Contains("/users/u1/groups"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""[ { "id": "g-owner", "name": "TenantOwner", "path": "/tenants/{{tenantId}}/TenantOwner" } ]""", System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Put)
            {
                putCount++;
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (req.Method == HttpMethod.Delete)
            {
                deleteCount++;
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        await service.SetUserTenantRolesAsync("u1", tenantId, ["TenantOwner"], TestContext.Current.CancellationToken);

        putCount.Should().Be(0);
        deleteCount.Should().Be(0);
    }

    [Fact]
    public async Task EnsureUserExistsByEmailAsync_WhenPostReturns409Conflict_ReturnsExistingUser()
    {
        var service = CreateService(req =>
        {
            if (req.Method == HttpMethod.Get && req.RequestUri!.PathAndQuery.Contains("/users?email=existing%40example.com"))
            {
                var json = """
                [
                    {
                        "id": "existing-id",
                        "email": "existing@example.com",
                        "username": "existing@example.com",
                        "enabled": true,
                        "emailVerified": true,
                        "requiredActions": []
                    }
                ]
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Post)
            {
                return new HttpResponseMessage(HttpStatusCode.Conflict);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var user = await service.EnsureUserExistsByEmailAsync("existing@example.com", TestContext.Current.CancellationToken);

        user.Should().NotBeNull();
        user.Id.Should().Be("existing-id");
        user.Email.Should().Be("existing@example.com");
    }

    [Fact]
    public async Task RequiresPasswordSetupAsync_WithOnlyOtpCredential_ReturnsTrue()
    {
        var service = CreateService(req =>
        {
            if (req.RequestUri!.PathAndQuery.Contains("/users/user-otp/credentials"))
            {
                var json = """
                [
                    {
                        "id": "cred-otp",
                        "type": "otp",
                        "userLabel": "Authenticator App"
                    }
                ]
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }
            if (req.RequestUri.PathAndQuery.Contains("/users/user-otp"))
            {
                var json = """
                {
                    "id": "user-otp",
                    "email": "otp@example.com",
                    "username": "otp",
                    "enabled": true,
                    "emailVerified": true,
                    "requiredActions": []
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var result = await service.RequiresPasswordSetupAsync("user-otp", TestContext.Current.CancellationToken);

        result.Should().BeTrue();
    }

    [Fact]
    public async Task RequiresPasswordSetupAsync_WhenCredentialsEndpointReturns500_ReturnsTrueAsFailSafe()
    {
        var service = CreateService(req =>
        {
            if (req.RequestUri!.PathAndQuery.Contains("/users/user-err/credentials"))
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            }
            if (req.RequestUri.PathAndQuery.Contains("/users/user-err"))
            {
                var json = """
                {
                    "id": "user-err",
                    "email": "err@example.com",
                    "username": "err",
                    "enabled": true,
                    "emailVerified": true,
                    "requiredActions": []
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var result = await service.RequiresPasswordSetupAsync("user-err", TestContext.Current.CancellationToken);

        result.Should().BeTrue();
    }
}

