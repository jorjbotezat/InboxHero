namespace InboxHero.AppHost.Topology;

public sealed record FrontendResources(
    IResourceBuilder<JavaScriptAppResource> Web,
    IResourceBuilder<JavaScriptAppResource> EventCatalog);
