namespace InboxHero.ApiGateway.Tests.OpenApi;

public sealed class OpenApiAggregatorTests
{
    [Fact]
    public async Task AggregateOpenApiDocumentsAsync_RewritesNestedSchemaRefsInPathsAndSchemas()
    {
        var openApiJson = """
            {
              "openapi": "3.0.1",
              "paths": {
                "/api/contacts": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/json": {
                          "schema": { "$ref": "#/components/schemas/CreateContactRequest" }
                        }
                      }
                    },
                    "responses": {
                      "200": {
                        "content": {
                          "application/json": {
                            "schema": {
                              "type": "array",
                              "items": { "$ref": "#/components/schemas/ContactResponse" }
                            }
                          }
                        }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": {
                  "CreateContactRequest": {
                    "type": "object",
                    "properties": {
                      "address": { "$ref": "#/components/schemas/AddressItem" },
                      "tags": {
                        "type": "array",
                        "items": { "$ref": "#/components/schemas/TagItem" }
                      }
                    }
                  },
                  "ContactResponse": {
                    "allOf": [
                      { "$ref": "#/components/schemas/AddressItem" }
                    ]
                  },
                  "AddressItem": { "type": "object" },
                  "TagItem": { "type": "string" }
                }
              },
              "tags": [{ "name": "Contacts" }]
            }
            """;

        var proxyConfig = CreateProxyConfig(
            [CreateRoute("contacts-route", "contacts-cluster", "/api/contacts/{**catch-all}")],
            [CreateCluster("contacts-cluster", "https://contacts-service")]);

        var aggregator = CreateAggregator(
            proxyConfig,
            new Dictionary<string, Func<HttpResponseMessage>>
            {
                ["https://contacts-service/openapi/v1.json"] = () => CreateJsonResponse(openApiJson)
            });

        using var doc = await aggregator.AggregateOpenApiDocumentsAsync(
            "https://gateway.local",
            TestContext.Current.CancellationToken);

        var root = doc.RootElement;
        var postOp = root.GetProperty("paths").GetProperty("/api/contacts").GetProperty("post");
        postOp.GetProperty("requestBody").GetProperty("content").GetProperty("application/json")
            .GetProperty("schema").GetProperty("$ref").GetString()
            .Should().Be("#/components/schemas/ContactsCreateContactRequest");

        postOp.GetProperty("responses").GetProperty("200").GetProperty("content").GetProperty("application/json")
            .GetProperty("schema").GetProperty("items").GetProperty("$ref").GetString()
            .Should().Be("#/components/schemas/ContactsContactResponse");

        var schemas = root.GetProperty("components").GetProperty("schemas");
        schemas.GetProperty("ContactsCreateContactRequest").GetProperty("properties")
            .GetProperty("address").GetProperty("$ref").GetString()
            .Should().Be("#/components/schemas/ContactsAddressItem");

        schemas.GetProperty("ContactsCreateContactRequest").GetProperty("properties")
            .GetProperty("tags").GetProperty("items").GetProperty("$ref").GetString()
            .Should().Be("#/components/schemas/ContactsTagItem");

        schemas.GetProperty("ContactsContactResponse").GetProperty("allOf")[0]
            .GetProperty("$ref").GetString()
            .Should().Be("#/components/schemas/ContactsAddressItem");

        root.GetProperty("tags").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task AggregateOpenApiDocumentsAsync_AppliesPathPatternTransforms_LongestPrefixFirst()
    {
        var tenantOpenApiJson = """
            {
              "openapi": "3.0.1",
              "paths": {
                "/api/tenants": { "get": { "summary": "List tenants" } },
                "/api/invitations/accept": { "post": { "summary": "Accept invitation" } }
              },
              "components": { "schemas": {} }
            }
            """;

        var proxyConfig = CreateProxyConfig(
            [
                CreateRoute("tenant-management-route", "tenant-management-cluster", "/api/tenant-management/{**catch-all}", "/api/{**catch-all}"),
                CreateRoute("tenant-management-invitations-route", "tenant-management-cluster", "/api/tenant-management/invitations/{**catch-all}", "/api/invitations/{**catch-all}"),
                CreateRoute("tenant-management-openapi", "tenant-management-cluster", "/openapi/tenant-management/{**catch-all}", "/openapi/{**catch-all}")
            ],
            [CreateCluster("tenant-management-cluster", "https://tenant-service")]);

        var fetchCount = 0;
        var aggregator = CreateAggregator(
            proxyConfig,
            new Dictionary<string, Func<HttpResponseMessage>>
            {
                ["https://tenant-service/openapi/v1.json"] = () =>
                {
                    fetchCount++;
                    return CreateJsonResponse(tenantOpenApiJson);
                }
            });

        using var doc = await aggregator.AggregateOpenApiDocumentsAsync(
            "https://gateway.local",
            TestContext.Current.CancellationToken);

        fetchCount.Should().Be(1);
        var paths = doc.RootElement.GetProperty("paths");
        paths.TryGetProperty("/api/tenant-management/tenants", out _).Should().BeTrue();
        paths.TryGetProperty("/api/tenant-management/invitations/accept", out _).Should().BeTrue();
        paths.TryGetProperty("/api/tenants", out _).Should().BeFalse();
    }

    [Fact]
    public async Task AggregateOpenApiDocumentsAsync_HandlesMultiRouteClusterAndIdentityPreference()
    {
        var analyticsOpenApiJson = """
            {
              "openapi": "3.0.1",
              "paths": {
                "/api/analytics/campaigns": { "get": {} },
                "/api/t/o/{campaignId}/{contactId}": { "get": {} }
              },
              "components": { "schemas": {} }
            }
            """;

        var proxyConfig = CreateProxyConfig(
            [
                CreateRoute("analytics-route", "analytics-cluster", "/api/analytics/{**catch-all}"),
                CreateRoute("tracking-short-route", "analytics-cluster", "/t/{**catch-all}", "/api/t/{**catch-all}"),
                CreateRoute("tracking-route", "analytics-cluster", "/api/t/{**catch-all}")
            ],
            [CreateCluster("analytics-cluster", "https://analytics-service")]);

        var aggregator = CreateAggregator(
            proxyConfig,
            new Dictionary<string, Func<HttpResponseMessage>>
            {
                ["https://analytics-service/openapi/v1.json"] = () => CreateJsonResponse(analyticsOpenApiJson)
            });

        using var doc = await aggregator.AggregateOpenApiDocumentsAsync(
            "https://gateway.local",
            TestContext.Current.CancellationToken);

        var paths = doc.RootElement.GetProperty("paths");
        paths.TryGetProperty("/api/analytics/campaigns", out _).Should().BeTrue();
        paths.TryGetProperty("/api/t/o/{campaignId}/{contactId}", out _).Should().BeTrue();
    }

    [Fact]
    public async Task AggregateOpenApiDocumentsAsync_CachesResultAcrossCalls()
    {
        var openApiJson = """{ "openapi": "3.0.1", "paths": { "/api/contacts": { "get": {} } } }""";
        var proxyConfig = CreateProxyConfig(
            [CreateRoute("contacts-route", "contacts-cluster", "/api/contacts/{**catch-all}")],
            [CreateCluster("contacts-cluster", "https://contacts-service")]);

        var fetchCount = 0;
        var aggregator = CreateAggregator(
            proxyConfig,
            new Dictionary<string, Func<HttpResponseMessage>>
            {
                ["https://contacts-service/openapi/v1.json"] = () =>
                {
                    fetchCount++;
                    return CreateJsonResponse(openApiJson);
                }
            });

        var first = await aggregator.AggregateOpenApiDocumentsAsync("https://gateway.local", TestContext.Current.CancellationToken);
        var second = await aggregator.AggregateOpenApiDocumentsAsync("https://gateway.local", TestContext.Current.CancellationToken);

        fetchCount.Should().Be(1);
        second.Should().BeSameAs(first);
    }

    [Fact]
    public async Task AggregateOpenApiDocumentsAsync_ReturnsEmptyDocument_WhenNoServicesDiscovered()
    {
        var proxyConfig = CreateProxyConfig([], []);
        var aggregator = CreateAggregator(proxyConfig, []);

        using var doc = await aggregator.AggregateOpenApiDocumentsAsync(
            "https://gateway.local",
            TestContext.Current.CancellationToken);

        doc.RootElement.GetProperty("paths").EnumerateObject().Should().BeEmpty();
        doc.RootElement.GetProperty("servers")[0].GetProperty("url").GetString().Should().Be("https://gateway.local");
    }

    [Fact]
    public async Task AggregateOpenApiDocumentsAsync_SkipsFailingOrInvalidServices_WithoutThrowing()
    {
        var validJson = """{ "openapi": "3.0.1", "paths": { "/api/campaigns": { "get": {} } } }""";
        var proxyConfig = CreateProxyConfig(
            [
                CreateRoute("broken-route", "broken-cluster", "/api/broken/{**catch-all}"),
                CreateRoute("invalid-json-route", "invalid-cluster", "/api/invalid/{**catch-all}"),
                CreateRoute("empty-route", "empty-cluster", "/api/empty/{**catch-all}"),
                CreateRoute("campaigns-route", "campaigns-cluster", "/api/campaigns/{**catch-all}")
            ],
            [
                CreateCluster("broken-cluster", "https://broken-service"),
                CreateCluster("invalid-cluster", "https://invalid-service"),
                CreateCluster("empty-cluster", "https://empty-service"),
                CreateCluster("campaigns-cluster", "https://campaigns-service")
            ]);

        var aggregator = CreateAggregator(
            proxyConfig,
            new Dictionary<string, Func<HttpResponseMessage>>
            {
                ["https://broken-service/openapi/v1.json"] = () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
                ["https://invalid-service/openapi/v1.json"] = () => CreateJsonResponse("{not valid json"),
                ["https://empty-service/openapi/v1.json"] = () => CreateJsonResponse("   "),
                ["https://campaigns-service/openapi/v1.json"] = () => CreateJsonResponse(validJson)
            });

        using var doc = await aggregator.AggregateOpenApiDocumentsAsync(
            "https://gateway.local",
            TestContext.Current.CancellationToken);

        var paths = doc.RootElement.GetProperty("paths");
        paths.TryGetProperty("/api/campaigns", out _).Should().BeTrue();
        paths.EnumerateObject().Count().Should().Be(1);
    }

    [Fact]
    public async Task AggregateOpenApiDocumentsAsync_HandlesTransportTimeoutUnexpectedAndNonObjectErrors()
    {
        var validJson = """{ "openapi": "3.0.1", "paths": { "/api/ok": { "get": {} } } }""";
        var proxyConfig = CreateProxyConfig(
            [
                CreateRoute("http-err-route", "http-err-cluster", "/api/http-err/{**catch-all}"),
                CreateRoute("timeout-route", "timeout-cluster", "/api/timeout/{**catch-all}"),
                CreateRoute("unexpected-route", "unexpected-cluster", "/api/unexpected/{**catch-all}"),
                CreateRoute("array-route", "array-cluster", "/api/array/{**catch-all}"),
                CreateRoute("ok-route", "ok-cluster", "/api/ok/{**catch-all}")
            ],
            [
                CreateCluster("http-err-cluster", "https://http-err-service"),
                CreateCluster("timeout-cluster", "https://timeout-service"),
                CreateCluster("unexpected-cluster", "https://unexpected-service"),
                CreateCluster("array-cluster", "https://array-service"),
                CreateCluster("ok-cluster", "https://ok-service")
            ]);

        var aggregator = CreateAggregator(
            proxyConfig,
            new Dictionary<string, Func<HttpResponseMessage>>
            {
                ["https://timeout-service/openapi/v1.json"] = () => throw new TaskCanceledException("timeout"),
                ["https://unexpected-service/openapi/v1.json"] = () => throw new InvalidOperationException("boom"),
                ["https://array-service/openapi/v1.json"] = () => CreateJsonResponse("[1, 2, 3]"),
                ["https://ok-service/openapi/v1.json"] = () => CreateJsonResponse(validJson)
            });

        using var doc = await aggregator.AggregateOpenApiDocumentsAsync(
            "https://gateway.local",
            TestContext.Current.CancellationToken);

        var paths = doc.RootElement.GetProperty("paths");
        paths.TryGetProperty("/api/ok", out _).Should().BeTrue();
        paths.EnumerateObject().Count().Should().Be(1);
    }

    [Fact]
    public async Task AggregateOpenApiDocumentsAsync_HandlesRouteDiscoveryAndPathRewriteEdgeCases()
    {
        var openApiJson = """
            {
              "openapi": "3.0.1",
              "paths": {
                "/api/unmatched": { "get": {} },
                "/api/null-path": null
              },
              "tags": [null]
            }
            """;

        var proxyConfig = CreateProxyConfig(
            [
                new RouteConfig { RouteId = "empty-path-route", ClusterId = "edge-cluster", Match = new RouteMatch { Path = "" } },
                CreateRoute("missing-cluster-route", "missing-cluster", "/api/missing/{**catch-all}"),
                new RouteConfig
                {
                    RouteId = "header-transform-route",
                    ClusterId = "edge-cluster",
                    Match = new RouteMatch { Path = "/api/edge/{**catch-all}" },
                    Transforms = [new Dictionary<string, string> { ["RequestHeader"] = "X-Test" }]
                },
                CreateRoute("empty-backend-prefix-route", "edge-cluster", "/api/fallback/{**catch-all}", "/{**catch-all}")
            ],
            [CreateCluster("edge-cluster", "https://edge-service")]);

        var aggregator = CreateAggregator(
            proxyConfig,
            new Dictionary<string, Func<HttpResponseMessage>>
            {
                ["https://edge-service/openapi/v1.json"] = () => CreateJsonResponse(openApiJson)
            });

        using var doc = await aggregator.AggregateOpenApiDocumentsAsync(
            "https://gateway.local",
            TestContext.Current.CancellationToken);

        var paths = doc.RootElement.GetProperty("paths");
        paths.TryGetProperty("/api/unmatched", out _).Should().BeTrue();
        paths.GetProperty("/api/null-path").ValueKind.Should().Be(JsonValueKind.Null);
        doc.RootElement.GetProperty("tags")[0].ValueKind.Should().Be(JsonValueKind.Null);
    }

    private static OpenApiAggregator CreateAggregator(
        IProxyConfigProvider proxyConfig,
        Dictionary<string, Func<HttpResponseMessage>> responses)
    {
        var httpClientFactory = Substitute.For<IHttpClientFactory>();
        httpClientFactory.CreateClient(Arg.Any<string>())
            .Returns(_ => new HttpClient(new StubHttpMessageHandler(responses)));

        var memoryCache = new MemoryCache(new MemoryCacheOptions());
        return new OpenApiAggregator(
            httpClientFactory,
            memoryCache,
            NullLogger<OpenApiAggregator>.Instance,
            proxyConfig);
    }

    private static IProxyConfigProvider CreateProxyConfig(RouteConfig[] routes, ClusterConfig[] clusters)
    {
        var config = new StaticProxyConfig(routes, clusters);
        var provider = Substitute.For<IProxyConfigProvider>();
        provider.GetConfig().Returns(config);
        return provider;
    }

    private static RouteConfig CreateRoute(string routeId, string clusterId, string matchPath, string? pathPattern = null) =>
        new()
        {
            RouteId = routeId,
            ClusterId = clusterId,
            Match = new RouteMatch { Path = matchPath },
            Transforms = pathPattern is null
                ? null
                : [new Dictionary<string, string> { ["PathPattern"] = pathPattern }]
        };

    private static ClusterConfig CreateCluster(string clusterId, string address) =>
        new()
        {
            ClusterId = clusterId,
            Destinations = new Dictionary<string, DestinationConfig>
            {
                ["destination1"] = new() { Address = address }
            }
        };

    private static HttpResponseMessage CreateJsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler(Dictionary<string, Func<HttpResponseMessage>> responses) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.ToString() ?? string.Empty;
            if (responses.TryGetValue(url, out var factory))
            {
                return Task.FromResult(factory());
            }

            throw new HttpRequestException($"Unexpected request to {url}");
        }
    }

    private sealed class StaticProxyConfig(IReadOnlyList<RouteConfig> routes, IReadOnlyList<ClusterConfig> clusters) : IProxyConfig
    {
        public IReadOnlyList<RouteConfig> Routes { get; } = routes;

        public IReadOnlyList<ClusterConfig> Clusters { get; } = clusters;

        public IChangeToken ChangeToken { get; } = new CancellationChangeToken(CancellationToken.None);
    }
}
