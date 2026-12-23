namespace InboxHero.AppHost.Topology;

public static class ServicePorts
{
    public const int AzureFunctionsHttp = 7071;
    public const int WebHttp = 4200;
    public const int WebTargetHttp = 4201;
    public const int EventCatalogHttp = 3000;

    public static ServicePortPair ApiGateway { get; } = new(5000, 5001);
    public static ServicePortPair ContactManagement { get; } = new(5100, 5101);
    public static ServicePortPair Segmentation { get; } = new(5102, 5103);
    public static ServicePortPair EmailTemplate { get; } = new(5104, 5105);
    public static ServicePortPair Analytics { get; } = new(5106, 5107);
    public static ServicePortPair Campaign { get; } = new(5108, 5109);
    public static ServicePortPair EmailSending { get; } = new(5110, 5111);
    public static ServicePortPair EngagementProjection { get; } = new(5112, 5113);
    public static ServicePortPair TenantManagement { get; } = new(5114, 5115);
    public static ServicePortPair TemplateCatalog { get; } = new(5116, 5117);
    public static ServicePortPair Journey { get; } = new(5118, 5119);
}
