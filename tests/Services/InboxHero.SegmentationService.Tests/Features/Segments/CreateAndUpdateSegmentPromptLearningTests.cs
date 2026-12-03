namespace InboxHero.SegmentationService.Tests.Features.Segments;

public sealed class CreateAndUpdateSegmentPromptLearningTests
{
    [Fact]
    public async Task CreateHandle_WithSourcePrompt_LearnsConfirmedPromptAfterSave()
    {
        await using var dbContext = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var criteria = new Criteria("company", "Acme", CriteriaOperation.Equals);

        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.GetContactCountAsync(Arg.Any<Segment>(), Arg.Any<CancellationToken>()).Returns(15L);

        var memoryService = Substitute.For<ISegmentPromptMemoryService>();
        var handler = new CreateSegmentCommandHandler(dbContext, searchService, memoryService);

        var segment = await handler.Handle(
            new CreateSegmentCommand(tenantId, "Acme Segment", criteria, "Contacts at Acme"),
            TestContext.Current.CancellationToken);

        segment.ContactCount.Should().Be(15L);
        await memoryService.Received(1).LearnConfirmedPromptAsync(
            tenantId,
            "Contacts at Acme",
            criteria,
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task CreateHandle_WithoutSourcePrompt_DoesNotCallLearnConfirmedPrompt(string? sourcePrompt)
    {
        await using var dbContext = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var criteria = new Criteria("company", "Acme", CriteriaOperation.Equals);

        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.GetContactCountAsync(Arg.Any<Segment>(), Arg.Any<CancellationToken>()).Returns(7L);

        var memoryService = Substitute.For<ISegmentPromptMemoryService>();
        var handler = new CreateSegmentCommandHandler(dbContext, searchService, memoryService);

        await handler.Handle(
            new CreateSegmentCommand(tenantId, "Acme Segment", criteria, sourcePrompt),
            TestContext.Current.CancellationToken);

        await memoryService.DidNotReceiveWithAnyArgs().LearnConfirmedPromptAsync(Guid.Empty, default!, default!, CancellationToken.None);
    }

    [Fact]
    public async Task UpdateHandle_WithSourcePrompt_LearnsConfirmedPromptAfterSave()
    {
        await using var dbContext = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var existing = new Segment(tenantId, "Old", new Criteria("email", "@old.com", CriteriaOperation.Contains));
        dbContext.Segments.Add(existing);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var updatedCriteria = new Criteria("company", "Globex", CriteriaOperation.Equals);
        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.GetContactCountAsync(Arg.Any<Segment>(), Arg.Any<CancellationToken>()).Returns(23L);

        var memoryService = Substitute.For<ISegmentPromptMemoryService>();
        var handler = new UpdateSegmentCommandHandler(dbContext, searchService, memoryService);

        var updated = await handler.Handle(
            new UpdateSegmentCommand(tenantId, existing.Id, "Globex", updatedCriteria, "Contacts working at Globex"),
            TestContext.Current.CancellationToken);

        updated.Name.Should().Be("Globex");
        updated.ContactCount.Should().Be(23L);
        await memoryService.Received(1).LearnConfirmedPromptAsync(
            tenantId,
            "Contacts working at Globex",
            updatedCriteria,
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task UpdateHandle_WithoutSourcePrompt_DoesNotCallLearnConfirmedPrompt(string? sourcePrompt)
    {
        await using var dbContext = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var existing = new Segment(tenantId, "Old", new Criteria("email", "@old.com", CriteriaOperation.Contains));
        dbContext.Segments.Add(existing);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var updatedCriteria = new Criteria("company", "Globex", CriteriaOperation.Equals);
        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.GetContactCountAsync(Arg.Any<Segment>(), Arg.Any<CancellationToken>()).Returns(10L);

        var memoryService = Substitute.For<ISegmentPromptMemoryService>();
        var handler = new UpdateSegmentCommandHandler(dbContext, searchService, memoryService);

        await handler.Handle(
            new UpdateSegmentCommand(tenantId, existing.Id, "Globex", updatedCriteria, sourcePrompt),
            TestContext.Current.CancellationToken);

        await memoryService.DidNotReceiveWithAnyArgs().LearnConfirmedPromptAsync(Guid.Empty, default!, default!, CancellationToken.None);
    }

    [Fact]
    public async Task UpdateEndpointHandleAsync_PassesSourcePromptToSender()
    {
        var tenantId = Guid.NewGuid();
        var segmentId = Guid.NewGuid();
        var criteria = new Criteria("company", "Globex", CriteriaOperation.Equals);
        var expected = new Segment(tenantId, "Globex", criteria);

        var sender = Substitute.For<ISender>();
        sender.Send(
                Arg.Is<UpdateSegmentCommand>(c =>
                    c.TenantId == tenantId
                    && c.SegmentId == segmentId
                    && c.Name == "Globex"
                    && c.SourcePrompt == "Contacts at Globex"),
                Arg.Any<CancellationToken>())
            .Returns(expected);

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        var result = await UpdateSegmentEndpoint.HandleAsync(
            segmentId,
            new UpdateSegmentRequest("Globex", criteria, "Contacts at Globex"),
            sender,
            tenantContext,
            TestContext.Current.CancellationToken);

        result.StatusCode.Should().Be(StatusCodes.Status200OK);
        result.Value.Should().BeSameAs(expected);
    }

    private static SegmentationServiceDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SegmentationServiceDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new SegmentationServiceDbContext(options);
    }
}
