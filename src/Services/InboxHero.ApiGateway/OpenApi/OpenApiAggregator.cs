namespace InboxHero.ApiGateway.OpenApi;

public sealed class OpenApiAggregator(
    IHttpClientFactory httpClientFactory,
    IMemoryCache cache,
    ILogger<OpenApiAggregator> logger,
    IProxyConfigProvider proxyConfig)
{
    private const string CacheKey = "aggregated-openapi";
    private const string SchemaRefPrefix = "#/components/schemas/";

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IMemoryCache _cache = cache;
    private readonly ILogger<OpenApiAggregator> _logger = logger;
    private readonly IProxyConfigProvider _proxyConfig = proxyConfig;

    public async Task<JsonDocument> AggregateOpenApiDocumentsAsync(
        string baseUrl,
        CancellationToken cancellationToken = default)
    {
        if (_cache.TryGetValue(CacheKey, out JsonDocument? cachedDoc) && cachedDoc is not null)
        {
            _logger.LogDebug("Returning cached aggregated OpenAPI document");
            return cachedDoc;
        }

        _logger.LogInformation("Building aggregated OpenAPI document...");

        var services = DiscoverServices();
        if (services.Count == 0)
        {
            _logger.LogWarning("No services discovered from YARP configuration. Returning empty document.");
            return CreateEmptyDocument(baseUrl);
        }

        _logger.LogInformation("Discovered {ServiceCount} services, fetching OpenAPI documents...", services.Count);

        var (aggregatedPaths, aggregatedSchemas, aggregatedTags) =
            await FetchAndAggregateServicesAsync(services, cancellationToken);

        _logger.LogInformation(
            "Aggregated {PathCount} paths and {SchemaCount} schemas from {ServiceCount} services",
            aggregatedPaths.Count,
            aggregatedSchemas.Count,
            services.Count);

        var aggregatedDoc = BuildAggregatedDocument(baseUrl, aggregatedPaths, aggregatedSchemas, aggregatedTags);
        _cache.Set(CacheKey, aggregatedDoc, TimeSpan.FromMinutes(5));

        return aggregatedDoc;
    }

    private async Task<(Dictionary<string, JsonNode?> Paths, Dictionary<string, JsonNode?> Schemas, List<JsonNode?> Tags)>
        FetchAndAggregateServicesAsync(List<ServiceInfo> services, CancellationToken cancellationToken)
    {
        var aggregatedPaths = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        var aggregatedSchemas = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        var aggregatedTags = new List<JsonNode?>();

        using var httpClient = _httpClientFactory.CreateClient();
        httpClient.Timeout = TimeSpan.FromSeconds(10);

        foreach (var service in services)
        {
            await FetchAndMergeServiceAsync(
                httpClient,
                service,
                aggregatedPaths,
                aggregatedSchemas,
                aggregatedTags,
                cancellationToken);
        }

        return (aggregatedPaths, aggregatedSchemas, aggregatedTags);
    }

    private async Task FetchAndMergeServiceAsync(
        HttpClient httpClient,
        ServiceInfo service,
        Dictionary<string, JsonNode?> aggregatedPaths,
        Dictionary<string, JsonNode?> aggregatedSchemas,
        List<JsonNode?> aggregatedTags,
        CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogInformation("Fetching OpenAPI from {ServiceName} at {Url}", service.Name, service.OpenApiUrl);
            using var response = await httpClient.GetAsync(service.OpenApiUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Failed to fetch OpenAPI document from {ServiceName}: {StatusCode}",
                    service.Name,
                    response.StatusCode);
                return;
            }

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(content))
            {
                _logger.LogWarning("Empty OpenAPI document received from {ServiceName}", service.Name);
                return;
            }

            MergeServiceOpenApiDocument(service, content, aggregatedPaths, aggregatedSchemas, aggregatedTags);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(
                ex,
                "HTTP error fetching OpenAPI document from {ServiceName} at {Url}. Service may not be running.",
                service.Name,
                service.OpenApiUrl);
        }
        catch (TaskCanceledException ex)
        {
            _logger.LogError(ex, "Timeout fetching OpenAPI document from {ServiceName}", service.Name);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Invalid JSON in OpenAPI document from {ServiceName}", service.Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error fetching OpenAPI document from {ServiceName}", service.Name);
        }
    }

    private void MergeServiceOpenApiDocument(
        ServiceInfo service,
        string content,
        Dictionary<string, JsonNode?> aggregatedPaths,
        Dictionary<string, JsonNode?> aggregatedSchemas,
        List<JsonNode?> aggregatedTags)
    {
        if (JsonNode.Parse(content) is not JsonObject root)
        {
            _logger.LogWarning("OpenAPI document from {ServiceName} is not a JSON object", service.Name);
            return;
        }

        _logger.LogDebug("Successfully fetched OpenAPI from {ServiceName}", service.Name);

        if (root["paths"] is JsonObject paths)
        {
            MergePaths(service, paths, aggregatedPaths);
        }

        if (root["components"] is JsonObject components &&
            components["schemas"] is JsonObject schemas)
        {
            MergeSchemas(service.Name, schemas, aggregatedSchemas);
        }

        if (root["tags"] is JsonArray tags)
        {
            foreach (var tag in tags)
            {
                aggregatedTags.Add(tag?.DeepClone());
            }
        }
    }

    private void MergePaths(
        ServiceInfo service,
        JsonObject paths,
        Dictionary<string, JsonNode?> aggregatedPaths)
    {
        var pathCount = 0;
        foreach (var (backendPath, pathValue) in paths)
        {
            var clonedPath = pathValue?.DeepClone();
            RewriteSchemaRefs(clonedPath, service.Name);

            var gatewayPath = RewritePath(backendPath, service.Routes);
            aggregatedPaths[gatewayPath] = clonedPath;
            pathCount++;
        }

        _logger.LogDebug("Extracted {PathCount} paths from {ServiceName}", pathCount, service.Name);
    }

    private void MergeSchemas(
        string serviceName,
        JsonObject schemas,
        Dictionary<string, JsonNode?> aggregatedSchemas)
    {
        var schemaCount = 0;
        foreach (var (schemaName, schemaValue) in schemas)
        {
            var clonedSchema = schemaValue?.DeepClone();
            RewriteSchemaRefs(clonedSchema, serviceName);
            aggregatedSchemas[$"{serviceName}{schemaName}"] = clonedSchema;
            schemaCount++;
        }

        _logger.LogDebug("Extracted {SchemaCount} schemas from {ServiceName}", schemaCount, serviceName);
    }

    private List<ServiceInfo> DiscoverServices()
    {
        var config = _proxyConfig.GetConfig();
        var routesByCluster = GroupApiRoutesByCluster(config.Routes);
        var services = new List<ServiceInfo>();

        foreach (var (clusterId, routes) in routesByCluster)
        {
            var cluster = config.Clusters.FirstOrDefault(c =>
                string.Equals(c.ClusterId, clusterId, StringComparison.OrdinalIgnoreCase));
            var address = cluster?.Destinations?.Values.FirstOrDefault()?.Address;
            if (string.IsNullOrWhiteSpace(address))
            {
                continue;
            }

            var serviceName = DeriveServiceName(clusterId);
            var baseAddress = address.TrimEnd('/');
            var orderedRoutes = routes
                .OrderByDescending(r => r.BackendPrefix.Length)
                .ThenByDescending(r => string.Equals(r.BackendPrefix, r.GatewayPrefix, StringComparison.OrdinalIgnoreCase))
                .ToList();

            services.Add(new ServiceInfo
            {
                Name = serviceName,
                ClusterId = clusterId,
                BaseAddress = baseAddress,
                OpenApiUrl = $"{baseAddress}/openapi/v1.json",
                Routes = orderedRoutes
            });

            _logger.LogInformation(
                "Discovered service: {ServiceName} at {BaseAddress} with {RouteCount} routes",
                serviceName,
                baseAddress,
                orderedRoutes.Count);
        }

        return services;
    }

    private static Dictionary<string, List<RoutePathRewrite>> GroupApiRoutesByCluster(
        IReadOnlyList<RouteConfig> routes)
    {
        var routesByCluster = new Dictionary<string, List<RoutePathRewrite>>(StringComparer.OrdinalIgnoreCase);

        foreach (var route in routes)
        {
            if (route.RouteId.EndsWith("-openapi", StringComparison.OrdinalIgnoreCase) ||
                !route.RouteId.EndsWith("-route", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(route.ClusterId))
            {
                continue;
            }

            var gatewayPrefix = ExtractPathPrefix(route.Match.Path);
            if (string.IsNullOrEmpty(gatewayPrefix))
            {
                continue;
            }

            var backendPrefix = ExtractBackendPrefix(route, gatewayPrefix);
            if (!routesByCluster.TryGetValue(route.ClusterId, out var clusterRoutes))
            {
                clusterRoutes = [];
                routesByCluster[route.ClusterId] = clusterRoutes;
            }

            clusterRoutes.Add(new RoutePathRewrite(gatewayPrefix, backendPrefix));
        }

        return routesByCluster;
    }

    private static string ExtractBackendPrefix(RouteConfig route, string gatewayPrefix)
    {
        if (route.Transforms is null)
        {
            return gatewayPrefix;
        }

        foreach (var transform in route.Transforms)
        {
            var match = transform.FirstOrDefault(kv =>
                string.Equals(kv.Key, "PathPattern", StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(match.Value))
            {
                return ExtractPathPrefix(match.Value);
            }
        }

        return gatewayPrefix;
    }

    private static string ExtractPathPrefix(string? routePath)
    {
        if (string.IsNullOrEmpty(routePath))
        {
            return string.Empty;
        }

        return routePath
            .Replace("/{**catch-all}", string.Empty, StringComparison.Ordinal)
            .Replace("/{*catch-all}", string.Empty, StringComparison.Ordinal)
            .Replace("/**", string.Empty, StringComparison.Ordinal)
            .TrimEnd('/');
    }

    private static string RewritePath(string backendPath, IReadOnlyList<RoutePathRewrite> routes)
    {
        foreach (var route in routes)
        {
            if (!IsPrefixMatch(backendPath, route.BackendPrefix))
            {
                continue;
            }

            var suffix = backendPath[route.BackendPrefix.Length..];
            return string.IsNullOrEmpty(route.GatewayPrefix)
                ? suffix
                : $"{route.GatewayPrefix}{suffix}";
        }

        return backendPath;
    }

    private static bool IsPrefixMatch(string path, string prefix)
    {
        if (string.IsNullOrEmpty(prefix))
        {
            return false;
        }

        if (path.Equals(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
               path.Length > prefix.Length &&
               path[prefix.Length] == '/';
    }

    private static void RewriteSchemaRefs(JsonNode? node, string serviceName)
    {
        if (node is JsonObject obj)
        {
            if (obj.TryGetPropertyValue("$ref", out var refNode) &&
                refNode is JsonValue refValue &&
                refValue.TryGetValue<string>(out var refString) &&
                refString.StartsWith(SchemaRefPrefix, StringComparison.Ordinal))
            {
                obj["$ref"] = $"{SchemaRefPrefix}{serviceName}{refString[SchemaRefPrefix.Length..]}";
            }

            foreach (var (_, child) in obj)
            {
                if (child is JsonObject or JsonArray)
                {
                    RewriteSchemaRefs(child, serviceName);
                }
            }

            return;
        }

        if (node is JsonArray arr)
        {
            foreach (var item in arr)
            {
                RewriteSchemaRefs(item, serviceName);
            }
        }
    }

    private static string DeriveServiceName(string clusterId)
    {
        var name = clusterId
            .Replace("-cluster", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("_", " ", StringComparison.Ordinal)
            .Replace("-", " ", StringComparison.Ordinal);

        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Concat(words.Select(w =>
            char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));
    }

    private static JsonDocument CreateEmptyDocument(string baseUrl)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteOpenApiHeader(
                writer,
                baseUrl,
                "No backend services discovered. Make sure services are running and accessible.");

            writer.WriteStartObject("paths");
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        stream.Position = 0;
        return JsonDocument.Parse(stream);
    }

    private static JsonDocument BuildAggregatedDocument(
        string baseUrl,
        Dictionary<string, JsonNode?> paths,
        Dictionary<string, JsonNode?> schemas,
        List<JsonNode?> tags)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteOpenApiHeader(writer, baseUrl, "Unified API gateway aggregating all InboxHero microservices");

            WriteNodeDictionary(writer, "paths", paths);

            writer.WriteStartObject("components");
            WriteNodeDictionary(writer, "schemas", schemas);
            writer.WriteEndObject();

            if (tags.Count > 0)
            {
                writer.WriteStartArray("tags");
                foreach (var tag in tags)
                {
                    WriteNode(writer, tag);
                }
                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }

        stream.Position = 0;
        return JsonDocument.Parse(stream);
    }

    private static void WriteNodeDictionary(Utf8JsonWriter writer, string propertyName, Dictionary<string, JsonNode?> items)
    {
        writer.WriteStartObject(propertyName);
        foreach (var (key, value) in items)
        {
            writer.WritePropertyName(key);
            WriteNode(writer, value);
        }
        writer.WriteEndObject();
    }

    private static void WriteNode(Utf8JsonWriter writer, JsonNode? node)
    {
        if (node is null)
        {
            writer.WriteNullValue();
            return;
        }

        node.WriteTo(writer);
    }

    private static void WriteOpenApiHeader(Utf8JsonWriter writer, string baseUrl, string description)
    {
        writer.WriteStartObject();
        writer.WriteString("openapi", "3.0.1");

        writer.WriteStartObject("info");
        writer.WriteString("title", "InboxHero API Gateway");
        writer.WriteString("version", "v1");
        writer.WriteString("description", description);
        writer.WriteEndObject();

        writer.WriteStartArray("servers");
        writer.WriteStartObject();
        writer.WriteString("url", baseUrl);
        writer.WriteEndObject();
        writer.WriteEndArray();
    }

    private sealed record RoutePathRewrite(string GatewayPrefix, string BackendPrefix);

    private sealed record ServiceInfo
    {
        public required string Name { get; init; }
        public required string ClusterId { get; init; }
        public required string BaseAddress { get; init; }
        public required string OpenApiUrl { get; init; }
        public required IReadOnlyList<RoutePathRewrite> Routes { get; init; }
    }
}
