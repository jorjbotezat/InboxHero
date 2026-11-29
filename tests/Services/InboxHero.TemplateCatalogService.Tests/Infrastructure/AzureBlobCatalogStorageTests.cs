using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

using FluentAssertions;

using InboxHero.TemplateCatalogService.Infrastructure.Storage;

using Microsoft.Extensions.Logging;

using NSubstitute;

using Xunit;

namespace InboxHero.TemplateCatalogService.Tests.Infrastructure;

public sealed class AzureBlobCatalogStorageTests
{
    private readonly BlobContainerClient _containerClient = Substitute.For<BlobContainerClient>();
    private readonly AzureBlobCatalogStorage _sut;

    public AzureBlobCatalogStorageTests()
    {
        var serviceClient = Substitute.For<BlobServiceClient>();
        serviceClient.GetBlobContainerClient("template-catalog").Returns(_containerClient);
        _sut = new AzureBlobCatalogStorage(serviceClient, Substitute.For<ILogger<AzureBlobCatalogStorage>>());
    }

    [Fact]
    public async Task SaveAndGetHtml_AndDesignJson_DelegateToBlobHelper()
    {
        var templateId = Guid.NewGuid();
        var blobClient = Substitute.For<BlobClient>();
        _containerClient.GetBlobClient(Arg.Any<string>()).Returns(blobClient);
        blobClient.ExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Response.FromValue(false, Substitute.For<Response>())));

        var htmlPath = await _sut.SaveHtmlAsync(templateId, "<p>Hi</p>", TestContext.Current.CancellationToken);
        var jsonPath = await _sut.SaveDesignJsonAsync(templateId, "{}", TestContext.Current.CancellationToken);
        var html = await _sut.GetHtmlAsync(templateId, TestContext.Current.CancellationToken);
        var json = await _sut.GetDesignJsonAsync(templateId, TestContext.Current.CancellationToken);

        htmlPath.Should().Contain(templateId.ToString());
        jsonPath.Should().Contain(templateId.ToString());
        html.Should().BeEmpty();
        json.Should().BeNull();
    }

    [Fact]
    public async Task DeleteTemplateFilesAsync_DeletesBlobsUnderPrefix()
    {
        var templateId = Guid.NewGuid();
        var item = BlobsModelFactory.BlobItem(name: $"catalog/{templateId}/template.html");
        var page = Page<BlobItem>.FromValues([item], null, Substitute.For<Response>());
        _containerClient
            .GetBlobsAsync(BlobTraits.None, BlobStates.None, $"catalog/{templateId}/", Arg.Any<CancellationToken>())
            .Returns(AsyncPageable<BlobItem>.FromPages([page]));

        await _sut.DeleteTemplateFilesAsync(templateId, TestContext.Current.CancellationToken);

        await _containerClient.Received(1)
            .DeleteBlobIfExistsAsync($"catalog/{templateId}/template.html", cancellationToken: Arg.Any<CancellationToken>());
    }
}
