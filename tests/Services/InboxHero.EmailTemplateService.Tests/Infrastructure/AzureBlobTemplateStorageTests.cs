using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

using FluentAssertions;

using InboxHero.EmailTemplateService.Infrastructure.Storage;

using Microsoft.Extensions.Logging;

using NSubstitute;

using Xunit;

namespace InboxHero.EmailTemplateService.Tests.Infrastructure;

public sealed class AzureBlobTemplateStorageTests
{
    private readonly BlobContainerClient _containerClient = Substitute.For<BlobContainerClient>();
    private readonly AzureBlobTemplateStorage _sut;

    public AzureBlobTemplateStorageTests()
    {
        var serviceClient = Substitute.For<BlobServiceClient>();
        serviceClient.GetBlobContainerClient("email-templates").Returns(_containerClient);
        _sut = new AzureBlobTemplateStorage(serviceClient, Substitute.For<ILogger<AzureBlobTemplateStorage>>());
    }

    [Fact]
    public async Task SaveAndGetHtml_AndDesignJson_DelegateToBlobHelper()
    {
        var tenantId = Guid.NewGuid();
        var templateId = Guid.NewGuid();
        var blobClient = Substitute.For<BlobClient>();
        _containerClient.GetBlobClient(Arg.Any<string>()).Returns(blobClient);
        blobClient.ExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Response.FromValue(false, Substitute.For<Response>())));

        var htmlPath = await _sut.SaveHtmlAsync(tenantId, templateId, "<p>Hi</p>", TestContext.Current.CancellationToken);
        var jsonPath = await _sut.SaveDesignJsonAsync(tenantId, templateId, "{}", TestContext.Current.CancellationToken);
        var html = await _sut.GetHtmlAsync(tenantId, templateId, TestContext.Current.CancellationToken);
        var json = await _sut.GetDesignJsonAsync(tenantId, templateId, TestContext.Current.CancellationToken);

        htmlPath.Should().Be($"{tenantId}/{templateId}/template.html");
        jsonPath.Should().Be($"{tenantId}/{templateId}/template.json");
        html.Should().BeEmpty();
        json.Should().BeNull();
    }

    [Fact]
    public async Task DeleteTemplateFilesAsync_DeletesBlobsUnderPrefix()
    {
        var tenantId = Guid.NewGuid();
        var templateId = Guid.NewGuid();
        var item = BlobsModelFactory.BlobItem(name: $"{tenantId}/{templateId}/template.html");
        var page = Page<BlobItem>.FromValues([item], null, Substitute.For<Response>());
        _containerClient
            .GetBlobsAsync(BlobTraits.None, BlobStates.None, $"{tenantId}/{templateId}/", Arg.Any<CancellationToken>())
            .Returns(AsyncPageable<BlobItem>.FromPages([page]));

        await _sut.DeleteTemplateFilesAsync(tenantId, templateId, TestContext.Current.CancellationToken);

        await _containerClient.Received(1)
            .DeleteBlobIfExistsAsync($"{tenantId}/{templateId}/template.html", cancellationToken: Arg.Any<CancellationToken>());
    }
}
