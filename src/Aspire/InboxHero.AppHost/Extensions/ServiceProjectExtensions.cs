namespace InboxHero.AppHost.Extensions;

public static class ServiceProjectExtensions
{
    public static IResourceBuilder<DotnetProjectResource> AddInboxHeroService(
        this IDistributedApplicationBuilder builder,
        string resourceName,
        string projectName,
        ServicePortPair ports,
        int displayOrder,
        string? iconName = null)
    {
        var project = builder
            .AddDotnetProject(resourceName, $"../../Services/{projectName}/{projectName}.csproj")
            .WithDisplayOrderSafe(displayOrder)
            .WithHttpAndHttpsPorts(ports.Http, ports.Https);

        return string.IsNullOrWhiteSpace(iconName)
            ? project
            : project.WithIconName(iconName, IconVariant.Filled);
    }
}
