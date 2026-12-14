namespace InboxHero.Shared.Tests.Ef;

public sealed class CosmosQueryExtensionsTests
{
    [Fact]
    public void WithTenantPartitionKey_WhenProviderIsCosmos_AppendsStronglyTypedGuidPartitionKey()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var dummyKey = Convert.ToBase64String(new byte[32]);
        var options = new DbContextOptionsBuilder<TestCosmosDbContext>()
            .UseCosmos("https://localhost:8081", dummyKey, "TestDb")
            .Options;

        using var dbContext = new TestCosmosDbContext(options);

        // Act
        var query = dbContext.Items.WithTenantPartitionKey(dbContext, tenantId);

        // Assert
        var methodCall = query.Expression.Should().BeAssignableTo<MethodCallExpression>().Subject;
        methodCall.Method.Name.Should().Be("WithPartitionKey");

        var partitionKeyArg = methodCall.Arguments[1];
        var evaluatedValue = Expression.Lambda(partitionKeyArg).Compile().DynamicInvoke();
        evaluatedValue.Should().BeOfType<Guid>().And.Be(tenantId);
    }

    [Fact]
    public void WithTenantPartitionKey_WhenProviderIsNotCosmos_ReturnsUnmodifiedQueryable()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var options = new DbContextOptionsBuilder<TestCosmosDbContext>()
            .UseSqlServer("Server=localhost;Database=TestDb")
            .Options;

        using var dbContext = new TestCosmosDbContext(options);

        // Act
        var baseQuery = dbContext.Items.AsNoTracking();
        var partitionedQuery = baseQuery.WithTenantPartitionKey(dbContext, tenantId);

        // Assert
        partitionedQuery.Should().BeSameAs(baseQuery);
    }

    [Fact]
    public void WithTenantPartitionKey_WhenQueryIsNull_ThrowsArgumentNullException()
    {
        // Arrange
        var options = new DbContextOptionsBuilder<TestCosmosDbContext>()
            .UseSqlServer("Server=localhost;Database=TestDb")
            .Options;
        using var dbContext = new TestCosmosDbContext(options);
        IQueryable<TestTenantEntity> nullQuery = null!;

        // Act
        var act = () => nullQuery.WithTenantPartitionKey(dbContext, Guid.NewGuid());

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("query");
    }

    [Fact]
    public void WithTenantPartitionKey_WhenDbContextIsNull_ThrowsArgumentNullException()
    {
        // Arrange
        IQueryable<TestTenantEntity> query = Array.Empty<TestTenantEntity>().AsQueryable();

        // Act
        var act = () => query.WithTenantPartitionKey(null!, Guid.NewGuid());

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("dbContext");
    }

    private sealed class TestTenantEntity(Guid id, Guid tenantId)
    {
        public Guid Id { get; } = id;
        public Guid TenantId { get; } = tenantId;
    }

    private sealed class TestCosmosDbContext(DbContextOptions<TestCosmosDbContext> options) : DbContext(options)
    {
        public DbSet<TestTenantEntity> Items => Set<TestTenantEntity>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TestTenantEntity>(builder =>
            {
                builder.HasKey(x => x.Id);
                builder.Property(x => x.TenantId);
                builder.HasPartitionKey(x => x.TenantId);
            });
        }
    }
}
