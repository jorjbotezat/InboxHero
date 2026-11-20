using System.Net.Http;
using System.Net.Security;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using InboxHero.ContactManagementApi.Grpc;
using InboxHero.SegmentationService.Grpc;
using InboxHero.Shared.Aspire;
using InboxHero.TenantManagementService.Grpc;

namespace InboxHero.AppHost.Services;

public static class SeedGrpcClientExtensions
{
    public static IDistributedApplicationBuilder AddSeedGrpcClients<TTenant, TContact, TSegment>(
        this IDistributedApplicationBuilder builder,
        IResourceBuilder<TTenant> tenantResource,
        IResourceBuilder<TContact> contactResource,
        IResourceBuilder<TSegment> segmentResource)
        where TTenant : IResourceWithEndpoints
        where TContact : IResourceWithEndpoints
        where TSegment : IResourceWithEndpoints
    {
        // 1. Initial service discovery configuration using configured endpoint ports (safe before runtime allocation)
        SetServiceEndpointConfig(builder, tenantResource, contactResource, segmentResource);

        // 2. Refresh configuration once endpoints are dynamically allocated at runtime
        builder.Eventing.Subscribe<ResourceEndpointsAllocatedEvent>((@event, ct) =>
        {
            SetServiceEndpointConfig(builder, tenantResource, contactResource, segmentResource);
            return Task.CompletedTask;
        });

        // 3. Enable Aspire Service Discovery in the AppHost DI container and HttpClientFactory
        builder.Services.AddServiceDiscovery();
        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddServiceDiscovery();
        });

        // 4. Register typed gRPC clients using logical Service Discovery URIs (e.g. https://inboxhero-tenantmanagementservice)
        builder.Services.AddGrpcClient<TenantSeedGrpc.TenantSeedGrpcClient>(o =>
        {
            o.Address = new Uri($"https://{ResourceNames.Services.TenantManagementService}");
        })
        .ConfigurePrimaryHttpMessageHandler(CreateDevCertHandler);

        builder.Services.AddGrpcClient<ContactSeedGrpc.ContactSeedGrpcClient>(o =>
        {
            o.Address = new Uri($"https://{ResourceNames.Services.ContactManagementService}");
        })
        .ConfigurePrimaryHttpMessageHandler(CreateDevCertHandler);

        builder.Services.AddGrpcClient<SegmentSeedGrpc.SegmentSeedGrpcClient>(o =>
        {
            o.Address = new Uri($"https://{ResourceNames.Services.SegmentationService}");
        })
        .ConfigurePrimaryHttpMessageHandler(CreateDevCertHandler);

        return builder;
    }

    private static void SetServiceEndpointConfig<TTenant, TContact, TSegment>(
        IDistributedApplicationBuilder builder,
        IResourceBuilder<TTenant> tenantResource,
        IResourceBuilder<TContact> contactResource,
        IResourceBuilder<TSegment> segmentResource)
        where TTenant : IResourceWithEndpoints
        where TContact : IResourceWithEndpoints
        where TSegment : IResourceWithEndpoints
    {
        builder.Configuration[$"services:{ResourceNames.Services.TenantManagementService}:https:0"] = ResolveEndpointUrl(tenantResource, 5115);
        builder.Configuration[$"services:{ResourceNames.Services.ContactManagementService}:https:0"] = ResolveEndpointUrl(contactResource, 5101);
        builder.Configuration[$"services:{ResourceNames.Services.SegmentationService}:https:0"] = ResolveEndpointUrl(segmentResource, 5103);
    }

    private static string ResolveEndpointUrl<TResource>(IResourceBuilder<TResource> resource, int fallbackPort)
        where TResource : IResourceWithEndpoints
    {
        try
        {
            var endpoint = resource.GetEndpoint("https");
            if (endpoint.IsAllocated)
            {
                return endpoint.Url;
            }

            return $"https://localhost:{endpoint.Port}";
        }
        catch
        {
            return $"https://localhost:{fallbackPort}";
        }
    }

    private static HttpMessageHandler CreateDevCertHandler() =>
        new SocketsHttpHandler
        {
            // In local development, bypass certificate validation for localhost
            SslOptions = new SslClientAuthenticationOptions
            {
                RemoteCertificateValidationCallback = delegate { return true; }
            }
        };
}
