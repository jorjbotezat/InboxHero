namespace InboxHero.AppHost.Topology;

public static class FrontendBuilderExtensions
{
    public static FrontendResources AddFrontendAndDocs(
        this IDistributedApplicationBuilder builder,
        IResourceBuilder<DotnetProjectResource> apiGateway)
    {
        var web = builder.AddJavaScriptApp(ResourceNames.Web, "../../Web/InboxHero.Web", "start:aspire")
            .WithDisplayOrderSafe(100)
            .WithServiceAndWait(apiGateway)
            .WithHttpEndpoint(port: ServicePorts.WebHttp, targetPort: ServicePorts.WebTargetHttp)
            .WithExternalHttpEndpoints()
            .PublishAsDockerFile();

        var eventCatalog = builder.AddJavaScriptApp(ResourceNames.EventCatalog, "../../../docs/eventcatalog", "dev")
            .WithHttpEndpoint(port: ServicePorts.EventCatalogHttp, env: "PORT")
            .WithUrlForEndpoint("http", url =>
            {
                url.DisplayText = "EventCatalog";
                url.Url = "/InboxHero";
            })
            .WithExternalHttpEndpoints()
            .WithExplicitStart()
            .WithIconName("BookOpen", IconVariant.Filled);

        return new FrontendResources(web, eventCatalog);
    }
}
