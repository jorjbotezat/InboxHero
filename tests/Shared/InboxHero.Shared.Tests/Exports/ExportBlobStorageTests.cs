namespace InboxHero.Shared.Tests.Exports;

public sealed class ExportBlobStorageTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void BuildBlobPath_FormatsExpectedTenantAreaJobFilePath()
    {
        var container = Substitute.For<BlobContainerClient>();
        var storage = new ExportBlobStorage(container, "contacts", new TestTimeProvider(BaseTime));
        var tenantId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var jobId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

        var path = storage.BuildBlobPath(tenantId, jobId, "contacts.csv");

        path.Should().Be("11111111222233334444555555555555/contacts/aaaaaaaabbbbccccddddeeeeeeeeeeee/contacts.csv");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("../secret.csv")]
    [InlineData("sub/file.csv")]
    [InlineData("sub\\file.csv")]
    public void BuildBlobPath_RejectsInvalidFileNames(string badName)
    {
        var container = Substitute.For<BlobContainerClient>();
        var storage = new ExportBlobStorage(container, "contacts");

        var act = () => storage.BuildBlobPath(Guid.NewGuid(), Guid.NewGuid(), badName);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task UploadFileAsync_CreatesContainerAndSetsContentTypeAndExpiryMetadata()
    {
        var container = Substitute.For<BlobContainerClient>();
        var blobClient = Substitute.For<BlobClient>();
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var storage = new ExportBlobStorage(container, "segments", new TestTimeProvider(BaseTime));
        var expectedPath = storage.BuildBlobPath(tenantId, jobId, "members.csv");

        container.GetBlobClient(expectedPath).Returns(blobClient);
        BlobUploadOptions? capturedOptions = null;
        blobClient.UploadAsync(Arg.Any<Stream>(), Arg.Any<BlobUploadOptions>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                capturedOptions = ci.Arg<BlobUploadOptions>();
                return Task.FromResult(Substitute.For<Response<BlobContentInfo>>());
            });

        using var payload = new MemoryStream(Encoding.UTF8.GetBytes("a,b\r\n1,2\r\n"));
        await storage.UploadFileAsync(tenantId, jobId, "members.csv", "text/csv", payload, cancellationToken: TestContext.Current.CancellationToken);

        await container.Received(1).CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: Arg.Any<CancellationToken>());
        capturedOptions.Should().NotBeNull();
        capturedOptions.HttpHeaders.ContentType.Should().Be("text/csv");
        capturedOptions.Metadata[ExportBlobStorage.ExpiresAtMetadataKey]
            .Should().Be(BaseTime.Add(ExportBlobStorage.DefaultRetention).ToString("O", CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task OpenWriteAsync_CreatesContainerAndOpensWriteStream()
    {
        var container = Substitute.For<BlobContainerClient>();
        var blobClient = Substitute.For<BlobClient>();
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var storage = new ExportBlobStorage(container, "analytics", new TestTimeProvider(BaseTime));
        var expectedPath = storage.BuildBlobPath(tenantId, jobId, "report.xlsx");

        container.GetBlobClient(expectedPath).Returns(blobClient);
        using var backing = new MemoryStream();
        blobClient.OpenWriteAsync(true, Arg.Any<BlobOpenWriteOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Stream>(backing));

        var stream = await storage.OpenWriteAsync(tenantId, jobId, "report.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", cancellationToken: TestContext.Current.CancellationToken);

        stream.Should().BeSameAs(backing);
        await container.Received(1).CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OpenReadAsync_ReturnsNullWhenMissing_AndStreamWhenPresent()
    {
        var container = Substitute.For<BlobContainerClient>();
        var missingBlob = Substitute.For<BlobClient>();
        var existingBlob = Substitute.For<BlobClient>();
        var tenantId = Guid.NewGuid();
        var missingJob = Guid.NewGuid();
        var existingJob = Guid.NewGuid();
        var storage = new ExportBlobStorage(container, "contacts");

        container.GetBlobClient(storage.BuildBlobPath(tenantId, missingJob, "a.csv")).Returns(missingBlob);
        container.GetBlobClient(storage.BuildBlobPath(tenantId, existingJob, "b.csv")).Returns(existingBlob);

        missingBlob.ExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Response.FromValue(false, Substitute.For<Response>())));
        existingBlob.ExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Response.FromValue(true, Substitute.For<Response>())));

        using var expectedStream = new MemoryStream([1, 2, 3]);
        existingBlob.OpenReadAsync(cancellationToken: Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Stream>(expectedStream));

        (await storage.OpenReadAsync(tenantId, missingJob, "a.csv", TestContext.Current.CancellationToken)).Should().BeNull();
        (await storage.OpenReadAsync(tenantId, existingJob, "b.csv", TestContext.Current.CancellationToken)).Should().BeSameAs(expectedStream);
    }

    [Fact]
    public async Task DeleteExpiredBlobsAsync_DeletesOnlyExpiredBlobsInMatchingArea()
    {
        var container = Substitute.For<BlobContainerClient>();
        var storage = new ExportBlobStorage(container, "contacts", new TestTimeProvider(BaseTime));

        container.ExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Response.FromValue(true, Substitute.For<Response>())));

        var expiredContacts = BlobsModelFactory.BlobItem(
            name: "t1/contacts/j1/old.csv",
            metadata: new Dictionary<string, string>
            {
                [ExportBlobStorage.ExpiresAtMetadataKey] = BaseTime.AddMinutes(-1).ToString("O", CultureInfo.InvariantCulture)
            });
        var freshContacts = BlobsModelFactory.BlobItem(
            name: "t1/contacts/j2/new.csv",
            metadata: new Dictionary<string, string>
            {
                [ExportBlobStorage.ExpiresAtMetadataKey] = BaseTime.AddHours(2).ToString("O", CultureInfo.InvariantCulture)
            });
        var expiredOtherArea = BlobsModelFactory.BlobItem(
            name: "t1/analytics/j3/old.xlsx",
            metadata: new Dictionary<string, string>
            {
                [ExportBlobStorage.ExpiresAtMetadataKey] = BaseTime.AddMinutes(-10).ToString("O", CultureInfo.InvariantCulture)
            });

        var page = Page<BlobItem>.FromValues(
            [expiredContacts, freshContacts, expiredOtherArea],
            continuationToken: null,
            Substitute.For<Response>());

        container.GetBlobsAsync(BlobTraits.Metadata, BlobStates.None, null, Arg.Any<CancellationToken>())
            .Returns(AsyncPageable<BlobItem>.FromPages([page]));

        var deleted = await storage.DeleteExpiredBlobsAsync(TestContext.Current.CancellationToken);

        deleted.Should().Be(1);
        await container.Received(1).DeleteBlobIfExistsAsync("t1/contacts/j1/old.csv", cancellationToken: Arg.Any<CancellationToken>());
        await container.DidNotReceive().DeleteBlobIfExistsAsync("t1/contacts/j2/new.csv", cancellationToken: Arg.Any<CancellationToken>());
        await container.DidNotReceive().DeleteBlobIfExistsAsync("t1/analytics/j3/old.xlsx", cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteExpiredBlobsAsync_WithAllAreas_DeletesExpiredBlobsAcrossEveryArea()
    {
        var clock = new TestTimeProvider(BaseTime);
        var container = Substitute.For<BlobContainerClient>();
        container.ExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Response.FromValue(true, Substitute.For<Response>()));

        var storage = new ExportBlobStorage(container, ExportBlobStorage.AllAreas, clock);

        var expiredContacts = BlobsModelFactory.BlobItem(
            name: "t1/contacts/j1/old.csv",
            metadata: new Dictionary<string, string>
            {
                [ExportBlobStorage.ExpiresAtMetadataKey] = BaseTime.AddMinutes(-1).ToString("O", CultureInfo.InvariantCulture)
            });
        var expiredAnalytics = BlobsModelFactory.BlobItem(
            name: "t1/analytics/j2/old.xlsx",
            metadata: new Dictionary<string, string>
            {
                [ExportBlobStorage.ExpiresAtMetadataKey] = BaseTime.AddMinutes(-5).ToString("O", CultureInfo.InvariantCulture)
            });

        var page = Page<BlobItem>.FromValues(
            [expiredContacts, expiredAnalytics],
            continuationToken: null,
            Substitute.For<Response>());

        container.GetBlobsAsync(BlobTraits.Metadata, BlobStates.None, null, Arg.Any<CancellationToken>())
            .Returns(AsyncPageable<BlobItem>.FromPages([page]));

        var deleted = await storage.DeleteExpiredBlobsAsync(TestContext.Current.CancellationToken);

        deleted.Should().Be(2);
        await container.Received(1).DeleteBlobIfExistsAsync("t1/contacts/j1/old.csv", cancellationToken: Arg.Any<CancellationToken>());
        await container.Received(1).DeleteBlobIfExistsAsync("t1/analytics/j2/old.xlsx", cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OpenReadAsync_WithExplicitArea_ReadsFromRequestedArea()
    {
        var container = Substitute.For<BlobContainerClient>();
        var blobClient = Substitute.For<BlobClient>();
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var expectedPath = $"{tenantId:N}/segments/{jobId:N}/vip.csv";

        container.GetBlobClient(expectedPath).Returns(blobClient);
        blobClient.ExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Response.FromValue(true, Substitute.For<Response>()));
        blobClient.OpenReadAsync(cancellationToken: Arg.Any<CancellationToken>())
            .Returns(new MemoryStream([1, 2, 3]));

        var storage = new ExportBlobStorage(container, ExportBlobStorage.AllAreas);

        await using var stream = await storage.OpenReadAsync("segments", tenantId, jobId, "vip.csv", TestContext.Current.CancellationToken);

        stream.Should().NotBeNull();
        container.Received(1).GetBlobClient(expectedPath);
    }
}
