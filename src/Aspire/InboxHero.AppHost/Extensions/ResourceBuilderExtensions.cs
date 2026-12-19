namespace InboxHero.AppHost.Extensions;

public static class ResourceBuilderExtensions
{
    public const string DefaultGeminiModel = "gemini-3.8-flash";

    public static IResourceBuilder<TResource> WithReferenceAndWait<TResource>(
        this IResourceBuilder<TResource> builder,
        IResourceBuilder<IResourceWithConnectionString> source)
        where TResource : IResourceWithEnvironment, IResourceWithWaitSupport =>
        builder.WithReference(source).WaitFor(source);

    public static IResourceBuilder<TResource> WithServiceAndWait<TResource>(
        this IResourceBuilder<TResource> builder,
        IResourceBuilder<IResourceWithServiceDiscovery> service)
        where TResource : IResourceWithEnvironment, IResourceWithWaitSupport =>
        builder.WithReference(service).WaitFor(service);

    public static IResourceBuilder<TResource> WithHttpAndHttpsPorts<TResource>(
        this IResourceBuilder<TResource> builder,
        int httpPort,
        int httpsPort)
        where TResource : IResourceWithEndpoints =>
        builder
            .WithEndpoint("http", e => e.Port = httpPort)
            .WithEndpoint("https", e => e.Port = httpsPort);

    public static IResourceBuilder<TResource> WithDashboardOrder<TResource>(
        this IResourceBuilder<TResource> builder,
        int displayOrder)
        where TResource : IResource
    {
        // WithDisplayOrder is marked experimental (ASPIRERESOURCETRAITS001) in Aspire.Hosting.
#pragma warning disable ASPIRERESOURCETRAITS001
        return builder.WithDisplayOrder(displayOrder);
#pragma warning restore ASPIRERESOURCETRAITS001
    }

    public static IResourceBuilder<TResource> WithGeminiAi<TResource>(
        this IResourceBuilder<TResource> builder,
        IResourceBuilder<ParameterResource> apiKey,
        string? model)
        where TResource : IResourceWithEnvironment
    {
        var resolvedModel = string.IsNullOrWhiteSpace(model) ? DefaultGeminiModel : model;
        return builder
            .WithEnvironment("Gemini__ApiKey", apiKey)
            .WithEnvironment("Gemini__Model", resolvedModel);
    }

    public static IResourceBuilder<TResource> WithExportStorage<TResource>(
        this IResourceBuilder<TResource> builder,
        IResourceBuilder<AzureBlobStorageResource> exportBlobs)
        where TResource : IResourceWithEnvironment, IResourceWithWaitSupport =>
        builder.WithReferenceAndWait(exportBlobs);

    public static IResourceBuilder<TResource> WithSmtp<TResource, TSmtp>(
        this IResourceBuilder<TResource> builder,
        IResourceBuilder<TSmtp> smtpServer,
        string endpointName = "smtp")
        where TResource : IResourceWithEnvironment, IResourceWithWaitSupport
        where TSmtp : class, IResourceWithEndpoints
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpointName);

        var smtpEndpoint = smtpServer.GetEndpoint(endpointName);
        return builder
            .WithReference(smtpEndpoint)
            .WaitFor(smtpServer)
            .WithEnvironment("Smtp__Host", smtpEndpoint.Property(EndpointProperty.Host))
            .WithEnvironment("Smtp__Port", smtpEndpoint.Property(EndpointProperty.Port));
    }

    public static IResourceBuilder<TResource> WithFrontendCors<TResource, TFrontend>(
        this IResourceBuilder<TResource> builder,
        IResourceBuilder<TFrontend> frontend,
        string endpointName = "http")
        where TResource : IResourceWithEnvironment
        where TFrontend : IResourceWithEndpoints
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpointName);
        return builder.WithEnvironment("Cors__AllowedOrigins", frontend.GetEndpoint(endpointName).BrowserOrigins);
    }

    public static IResourceBuilder<TResource> WithFrontendBaseUrl<TResource, TFrontend>(
        this IResourceBuilder<TResource> builder,
        IResourceBuilder<TFrontend> frontend,
        string endpointName = "http")
        where TResource : IResourceWithEnvironment
        where TFrontend : IResourceWithEndpoints
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpointName);
        return builder.WithEnvironment("TenantManagement__FrontendBaseUrl", frontend.GetEndpoint(endpointName).PrimaryBrowserOrigin);
    }
}
