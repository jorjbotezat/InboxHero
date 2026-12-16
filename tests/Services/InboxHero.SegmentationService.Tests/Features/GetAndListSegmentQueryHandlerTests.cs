namespace InboxHero.SegmentationService.Tests.Features;

public sealed class GetAndListSegmentQueryHandlerTests : IDisposable
{
    private readonly SegmentationServiceDbContext _dbContext;

    public GetAndListSegmentQueryHandlerTests()
    {
        var options = new DbContextOptionsBuilder<SegmentationServiceDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _dbContext = new SegmentationServiceDbContext(options);
    }

    public void Dispose() => _dbContext.Dispose();

    [Fact]
    public async Task GetSegmentHandle_WhenSegmentExistsForTenant_ReturnsSegmentWithoutTracking()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var segment = new Segment(tenantId, "VIP Users", new Criteria("email", "@vip.com", CriteriaOperation.Contains));
        _dbContext.Segments.Add(segment);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        _dbContext.ChangeTracker.Clear();

        var handler = new GetSegmentQueryHandler(_dbContext);

        // Act
        var result = await handler.Handle(new GetSegmentQuery(tenantId, segment.Id), TestContext.Current.CancellationToken);

        // Assert
        result.Id.Should().Be(segment.Id);
        result.TenantId.Should().Be(tenantId);
        result.Name.Should().Be("VIP Users");
        _dbContext.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task GetSegmentHandle_WhenSegmentBelongsToAnotherTenant_ThrowsNotFoundException()
    {
        // Arrange
        var ownerTenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var segment = new Segment(ownerTenantId, "Private Segment", new Criteria("email", "@acme.com", CriteriaOperation.Contains));
        _dbContext.Segments.Add(segment);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new GetSegmentQueryHandler(_dbContext);

        // Act
        var act = () => handler.Handle(new GetSegmentQuery(otherTenantId, segment.Id), TestContext.Current.CancellationToken);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task ListSegmentsHandle_ReturnsOnlyTenantSegmentsWithoutTracking()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        _dbContext.Segments.AddRange(
            new Segment(tenantId, "Segment A", new Criteria("email", "@a.com", CriteriaOperation.Contains)),
            new Segment(tenantId, "Segment B", new Criteria("email", "@b.com", CriteriaOperation.Contains)),
            new Segment(otherTenantId, "Other Segment", new Criteria("email", "@other.com", CriteriaOperation.Contains)));
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        _dbContext.ChangeTracker.Clear();

        var handler = new ListSegmentQueryHandler(_dbContext);

        // Act
        var result = await handler.Handle(new ListSegmentQuery(tenantId, Page: 1, PageSize: 10), TestContext.Current.CancellationToken);

        // Assert
        result.TotalCount.Should().Be(2);
        result.Items.Should().HaveCount(2);
        result.Items.Should().OnlyContain(s => s.TenantId == tenantId);
        _dbContext.ChangeTracker.Entries().Should().BeEmpty();
    }
}
