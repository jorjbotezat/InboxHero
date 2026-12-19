namespace InboxHero.AppHost.Infrastructure;

public sealed record InfrastructureResources(
    DatabaseResources Databases,
    StorageResources Storage,
    MessagingResources Messaging,
    IResourceBuilder<KeycloakResource> Keycloak,
    IResourceBuilder<ParameterResource> KeycloakAdminClientSecret,
    IResourceBuilder<ElasticsearchResource> Elasticsearch,
    IResourceBuilder<RedisResource> Redis,
    IResourceBuilder<AzureAppConfigurationResource> AppConfiguration,
    IResourceBuilder<ContainerResource> Mailpit,
    IResourceBuilder<ParameterResource> GeminiApiKey,
    string GeminiModel);
