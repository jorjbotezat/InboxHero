using System.Collections.Concurrent;
using System.Threading;

namespace InboxHero.CampaignService.Tests.EventHandlers;

public sealed class ContactJourneyTriggerEventHandlerTests
{
    [Fact]
    public async Task Handle_WhenJourneyMatches_CreatesJourneyInstanceForMatchingJourneyOnly()
    {
        await using var database = await SqliteCampaignTestDatabase.CreateAsync();

        var tenantId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var matchingJourney = CreateActiveJourney(tenantId, Guid.NewGuid());
        var nonMatchingJourney = CreateActiveJourney(tenantId, Guid.NewGuid());

        await using (var seedContext = database.CreateDbContext())
        {
            await seedContext.AutomationJourneys.AddRangeAsync(matchingJourney, nonMatchingJourney);
            await seedContext.SaveChangesAsync();
        }

        var grpcClient = new FakeEvaluateContactServiceClient(request =>
            new EvaluateContactResponse { Matches = request.SegmentId == matchingJourney.SegmentId.ToString() });

        await using var context = database.CreateDbContext();
        var handler = new ContactJourneyTriggerEventHandler(
            context,
            grpcClient,
            Substitute.For<ILogger<ContactJourneyTriggerEventHandler>>());

        await handler.Handle(CreateContactCreatedEvent(tenantId, contactId), CancellationToken.None);

        await using var assertContext = database.CreateDbContext();
        var instances = await assertContext.JourneyInstances
            .AsNoTracking()
            .Where(ji => ji.TenantId == tenantId && ji.ContactId == contactId)
            .ToListAsync();

        instances.Should().ContainSingle();
        instances[0].JourneyId.Should().Be(matchingJourney.Id);

        grpcClient.Requests.Should().HaveCount(2);
        grpcClient.Requests.Should().OnlyContain(request =>
            request.ContactId == contactId.ToString() &&
            request.TenantId == tenantId.ToString());
    }

    [Fact]
    public async Task Handle_WhenConcurrentDuplicateInsertOccurs_RemainsIdempotent()
    {
        await using var database = await SqliteCampaignTestDatabase.CreateAsync();

        var tenantId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var journey = CreateActiveJourney(tenantId, Guid.NewGuid());

        await using (var seedContext = database.CreateDbContext())
        {
            await seedContext.AutomationJourneys.AddAsync(journey);
            await seedContext.SaveChangesAsync();
        }

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var callCount = 0;
        var grpcClient = new FakeEvaluateContactServiceClient(async _ =>
        {
            if (Interlocked.Increment(ref callCount) == 2)
            {
                gate.TrySetResult();
            }

            await gate.Task;
            return new EvaluateContactResponse { Matches = true };
        });

        await using var context1 = database.CreateDbContext();
        await using var context2 = database.CreateDbContext();

        var handler1 = new ContactJourneyTriggerEventHandler(
            context1,
            grpcClient,
            Substitute.For<ILogger<ContactJourneyTriggerEventHandler>>());
        var handler2 = new ContactJourneyTriggerEventHandler(
            context2,
            grpcClient,
            Substitute.For<ILogger<ContactJourneyTriggerEventHandler>>());

        var contactEvent = CreateContactUpdatedEvent(tenantId, contactId);

        var act = async () => await Task.WhenAll(
            handler1.Handle(contactEvent, CancellationToken.None),
            handler2.Handle(contactEvent, CancellationToken.None));

        await act.Should().NotThrowAsync();

        await using var assertContext = database.CreateDbContext();
        var instanceCount = await assertContext.JourneyInstances
            .AsNoTracking()
            .CountAsync(ji => ji.TenantId == tenantId && ji.ContactId == contactId && ji.JourneyId == journey.Id);

        instanceCount.Should().Be(1);
    }

    [Fact]
    public async Task JourneyInstance_UniqueConstraintOnJourneyAndContact_IsEnforced()
    {
        await using var database = await SqliteCampaignTestDatabase.CreateAsync();

        var tenantId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var journey = CreateActiveJourney(tenantId, Guid.NewGuid());

        await using var context = database.CreateDbContext();
        await context.AutomationJourneys.AddAsync(journey);

        var first = journey.CreateJourneyInstance(CreateContactCreatedEvent(tenantId, contactId));
        var duplicate = journey.CreateJourneyInstance(CreateContactCreatedEvent(tenantId, contactId));

        await context.JourneyInstances.AddAsync(first);
        await context.SaveChangesAsync();

        await context.JourneyInstances.AddAsync(duplicate);

        var act = async () => await context.SaveChangesAsync();

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    private static AutomationJourney CreateActiveJourney(Guid tenantId, Guid segmentId)
    {
        var journey = new AutomationJourney(
            tenantId,
            name: "Welcome Journey",
            triggerDefinition: new TriggerDefinition(TriggerType.SegmentCriteria, segmentId),
            actions:
            [
                new JourneyAction(
                    stepOrder: 1,
                    type: ActionType.SendEmail,
                    templateId: Guid.NewGuid(),
                    fromName: "InboxHero",
                    fromEmail: "journeys@inboxhero.test",
                    subject: "Welcome")
            ]);

        journey.Activate();

        return journey;
    }

    private static ContactCreatedIntegrationEvent CreateContactCreatedEvent(Guid tenantId, Guid contactId) =>
        new(
            TenantId: tenantId,
            Id: contactId,
            Email: "contact@inboxhero.test",
            FirstName: "Ada",
            LastName: "Lovelace",
            PhoneNumber: null,
            Company: null,
            JobTitle: null,
            CustomFields: [],
            CreatedAt: DateTime.UtcNow,
            LastModifiedAt: DateTime.UtcNow,
            OccurredOnUtc: DateTime.UtcNow);

    private static ContactUpdatedIntegrationEvent CreateContactUpdatedEvent(Guid tenantId, Guid contactId) =>
        new(
            TenantId: tenantId,
            Id: contactId,
            Email: "contact@inboxhero.test",
            FirstName: "Ada",
            LastName: "Lovelace",
            PhoneNumber: null,
            Company: null,
            JobTitle: null,
            CustomFields: [],
            CreatedAt: DateTime.UtcNow,
            LastModifiedAt: DateTime.UtcNow,
            OccurredOnUtc: DateTime.UtcNow);

    private sealed class SqliteCampaignTestDatabase : IAsyncDisposable
    {
        private readonly string _connectionString;
        private readonly SqliteConnection _keepAliveConnection;

        private SqliteCampaignTestDatabase(string connectionString, SqliteConnection keepAliveConnection)
        {
            _connectionString = connectionString;
            _keepAliveConnection = keepAliveConnection;
        }

        public static async Task<SqliteCampaignTestDatabase> CreateAsync()
        {
            var databaseName = $"journey-tests-{Guid.NewGuid():N}";
            var connectionString = $"Data Source=file:{databaseName}?mode=memory&cache=shared";
            var keepAliveConnection = new SqliteConnection(connectionString);
            await keepAliveConnection.OpenAsync();

            await using var context = new CampaignDbContext(CreateOptions(connectionString));
            await context.Database.EnsureCreatedAsync();

            return new SqliteCampaignTestDatabase(connectionString, keepAliveConnection);
        }

        public CampaignDbContext CreateDbContext() => new(CreateOptions(_connectionString));

        public async ValueTask DisposeAsync() => await _keepAliveConnection.DisposeAsync();

        private static DbContextOptions<CampaignDbContext> CreateOptions(string connectionString)
        {
            return new DbContextOptionsBuilder<CampaignDbContext>()
                .UseSqlite(connectionString)
                .Options;
        }
    }

    private sealed class FakeEvaluateContactServiceClient(
        Func<EvaluateContactRequest, Task<EvaluateContactResponse>> handler)
        : EvaluateContactService.EvaluateContactServiceClient
    {
        private readonly Func<EvaluateContactRequest, Task<EvaluateContactResponse>> _handler = handler;

        public FakeEvaluateContactServiceClient(Func<EvaluateContactRequest, EvaluateContactResponse> handler)
            : this(request => Task.FromResult(handler(request)))
        {
        }

        public ConcurrentQueue<EvaluateContactRequest> Requests { get; } = new();

        public override AsyncUnaryCall<EvaluateContactResponse> EvaluateContactAsync(
            EvaluateContactRequest request,
            Metadata headers = default!,
            DateTime? deadline = null,
            CancellationToken cancellationToken = default)
        {
            Requests.Enqueue(request);
            var responseTask = _handler(request);

            return new AsyncUnaryCall<EvaluateContactResponse>(
                responseTask,
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => new Metadata(),
                () => { });
        }
    }
}
