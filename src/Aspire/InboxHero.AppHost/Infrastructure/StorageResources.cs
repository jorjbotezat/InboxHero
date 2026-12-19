namespace InboxHero.AppHost.Infrastructure;

public sealed record StorageResources(
    IResourceBuilder<AzureStorageResource> Account,
    IResourceBuilder<AzureBlobStorageResource> TemplateBlobs,
    IResourceBuilder<AzureBlobStorageResource> TemplateCatalogBlobs,
    IResourceBuilder<AzureBlobStorageResource> ExportBlobs,
    IResourceBuilder<AzureTableStorageResource> ImportTables);
