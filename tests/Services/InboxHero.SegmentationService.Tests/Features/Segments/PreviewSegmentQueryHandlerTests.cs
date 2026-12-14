namespace InboxHero.SegmentationService.Tests.Features.Segments;

public sealed class PreviewSegmentQueryHandlerTests
{
    [Fact]
    public async Task Handle_ValidQuery_ReturnsContactCountFromSearchService()
    {
        var tenantId = Guid.NewGuid();
        var criteria = new Criteria(
            segmentOperation: SegmentOperation.And,
            subCriteria: [new Criteria("company", "Acme", CriteriaOperation.Equals)]);

        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.GetContactCountAsync(tenantId, criteria, Arg.Any<CancellationToken>())
            .Returns(128L);

        var handler = new PreviewSegmentQueryHandler(searchService);

        var response = await handler.Handle(new PreviewSegmentQuery(tenantId, criteria), TestContext.Current.CancellationToken);

        response.ContactCount.Should().Be(128L);
        await searchService.Received(1).GetContactCountAsync(tenantId, criteria, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EndpointHandleAsync_SendsPreviewSegmentQueryAndReturnsOk()
    {
        var tenantId = Guid.NewGuid();
        var criteria = new Criteria("email", "@inboxhero.io", CriteriaOperation.Contains);

        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Is<PreviewSegmentQuery>(q => q.TenantId == tenantId && q.Criteria == criteria), Arg.Any<CancellationToken>())
            .Returns(new PreviewSegmentResponse(55L));

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        var result = await PreviewSegmentEndpoint.HandleAsync(
            new PreviewSegmentRequest(criteria),
            sender,
            tenantContext,
            TestContext.Current.CancellationToken);

        result.StatusCode.Should().Be(StatusCodes.Status200OK);
        result.Value.Should().Be(new PreviewSegmentResponse(55L));
    }
}
