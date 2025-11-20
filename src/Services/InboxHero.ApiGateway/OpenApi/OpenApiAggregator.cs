namespace InboxHero.ApiGateway.OpenApi;

/// <summary>
/// Service that aggregates OpenAPI documents from multiple microservices
/// Auto-discovers services from YARP configuration
/// </summary>
public class OpenApiAggregator
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _cache;
    private readonly ILogger<OpenApiAggregator> _logger;
    private readonly IProxyConfigProvider _proxyConfig;

    public OpenApiAggregator(
        IHttpClientFactory httpClientFactory,
        IMemoryCache cache,
        ILogger<OpenApiAggregator> logger,
        IProxyConfigProvider proxyConfig)
    {
        _httpClientFactory = httpClientFactory;
        _cache = cache;
        _logger = logger;
        _proxyConfig = proxyConfig;
    }

    /// <summary>
    /// Aggregates OpenAPI documents from all services
    /// </summary>
    public async Task<JsonDocument> AggregateOpenApiDocumentsAsync(string baseUrl, CancellationToken cancellationToken = default)
    {
        var cacheKey = "aggregated-openapi";
        
        if (_cache.TryGetValue(cacheKey, out JsonDocument? cachedDoc) && cachedDoc != null)
        {
            _logger.LogDebug("Returning cached aggregated OpenAPI document");
            return cachedDoc;
        }

        _logger.LogInformation("Building aggregated OpenAPI document...");

        // Auto-discover services from YARP configuration
        var services = await DiscoverServicesAsync();

        if (services.Count == 0)
        {
            _logger.LogWarning("No services discovered from YARP configuration. Returning empty document.");
            return CreateEmptyDocument(baseUrl);
        }

        _logger.LogInformation("Discovered {ServiceCount} services, fetching OpenAPI documents...", services.Count);

        var aggregatedPaths = new Dictionary<string, JsonElement>();
        var aggregatedSchemas = new Dictionary<string, JsonElement>();
        var aggregatedTags = new List<JsonElement>();

        var httpClient = _httpClientFactory.CreateClient();
        httpClient.Timeout = TimeSpan.FromSeconds(10);

        foreach (var service in services)
        {
            try
            {
                _logger.LogInformation("Fetching OpenAPI from {ServiceName} at {Url}", service.Name, service.OpenApiUrl);
                
                var response = await httpClient.GetAsync(service.OpenApiUrl, cancellationToken);
                
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Failed to fetch OpenAPI document from {ServiceName}: {StatusCode}", 
                        service.Name, response.StatusCode);
                    continue;
                }

                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                
                if (string.IsNullOrWhiteSpace(content))
                {
                    _logger.LogWarning("Empty OpenAPI document received from {ServiceName}", service.Name);
                    continue;
                }

                using var doc = JsonDocument.Parse(content);
                var root = doc.RootElement;

                _logger.LogDebug("Successfully fetched OpenAPI from {ServiceName}", service.Name);

                // Extract paths
                if (root.TryGetProperty("paths", out var paths))
                {
                    var pathCount = 0;
                    foreach (var path in paths.EnumerateObject())
                    {
                        // Gateway and backend paths now match exactly!
                        // Just use the backend path as-is
                        aggregatedPaths[path.Name] = path.Value.Clone();
                        pathCount++;
                    }
                    _logger.LogDebug("Extracted {PathCount} paths from {ServiceName}", pathCount, service.Name);
                }

                // Extract schemas with service prefix to avoid conflicts
                if (root.TryGetProperty("components", out var components) &&
                    components.TryGetProperty("schemas", out var schemas))
                {
                    var schemaCount = 0;
                    foreach (var schema in schemas.EnumerateObject())
                    {
                        var prefixedName = $"{service.Name}{schema.Name}";
                        aggregatedSchemas[prefixedName] = schema.Value.Clone();
                        schemaCount++;
                    }
                    _logger.LogDebug("Extracted {SchemaCount} schemas from {ServiceName}", schemaCount, service.Name);
                }

                // Extract tags
                if (root.TryGetProperty("tags", out var tags))
                {
                    foreach (var tag in tags.EnumerateArray())
                    {
                        aggregatedTags.Add(tag.Clone());
                    }
                }
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP error fetching OpenAPI document from {ServiceName} at {Url}. Service may not be running.", 
                    service.Name, service.OpenApiUrl);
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

        _logger.LogInformation("Aggregated {PathCount} paths and {SchemaCount} schemas from {ServiceCount} services", 
            aggregatedPaths.Count, aggregatedSchemas.Count, services.Count);

        // Build the aggregated document
        var aggregatedDoc = BuildAggregatedDocument(baseUrl, aggregatedPaths, aggregatedSchemas, aggregatedTags);

        // Cache for 5 minutes
        _cache.Set(cacheKey, aggregatedDoc, TimeSpan.FromMinutes(5));

        return aggregatedDoc;
    }

    private JsonDocument CreateEmptyDocument(string baseUrl)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("openapi", "3.0.1");
            
            writer.WriteStartObject("info");
            writer.WriteString("title", "InboxHero API Gateway");
            writer.WriteString("version", "v1");
            writer.WriteString("description", "No backend services discovered. Make sure services are running and accessible.");
            writer.WriteEndObject();
            
            writer.WriteStartArray("servers");
            writer.WriteStartObject();
            writer.WriteString("url", baseUrl);
            writer.WriteEndObject();
            writer.WriteEndArray();
            
            writer.WriteStartObject("paths");
            writer.WriteEndObject();
            
            writer.WriteEndObject();
        }
        
        stream.Position = 0;
        return JsonDocument.Parse(stream);
    }

    /// <summary>
    /// Discovers services from YARP configuration
    /// Convention: Routes ending with '-route' map to clusters, OpenAPI at /openapi/v1.json
    /// </summary>
    private async Task<List<ServiceInfo>> DiscoverServicesAsync()
    {
        var config = _proxyConfig.GetConfig();
        var services = new List<ServiceInfo>();
        var processedClusters = new HashSet<string>();

        foreach (var route in config.Routes)
        {
            // Skip OpenAPI-specific routes
            if (route.RouteId.EndsWith("-openapi", StringComparison.OrdinalIgnoreCase))
                continue;

            // Only process API routes (convention: routes ending with '-route')
            if (!route.RouteId.EndsWith("-route", StringComparison.OrdinalIgnoreCase))
                continue;

            var clusterId = route.ClusterId;
            if (string.IsNullOrEmpty(clusterId) || processedClusters.Contains(clusterId))
                continue;

            var cluster = config.Clusters.FirstOrDefault(c => c.ClusterId == clusterId);
            if (cluster == null)
                continue;

            var destination = cluster.Destinations?.Values.FirstOrDefault();
            if (destination?.Address == null)
                continue;

            // Extract path prefix from route match (e.g., "/contacts")
            var routePrefix = ExtractPathPrefix(route.Match.Path);
            if (string.IsNullOrEmpty(routePrefix))
                continue;

            // Derive service name from cluster ID (e.g., "contacts-cluster" -> "Contacts")
            var serviceName = DeriveServiceName(clusterId);

            // The PathPrefix for aggregation should match the gateway route
            // e.g., "/contacts" (what clients call) 
            var pathPrefix = routePrefix;

            services.Add(new ServiceInfo
            {
                Name = serviceName,
                ClusterId = clusterId,
                BaseAddress = destination.Address.TrimEnd('/'),
                OpenApiUrl = $"{destination.Address.TrimEnd('/')}/openapi/v1.json",
                PathPrefix = pathPrefix
            });

            processedClusters.Add(clusterId);

            _logger.LogInformation("Discovered service: {ServiceName} at {BaseAddress} with prefix {PathPrefix}", 
                serviceName, destination.Address, pathPrefix);
        }

        return services;
    }

    /// <summary>
    /// Extracts the path prefix from a route pattern
    /// Example: "/api/contacts/{**catch-all}" -> "/api/contacts"
    /// </summary>
    private string ExtractPathPrefix(string? routePath)
    {
        if (string.IsNullOrEmpty(routePath))
            return string.Empty;

        // Remove catch-all pattern
        var prefix = routePath.Replace("/{**catch-all}", "")
                             .Replace("/{*catch-all}", "")
                             .Replace("/**", "")
                             .TrimEnd('/');

        return prefix;
    }

    /// <summary>
    /// Derives a friendly service name from cluster ID
    /// Example: "contacts-cluster" -> "Contacts"
    /// </summary>
    private string DeriveServiceName(string clusterId)
    {
        var name = clusterId
            .Replace("-cluster", "", StringComparison.OrdinalIgnoreCase)
            .Replace("_", " ")
            .Replace("-", " ");

        // Capitalize first letter of each word
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join("", words.Select(w => 
            char.ToUpperInvariant(w[0]) + w.Substring(1).ToLowerInvariant()));
    }

    private JsonDocument BuildAggregatedDocument(
        string baseUrl,
        Dictionary<string, JsonElement> paths,
        Dictionary<string, JsonElement> schemas,
        List<JsonElement> tags)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();

            // OpenAPI version
            writer.WriteString("openapi", "3.0.1");

            // Info
            writer.WriteStartObject("info");
            writer.WriteString("title", "InboxHero API Gateway");
            writer.WriteString("version", "v1");
            writer.WriteString("description", "Unified API gateway aggregating all InboxHero microservices");
            writer.WriteEndObject();

            // Servers
            writer.WriteStartArray("servers");
            writer.WriteStartObject();
            writer.WriteString("url", baseUrl);
            writer.WriteEndObject();
            writer.WriteEndArray();

            // Paths
            writer.WriteStartObject("paths");
            foreach (var path in paths)
            {
                writer.WritePropertyName(path.Key);
                path.Value.WriteTo(writer);
            }
            writer.WriteEndObject();

            // Components
            writer.WriteStartObject("components");
            writer.WriteStartObject("schemas");
            foreach (var schema in schemas)
            {
                writer.WritePropertyName(schema.Key);
                schema.Value.WriteTo(writer);
            }
            writer.WriteEndObject();
            writer.WriteEndObject();

            // Tags
            if (tags.Count > 0)
            {
                writer.WriteStartArray("tags");
                foreach (var tag in tags)
                {
                    tag.WriteTo(writer);
                }
                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }

        stream.Position = 0;
        return JsonDocument.Parse(stream);
    }

    private record ServiceInfo
    {
        public required string Name { get; init; }
        public required string ClusterId { get; init; }
        public required string BaseAddress { get; init; }
        public required string OpenApiUrl { get; init; }
        public required string PathPrefix { get; init; }
    }
}
