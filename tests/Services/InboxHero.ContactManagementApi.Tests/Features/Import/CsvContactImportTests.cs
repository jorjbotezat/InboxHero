namespace InboxHero.ContactManagementApi.Tests.Features.Import;

public sealed class CsvContactImportTests
{
    private static ContactManagementDbContext CreateContactsDbContext(
        string? dbName = null,
        bool withOutboxInterceptor = false)
    {
        var builder = new DbContextOptionsBuilder<ContactManagementDbContext>()
            .UseInMemoryDatabase(dbName ?? $"ContactsDb_{Guid.NewGuid():N}");

        if (withOutboxInterceptor)
        {
            builder.AddInterceptors(new PublishDomainEventInterceptor());
        }

        return new ContactManagementDbContext(builder.Options);
    }

    private static (TableServiceClient ServiceClient,
        ConcurrentDictionary<(string Pk, string Rk), CsvImportJobEntity> Jobs,
        ConcurrentDictionary<(string Pk, string Rk), CsvImportStagingEntity> Staging,
        List<int> BatchSizes) CreateInMemoryTables()
    {
        var jobs = new ConcurrentDictionary<(string Pk, string Rk), CsvImportJobEntity>();
        var staging = new ConcurrentDictionary<(string Pk, string Rk), CsvImportStagingEntity>();
        var batchSizes = new List<int>();
        var batchLock = new object();

        var jobsTable = Substitute.For<TableClient>();
        var stagingTable = Substitute.For<TableClient>();

        jobsTable
            .CreateIfNotExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Substitute.For<Azure.Response<Azure.Data.Tables.Models.TableItem>>()));

        stagingTable
            .CreateIfNotExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Substitute.For<Azure.Response<Azure.Data.Tables.Models.TableItem>>()));

        jobsTable
            .UpsertEntityAsync(
                Arg.Any<CsvImportJobEntity>(),
                Arg.Any<TableUpdateMode>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var entity = callInfo.Arg<CsvImportJobEntity>();
                jobs[(entity.PartitionKey, entity.RowKey)] = entity;
                return Task.FromResult(Substitute.For<Response>());
            });

        jobsTable
            .UpdateEntityAsync(
                Arg.Any<CsvImportJobEntity>(),
                Arg.Any<ETag>(),
                Arg.Any<TableUpdateMode>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var entity = callInfo.Arg<CsvImportJobEntity>();
                jobs[(entity.PartitionKey, entity.RowKey)] = entity;
                return Task.FromResult(Substitute.For<Response>());
            });

        jobsTable
            .GetEntityAsync<CsvImportJobEntity>(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IEnumerable<string>?>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var pk = callInfo.ArgAt<string>(0);
                var rk = callInfo.ArgAt<string>(1);
                if (!jobs.TryGetValue((pk, rk), out var entity))
                {
                    throw new RequestFailedException(404, "Not found");
                }

                return Task.FromResult(Response.FromValue(entity, Substitute.For<Response>()));
            });

        stagingTable
            .UpdateEntityAsync(
                Arg.Any<CsvImportStagingEntity>(),
                Arg.Any<ETag>(),
                Arg.Any<TableUpdateMode>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var entity = callInfo.Arg<CsvImportStagingEntity>();
                staging[(entity.PartitionKey, entity.RowKey)] = entity;
                return Task.FromResult(Substitute.For<Response>());
            });

        stagingTable
            .SubmitTransactionAsync(
                Arg.Any<IEnumerable<TableTransactionAction>>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var actions = callInfo.Arg<IEnumerable<TableTransactionAction>>().ToList();
                lock (batchLock)
                {
                    batchSizes.Add(actions.Count);
                }

                foreach (var action in actions)
                {
                    if (action.ActionType is TableTransactionActionType.UpsertReplace or TableTransactionActionType.UpsertMerge)
                    {
                        var entity = (CsvImportStagingEntity)action.Entity;
                        staging[(entity.PartitionKey, entity.RowKey)] = entity;
                    }
                    else if (action.ActionType == TableTransactionActionType.Delete)
                    {
                        staging.TryRemove((action.Entity.PartitionKey, action.Entity.RowKey), out _);
                    }
                }

                IReadOnlyList<Response> emptyResponses = [];
                return Task.FromResult(Response.FromValue(emptyResponses, Substitute.For<Response>()));
            });

        stagingTable
            .QueryAsync<CsvImportStagingEntity>(
                Arg.Any<Expression<Func<CsvImportStagingEntity, bool>>>(),
                Arg.Any<int?>(),
                Arg.Any<IEnumerable<string>?>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var predicate = callInfo.Arg<Expression<Func<CsvImportStagingEntity, bool>>>().Compile();
                var matches = staging.Values
                    .Where(predicate)
                    .OrderBy(e => e.PartitionKey, StringComparer.Ordinal)
                    .ThenBy(e => e.RowKey, StringComparer.Ordinal)
                    .ToList();
                return AsyncPageable<CsvImportStagingEntity>.FromPages(
                    [Page<CsvImportStagingEntity>.FromValues(matches, null, Substitute.For<Response>())]);
            });

        var tableServiceClient = Substitute.For<TableServiceClient>();
        tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs).Returns(jobsTable);
        tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging).Returns(stagingTable);

        return (tableServiceClient, jobs, staging, batchSizes);
    }

    [Fact]
    public async Task AnalyzeCsvImportCommandHandler_ParsesHeadersSampleRowsAndProposedMappings()
    {
        await using var db = CreateContactsDbContext();
        var tenantId = Guid.NewGuid();
        var schema = new ContactSchema(
            tenantId,
            [new CustomFieldDefinition("plan_tier", "Plan Tier", ContactFieldType.String)]);
        db.ContactSchemas.Add(schema);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var aiMapper = Substitute.For<ICsvColumnAiMapper>();
        aiMapper
            .ProposeMappingsAsync(
                tenantId,
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<IReadOnlyList<IReadOnlyDictionary<string, string>>>(),
                Arg.Any<ContactSchema?>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var headers = callInfo.ArgAt<IReadOnlyList<string>>(1);
                return Task.FromResult<IReadOnlyList<CsvColumnMappingItem>>(headers
                    .Select(h => new CsvColumnMappingItem(h, null, CsvTargetFieldKind.StandardField, "email", null, 0.99))
                    .ToList());
            });

        var csvBuilder = new StringBuilder();
        csvBuilder.AppendLine("Email,First Name,Plan Tier");
        for (var i = 1; i <= 7; i++)
        {
            csvBuilder.AppendLine($"user{i}@example.com,User{i},Pro");
        }

        await using var stream = new StringStream(csvBuilder.ToString(), Encoding.UTF8);
        var handler = new AnalyzeCsvImportCommandHandler(db, aiMapper);

        var response = await handler.Handle(
            new AnalyzeCsvImportCommand(tenantId, "leads.csv", stream),
            CancellationToken.None);

        response.FileName.Should().Be("leads.csv");
        response.TotalRows.Should().Be(7);
        response.Headers.Should().Equal("Email", "First Name", "Plan Tier");
        response.SampleRows.Should().HaveCount(5);
        response.ProposedMappings.Should().HaveCount(3);
        response.ExistingCustomFields.Should().ContainSingle(f => f.Name == "plan_tier");
    }

    [Fact]
    public async Task StageCsvImportCommandHandler_CreatesMissingCustomFields_StagesBatches_Learns_AndDispatches()
    {
        await using var db = CreateContactsDbContext();
        var tenantId = Guid.NewGuid();
        var (tableServiceClient, jobs, staging, batchSizes) = CreateInMemoryTables();

        var aiMapper = Substitute.For<ICsvColumnAiMapper>();
        var dispatcher = Substitute.For<ICsvImportJobDispatcher>();

        var csvBuilder = new StringBuilder();
        csvBuilder.AppendLine("Email,First Name,Lead Score");
        for (var i = 1; i <= 150; i++)
        {
            csvBuilder.AppendLine($"contact{i}@example.com,First{i},{i * 10}");
        }

        await using var stream = new StringStream(csvBuilder.ToString(), Encoding.UTF8);
        var request = new StageCsvImportRequest(
            DuplicateHandlingMode.AskPerContact,
            [
                new CsvColumnMappingItem("Email", "contact1@example.com", CsvTargetFieldKind.StandardField, "email", null, 1.0),
                new CsvColumnMappingItem("First Name", "First1", CsvTargetFieldKind.StandardField, "firstName", null, 1.0),
                new CsvColumnMappingItem("Lead Score", "10", CsvTargetFieldKind.NewCustomField, "lead_score", ContactFieldType.Number, 0.9)
            ],
            CreateMissingCustomFields: true);

        var handler = new StageCsvImportCommandHandler(db, tableServiceClient, aiMapper, dispatcher);
        var result = await handler.Handle(
            new StageCsvImportCommand(tenantId, "batch.csv", stream, request),
            CancellationToken.None);

        result.TotalRows.Should().Be(150);
        result.Status.Should().Be(CsvImportJobStatus.Staged);

        var savedSchema = await db.ContactSchemas.FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken: TestContext.Current.CancellationToken);
        savedSchema.Should().NotBeNull();
        savedSchema.Fields.Should().ContainSingle(f => f.Name == "lead_score" && f.Type == ContactFieldType.Number);

        staging.Should().HaveCount(150);
        batchSizes.Should().Equal(100, 50);
        jobs.Should().ContainSingle();

        await aiMapper.Received(1).LearnUserMappingsAsync(
            tenantId,
            Arg.Is<IReadOnlyList<CsvColumnMappingItem>>(list => list.Count == 3),
            Arg.Any<CancellationToken>());

        await dispatcher.Received(1).DispatchStartJobAsync(tenantId, result.JobId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnalyzeCsvImportCommandHandler_HandlesRaggedRowsTrimmingAndValidationErrors()
    {
        await using var db = CreateContactsDbContext();
        var tenantId = Guid.NewGuid();
        var aiMapper = Substitute.For<ICsvColumnAiMapper>();
        aiMapper
            .ProposeMappingsAsync(
                tenantId,
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<IReadOnlyList<IReadOnlyDictionary<string, string>>>(),
                Arg.Any<ContactSchema?>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<CsvColumnMappingItem>>([]));

        var handler = new AnalyzeCsvImportCommandHandler(db, aiMapper);

        // Ragged row (missing 3rd column) + surrounding whitespace + blank trailing column header
        const string csv = " Email , First Name , Plan Tier , \n  ada@example.com , Ada \n";
        await using var validStream = new StringStream(csv, Encoding.UTF8);
        var response = await handler.Handle(new AnalyzeCsvImportCommand(tenantId, "ragged.csv", validStream), CancellationToken.None);

        response.TotalRows.Should().Be(1);
        response.Headers.Should().Equal("Email", "First Name", "Plan Tier");
        response.SampleRows[0]["Email"].Should().Be("ada@example.com");
        response.SampleRows[0]["First Name"].Should().Be("Ada");
        response.SampleRows[0]["Plan Tier"].Should().BeEmpty();

        // Empty CSV -> missing header row
        await using var emptyStream = new MemoryStream();
        var emptyAct = () => handler.Handle(new AnalyzeCsvImportCommand(tenantId, "empty.csv", emptyStream), CancellationToken.None);
        await emptyAct.Should().ThrowAsync<InboxHero.Shared.Exceptions.BadRequestException>();

        // Duplicate headers -> rejected
        await using var dupStream = new StringStream("Email,email\na@b.com,c@d.com\n", Encoding.UTF8);
        var dupAct = () => handler.Handle(new AnalyzeCsvImportCommand(tenantId, "dup.csv", dupStream), CancellationToken.None);
        await dupAct.Should().ThrowAsync<InboxHero.Shared.Exceptions.BadRequestException>();
    }

    [Fact]
    public async Task StageCsvImportCommandHandler_IgnoresMissingMappedHeadersAndRejectsEmptyCsv()
    {
        await using var db = CreateContactsDbContext();
        var tenantId = Guid.NewGuid();
        var (tableServiceClient, _, staging, _) = CreateInMemoryTables();
        var aiMapper = Substitute.For<ICsvColumnAiMapper>();
        var dispatcher = Substitute.For<ICsvImportJobDispatcher>();
        var handler = new StageCsvImportCommandHandler(db, tableServiceClient, aiMapper, dispatcher);

        var request = new StageCsvImportRequest(
            DuplicateHandlingMode.SkipAll,
            [
                new CsvColumnMappingItem("Email", null, CsvTargetFieldKind.StandardField, "email", null, 1.0),
                new CsvColumnMappingItem("NonExistentColumn", null, CsvTargetFieldKind.StandardField, "company", null, 0.5),
                new CsvColumnMappingItem("IgnoredColumn", null, CsvTargetFieldKind.Ignore, null, null, 0.1)
            ],
            CreateMissingCustomFields: false);

        await using var stream = new StringStream("Email,IgnoredColumn\n  grace@example.com , skip-me \n", Encoding.UTF8);
        var result = await handler.Handle(new StageCsvImportCommand(tenantId, "missing-col.csv", stream, request), CancellationToken.None);

        result.TotalRows.Should().Be(1);
        staging.Values.Should().ContainSingle(r => r.Email == "grace@example.com" && r.Company == null);

        await using var emptyStream = new MemoryStream();
        var emptyAct = () => handler.Handle(new StageCsvImportCommand(tenantId, "empty.csv", emptyStream, request), CancellationToken.None);
        await emptyAct.Should().ThrowAsync<InboxHero.Shared.Exceptions.BadRequestException>();
    }

    [Fact]
    public async Task CsvImportRowProcessor_CreatesNewContact_AndRecordsOutboxDomainEvent()
    {
        await using var db = CreateContactsDbContext(withOutboxInterceptor: true);
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var schema = new ContactSchema(
            tenantId,
            [new CustomFieldDefinition("tier", "Tier", ContactFieldType.String)]);
        db.ContactSchemas.Add(schema);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var (tableServiceClient, _, _, _) = CreateInMemoryTables();
        var processor = new CsvImportRowProcessor(db, tableServiceClient, NullLogger<CsvImportRowProcessor>.Instance);

        var row = new CsvImportStagingEntity
        {
            PartitionKey = CsvImportEntityKeys.StagingPartitionKey(tenantId, jobId),
            RowKey = CsvImportEntityKeys.StagingRowKey(1),
            TenantId = tenantId,
            JobId = jobId,
            RowNumber = 1,
            Email = "ADA@EXAMPLE.COM",
            FirstName = "Ada",
            LastName = "Lovelace",
            Company = "Analytical Engines",
            CustomFieldsJson = "{\"tier\":\"VIP\"}"
        };

        var outcome = await processor.ProcessRowAsync(tenantId, row, DuplicateHandlingMode.AskPerContact, schema, TestContext.Current.CancellationToken);

        outcome.Outcome.Should().Be(RowOutcome.Created);

        var contact = await db.Contacts.FirstOrDefaultAsync(c => c.TenantId == tenantId, cancellationToken: TestContext.Current.CancellationToken);
        contact.Should().NotBeNull();
        contact.Email.Value.Should().Be("ada@example.com");
        contact.FirstName.Should().Be("Ada");
        contact.CustomFields["tier"].Should().Be("VIP");

        var outboxMessages = await db.Set<OutboxMessage>().ToListAsync(cancellationToken: TestContext.Current.CancellationToken);
        outboxMessages.Should().Contain(m => m.Type.Contains("ContactCreatedDomainEvent"));
    }

    [Fact]
    public async Task CsvImportRowProcessor_AskPerContactDuplicate_MarksConflictWithSnapshot()
    {
        await using var db = CreateContactsDbContext();
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var existing = new Contact(
            tenantId,
            new EmailAddress("ada@example.com"),
            firstName: "Ada",
            lastName: "Existing",
            company: "OldCorp");
        db.Contacts.Add(existing);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var (tableServiceClient, _, staging, _) = CreateInMemoryTables();
        var processor = new CsvImportRowProcessor(db, tableServiceClient, NullLogger<CsvImportRowProcessor>.Instance);

        var row = new CsvImportStagingEntity
        {
            PartitionKey = CsvImportEntityKeys.StagingPartitionKey(tenantId, jobId),
            RowKey = CsvImportEntityKeys.StagingRowKey(1),
            TenantId = tenantId,
            JobId = jobId,
            RowNumber = 1,
            Email = "ada@example.com",
            FirstName = "Ada",
            LastName = "Updated",
            Company = "NewCorp"
        };

        var outcome = await processor.ProcessRowAsync(tenantId, row, DuplicateHandlingMode.AskPerContact, schema: null, cancellationToken: TestContext.Current.CancellationToken);

        outcome.Outcome.Should().Be(RowOutcome.Conflict);
        row.Status.Should().Be(CsvImportStagingStatus.Conflict);
        row.ExistingContactId.Should().Be(existing.Id);
        row.ExistingContactSnapshotJson.Should().Contain("OldCorp");
        staging[(row.PartitionKey, row.RowKey)].Status.Should().Be(CsvImportStagingStatus.Conflict);
    }

    [Fact]
    public async Task CsvImportRowProcessor_MergeAllAndReplaceAll_BehaveAsConfigured()
    {
        await using var db = CreateContactsDbContext();
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var existing = new Contact(
            tenantId,
            new EmailAddress("grace@example.com"),
            firstName: "Grace",
            lastName: null,
            company: "Navy");
        db.Contacts.Add(existing);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var (tableServiceClient, _, _, _) = CreateInMemoryTables();
        var processor = new CsvImportRowProcessor(db, tableServiceClient, NullLogger<CsvImportRowProcessor>.Instance);

        var mergeRow = new CsvImportStagingEntity
        {
            TenantId = tenantId,
            JobId = jobId,
            RowNumber = 1,
            Email = "grace@example.com",
            FirstName = "IncomingFirst",
            LastName = "Hopper",
            Company = "IncomingCompany"
        };

        var mergeOutcome = await processor.ProcessRowAsync(tenantId, mergeRow, DuplicateHandlingMode.MergeAll, schema: null, cancellationToken: TestContext.Current.CancellationToken);
        mergeOutcome.Outcome.Should().Be(RowOutcome.Updated);
        existing.FirstName.Should().Be("Grace");
        existing.LastName.Should().Be("Hopper");
        existing.Company.Should().Be("Navy");

        var replaceRow = new CsvImportStagingEntity
        {
            TenantId = tenantId,
            JobId = jobId,
            RowNumber = 2,
            Email = "grace@example.com",
            FirstName = "Rear Admiral Grace",
            Company = "COBOL"
        };

        var replaceOutcome = await processor.ProcessRowAsync(tenantId, replaceRow, DuplicateHandlingMode.ReplaceAll, schema: null, cancellationToken: TestContext.Current.CancellationToken);
        replaceOutcome.Outcome.Should().Be(RowOutcome.Updated);
        existing.FirstName.Should().Be("Rear Admiral Grace");
        existing.Company.Should().Be("COBOL");

        var skipOutcome = await processor.ProcessRowAsync(tenantId, replaceRow, DuplicateHandlingMode.SkipAll, schema: null, cancellationToken: TestContext.Current.CancellationToken);
        skipOutcome.Outcome.Should().Be(RowOutcome.Skipped);
    }

    [Fact]
    public async Task ResolveCsvImportConflictsCommandHandler_AppliesSkipMergeReplace_AndCompletesJob()
    {
        await using var db = CreateContactsDbContext(withOutboxInterceptor: true);
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var schema = new ContactSchema(
            tenantId,
            [new CustomFieldDefinition("tier", "Tier", ContactFieldType.String)]);
        db.ContactSchemas.Add(schema);

        var contactSkip = new Contact(
            tenantId,
            new EmailAddress("skip@example.com"),
            firstName: "SkipOrig",
            lastName: null,
            company: "OrigCo");
        var contactMerge = new Contact(
            tenantId,
            new EmailAddress("merge@example.com"),
            firstName: "MergeOrig",
            lastName: null,
            company: "KeepCo",
            customFields: new Dictionary<string, string?> { ["tier"] = "Silver" },
            schema: schema);
        var contactReplace = new Contact(
            tenantId,
            new EmailAddress("replace@example.com"),
            firstName: "ReplaceOrig",
            lastName: null,
            company: "OldCo",
            customFields: new Dictionary<string, string?> { ["tier"] = "Bronze" },
            schema: schema);

        db.Contacts.AddRange(contactSkip, contactMerge, contactReplace);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var (tableServiceClient, jobs, staging, _) = CreateInMemoryTables();
        var jobPk = CsvImportEntityKeys.JobPartitionKey(tenantId);
        var jobRk = CsvImportEntityKeys.JobRowKey(jobId);
        var stagingPk = CsvImportEntityKeys.StagingPartitionKey(tenantId, jobId);

        jobs[(jobPk, jobRk)] = new CsvImportJobEntity
        {
            PartitionKey = jobPk,
            RowKey = jobRk,
            TenantId = tenantId,
            JobId = jobId,
            FileName = "conflicts.csv",
            Status = CsvImportJobStatus.AwaitingConflictResolution,
            DuplicateHandlingMode = nameof(DuplicateHandlingMode.AskPerContact),
            TotalRows = 3,
            ProcessedRows = 3,
            ConflictCount = 3
        };

        staging[(stagingPk, CsvImportEntityKeys.StagingRowKey(1))] = new CsvImportStagingEntity
        {
            PartitionKey = stagingPk,
            RowKey = CsvImportEntityKeys.StagingRowKey(1),
            TenantId = tenantId,
            JobId = jobId,
            RowNumber = 1,
            Email = "skip@example.com",
            FirstName = "Changed",
            Status = CsvImportStagingStatus.Conflict
        };
        staging[(stagingPk, CsvImportEntityKeys.StagingRowKey(2))] = new CsvImportStagingEntity
        {
            PartitionKey = stagingPk,
            RowKey = CsvImportEntityKeys.StagingRowKey(2),
            TenantId = tenantId,
            JobId = jobId,
            RowNumber = 2,
            Email = "merge@example.com",
            FirstName = "IgnoredNew",
            LastName = "FilledLast",
            Company = "IgnoredCo",
            CustomFieldsJson = "{\"tier\":\"Gold\"}",
            Status = CsvImportStagingStatus.Conflict
        };
        staging[(stagingPk, CsvImportEntityKeys.StagingRowKey(3))] = new CsvImportStagingEntity
        {
            PartitionKey = stagingPk,
            RowKey = CsvImportEntityKeys.StagingRowKey(3),
            TenantId = tenantId,
            JobId = jobId,
            RowNumber = 3,
            Email = "replace@example.com",
            FirstName = "ReplacedFirst",
            Company = "NewCo",
            CustomFieldsJson = "{\"tier\":\"Platinum\"}",
            Status = CsvImportStagingStatus.Conflict
        };

        var broadcaster = new CsvImportProgressBroadcaster();
        var handler = new ResolveCsvImportConflictsCommandHandler(db, tableServiceClient, broadcaster);

        var response = await handler.Handle(
            new ResolveCsvImportConflictsCommand(
                tenantId,
                jobId,
                [
                    new CsvConflictDecisionItem(1, CsvConflictResolutionAction.Skip),
                    new CsvConflictDecisionItem(2, CsvConflictResolutionAction.Merge),
                    new CsvConflictDecisionItem(3, CsvConflictResolutionAction.Replace)
                ]),
            CancellationToken.None);

        response.Status.Should().Be(CsvImportJobStatus.Completed);
        response.ConflictCount.Should().Be(0);
        response.SkippedCount.Should().Be(1);
        response.UpdatedCount.Should().Be(2);
        staging.Should().BeEmpty();

        contactSkip.FirstName.Should().Be("SkipOrig");
        contactMerge.FirstName.Should().Be("MergeOrig");
        contactMerge.LastName.Should().Be("FilledLast");
        contactMerge.Company.Should().Be("KeepCo");
        contactMerge.CustomFields["tier"].Should().Be("Silver");

        contactReplace.FirstName.Should().Be("ReplacedFirst");
        contactReplace.Company.Should().Be("NewCo");
        contactReplace.CustomFields["tier"].Should().Be("Platinum");

        var outbox = await db.Set<OutboxMessage>().ToListAsync(cancellationToken: TestContext.Current.CancellationToken);
        outbox.Count(m => m.Type.Contains("ContactUpdatedDomainEvent")).Should().Be(2);

        broadcaster.GetLatest(tenantId, jobId)?.Status.Should().Be(CsvImportJobStatus.Completed);
    }

    [Fact]
    public async Task CsvImportProgressBroadcaster_DeliversLiveEventsAndStopsOnCancel()
    {
        var broadcaster = new CsvImportProgressBroadcaster();
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();

        var received = new List<CsvImportProgressResponse>();
        var subscriberTask = Task.Run(async () =>
        {
            await foreach (var item in broadcaster.SubscribeAsync(tenantId, jobId, cts.Token))
            {
                received.Add(item);
                if (received.Count == 2)
                {
                    await cts.CancelAsync();
                }
            }
        }, TestContext.Current.CancellationToken);

        await Task.Delay(50, TestContext.Current.CancellationToken);

        broadcaster.Publish(new CsvImportProgressResponse(
            jobId, tenantId, CsvImportJobStatus.Processing, 2, 1, 1, 0, 0, 0, 0, DateTimeOffset.UtcNow));
        broadcaster.Publish(new CsvImportProgressResponse(
            jobId, tenantId, CsvImportJobStatus.Completed, 2, 2, 2, 0, 0, 0, 0, DateTimeOffset.UtcNow));

        await subscriberTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        received.Should().HaveCount(2);
        received[0].Status.Should().Be(CsvImportJobStatus.Processing);
        received[1].Status.Should().Be(CsvImportJobStatus.Completed);
        broadcaster.GetLatest(tenantId, jobId)?.ProcessedRows.Should().Be(2);
    }

    [Fact]
    public async Task ImportCoordinatorActor_ProcessesStagedRowsThroughWorkerPool_AndCompletesJob()
    {
        var dbName = $"AkkaContactsDb_{Guid.NewGuid():N}";
        var (tableServiceClient, jobs, staging, _) = CreateInMemoryTables();
        var broadcaster = new CsvImportProgressBroadcaster();

        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var jobPk = CsvImportEntityKeys.JobPartitionKey(tenantId);
        var jobRk = CsvImportEntityKeys.JobRowKey(jobId);
        var stagingPk = CsvImportEntityKeys.StagingPartitionKey(tenantId, jobId);

        jobs[(jobPk, jobRk)] = new CsvImportJobEntity
        {
            PartitionKey = jobPk,
            RowKey = jobRk,
            TenantId = tenantId,
            JobId = jobId,
            FileName = "akka.csv",
            Status = CsvImportJobStatus.Staged,
            DuplicateHandlingMode = nameof(DuplicateHandlingMode.AskPerContact),
            TotalRows = 3
        };

        // Include duplicate email inside the same CSV so per-email serialization queue is exercised too.
        staging[(stagingPk, CsvImportEntityKeys.StagingRowKey(1))] = new CsvImportStagingEntity
        {
            PartitionKey = stagingPk,
            RowKey = CsvImportEntityKeys.StagingRowKey(1),
            TenantId = tenantId,
            JobId = jobId,
            RowNumber = 1,
            Email = "linus@example.com",
            FirstName = "Linus",
            Status = CsvImportStagingStatus.Pending
        };
        staging[(stagingPk, CsvImportEntityKeys.StagingRowKey(2))] = new CsvImportStagingEntity
        {
            PartitionKey = stagingPk,
            RowKey = CsvImportEntityKeys.StagingRowKey(2),
            TenantId = tenantId,
            JobId = jobId,
            RowNumber = 2,
            Email = "margaret@example.com",
            FirstName = "Margaret",
            Status = CsvImportStagingStatus.Pending
        };
        staging[(stagingPk, CsvImportEntityKeys.StagingRowKey(3))] = new CsvImportStagingEntity
        {
            PartitionKey = stagingPk,
            RowKey = CsvImportEntityKeys.StagingRowKey(3),
            TenantId = tenantId,
            JobId = jobId,
            RowNumber = 3,
            Email = "linus@example.com",
            FirstName = "Linus Duplicate",
            Status = CsvImportStagingStatus.Pending
        };

        var services = new ServiceCollection();
        services.AddDbContext<ContactManagementDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddSingleton(tableServiceClient);
        services.AddSingleton<ICsvImportProgressBroadcaster>(broadcaster);
        services.AddScoped<ICsvImportRowProcessor, CsvImportRowProcessor>();
        services.AddLogging();

        await using var sp = services.BuildServiceProvider();
        var actorSystemSetup = BootstrapSetup.Create()
            .And(DependencyResolverSetup.Create(sp));
        using var actorSystem = ActorSystem.Create("ContactImportTestSystem", actorSystemSetup);

        var resolver = DependencyResolver.For(actorSystem);
        var coordinator = actorSystem.ActorOf(resolver.Props<ImportCoordinatorActor>(), "import-coordinator");
        coordinator.Tell(new StartCsvImportJobMessage(tenantId, jobId));

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            var latest = broadcaster.GetLatest(tenantId, jobId);
            if (latest is not null &&
                (latest.Status == CsvImportJobStatus.AwaitingConflictResolution ||
                 latest.Status == CsvImportJobStatus.Completed))
            {
                break;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        var finalJob = jobs[(jobPk, jobRk)];
        finalJob.Status.Should().Be(CsvImportJobStatus.AwaitingConflictResolution);
        finalJob.ProcessedRows.Should().Be(3);
        finalJob.CreatedCount.Should().Be(2);
        finalJob.ConflictCount.Should().Be(1);
        staging.Values.Should().ContainSingle(r => r.Status == CsvImportStagingStatus.Conflict && r.RowNumber == 3);

        await using var verifyScope = sp.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ContactManagementDbContext>();
        var createdContacts = await verifyDb.Contacts.Where(c => c.TenantId == tenantId).ToListAsync(cancellationToken: TestContext.Current.CancellationToken);
        createdContacts.Select(c => c.Email.Value).Should().BeEquivalentTo("linus@example.com", "margaret@example.com");

        await actorSystem.Terminate();
    }

    [Fact]
    public async Task CsvImportProgressBroadcaster_WithRedis_SharesSnapshotsAndStreamsAcrossReplicas()
    {
        var redis = CreateInMemoryRedisConnection();
        using var replica1 = new CsvImportProgressBroadcaster(redis);
        using var replica2 = new CsvImportProgressBroadcaster(redis);

        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var enumerator = replica2.SubscribeAsync(tenantId, jobId, cts.Token).GetAsyncEnumerator(cts.Token);

        var progress = new CsvImportProgressResponse(
            jobId, tenantId, CsvImportJobStatus.Processing, 100, 40, 35, 3, 2, 0, 0, DateTimeOffset.UtcNow);
        replica1.Publish(progress);

        replica2.GetLatest(tenantId, jobId).Should().BeEquivalentTo(progress);
        (await enumerator.MoveNextAsync()).Should().BeTrue();
        enumerator.Current.Should().BeEquivalentTo(progress);

        await cts.CancelAsync();
    }

    [Fact]
    public void CsvImportProgressBroadcaster_InMemoryFallback_EvictsExpiredThenOldest_AndHandlesRedisException()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero));
        var redis = Substitute.For<IConnectionMultiplexer>();
        var db = Substitute.For<IDatabase>();
        var subscriber = Substitute.For<ISubscriber>();
        db.StringSet(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<Expiration>(), Arg.Any<ValueCondition>(), Arg.Any<CommandFlags>())
            .Throws(new RedisException("Write failed"));
        db.StringGet(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>())
            .Throws(new RedisException("Read failed"));
        subscriber.Publish(Arg.Any<RedisChannel>(), Arg.Any<RedisValue>(), Arg.Any<CommandFlags>())
            .Throws(new RedisException("Publish failed"));
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(db);
        redis.GetSubscriber(Arg.Any<object?>()).Returns(subscriber);

        using var broadcaster = new CsvImportProgressBroadcaster(
            redis,
            clock,
            retention: TimeSpan.FromMinutes(5),
            maxInMemoryEntries: 2,
            logger: NullLogger<CsvImportProgressBroadcaster>.Instance);

        var tenantId = Guid.NewGuid();
        var job1 = Guid.NewGuid();
        var job2 = Guid.NewGuid();
        var job3 = Guid.NewGuid();

        broadcaster.Publish(new CsvImportProgressResponse(job1, tenantId, CsvImportJobStatus.Processing, 10, 1, 1, 0, 0, 0, 0, clock.GetUtcNow()));
        clock.Advance(TimeSpan.FromMinutes(1));
        broadcaster.Publish(new CsvImportProgressResponse(job2, tenantId, CsvImportJobStatus.Processing, 10, 2, 2, 0, 0, 0, 0, clock.GetUtcNow()));
        broadcaster.Publish(new CsvImportProgressResponse(job3, tenantId, CsvImportJobStatus.Processing, 10, 3, 3, 0, 0, 0, 0, clock.GetUtcNow()));

        broadcaster.GetLatest(tenantId, job1).Should().BeNull();
        broadcaster.GetLatest(tenantId, job2).Should().NotBeNull();
        broadcaster.GetLatest(tenantId, job3).Should().NotBeNull();

        clock.Advance(TimeSpan.FromMinutes(6));
        broadcaster.GetLatest(tenantId, job2).Should().BeNull();
        broadcaster.GetLatest(tenantId, job3).Should().BeNull();
    }

    [Fact]
    public async Task CsvImportJobActor_StreamsMultiplePagesWithEmptyMiddlePageAndBackpressure()
    {
        var dbName = $"AkkaPagedDb_{Guid.NewGuid():N}";
        var (tableServiceClient, jobs, staging, _) = CreateInMemoryTables();
        using var broadcaster = new CsvImportProgressBroadcaster();

        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var jobPk = CsvImportEntityKeys.JobPartitionKey(tenantId);
        var jobRk = CsvImportEntityKeys.JobRowKey(jobId);
        var stagingPk = CsvImportEntityKeys.StagingPartitionKey(tenantId, jobId);

        jobs[(jobPk, jobRk)] = new CsvImportJobEntity
        {
            PartitionKey = jobPk,
            RowKey = jobRk,
            TenantId = tenantId,
            JobId = jobId,
            FileName = "paged.csv",
            Status = CsvImportJobStatus.Staged,
            DuplicateHandlingMode = nameof(DuplicateHandlingMode.SkipAll),
            TotalRows = 310
        };

        var page1Rows = new List<CsvImportStagingEntity>(250);
        var page3Rows = new List<CsvImportStagingEntity>(60);
        for (var i = 1; i <= 310; i++)
        {
            var email = i == 2 ? "user1@example.com" : $"user{i}@example.com";
            var entity = new CsvImportStagingEntity
            {
                PartitionKey = stagingPk,
                RowKey = CsvImportEntityKeys.StagingRowKey(i),
                TenantId = tenantId,
                JobId = jobId,
                RowNumber = i,
                Email = email,
                FirstName = $"First{i}",
                Status = CsvImportStagingStatus.Pending
            };
            staging[(stagingPk, entity.RowKey)] = entity;
            if (i <= 250)
            {
                page1Rows.Add(entity);
            }
            else
            {
                page3Rows.Add(entity);
            }
        }

        var processedCount = 0;
        var processedWhenPage3Fetched = -1;
        var pageYieldCount = 0;

        var stagingTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging);
        stagingTable
            .QueryAsync<CsvImportStagingEntity>(
                Arg.Any<Expression<Func<CsvImportStagingEntity, bool>>>(),
                Arg.Any<int?>(),
                Arg.Any<IEnumerable<string>?>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => new MultiPageAsyncPageable<CsvImportStagingEntity>(
                [page1Rows, [], page3Rows],
                pageIndex =>
                {
                    Interlocked.Increment(ref pageYieldCount);
                    if (pageIndex == 2)
                    {
                        processedWhenPage3Fetched = Volatile.Read(ref processedCount);
                    }
                }));

        var services = new ServiceCollection();
        services.AddDbContext<ContactManagementDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddSingleton(tableServiceClient);
        services.AddSingleton<ICsvImportProgressBroadcaster>(broadcaster);
        services.AddScoped<ICsvImportRowProcessor>(sp => new CountingRowProcessor(
            new CsvImportRowProcessor(
                sp.GetRequiredService<ContactManagementDbContext>(),
                tableServiceClient,
                NullLogger<CsvImportRowProcessor>.Instance),
            () => Interlocked.Increment(ref processedCount)));
        services.AddLogging();

        await using var sp = services.BuildServiceProvider();
        var actorSystemSetup = BootstrapSetup.Create()
            .And(DependencyResolverSetup.Create(sp));
        using var actorSystem = ActorSystem.Create("ContactPagedImportTestSystem", actorSystemSetup);

        var resolver = DependencyResolver.For(actorSystem);
        var coordinator = actorSystem.ActorOf(resolver.Props<ImportCoordinatorActor>(), "import-coordinator");
        coordinator.Tell(new StartCsvImportJobMessage(tenantId, jobId));

        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            var latest = broadcaster.GetLatest(tenantId, jobId);
            if (latest is not null && latest.Status == CsvImportJobStatus.Completed)
            {
                break;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        var finalJob = jobs[(jobPk, jobRk)];
        finalJob.Status.Should().Be(CsvImportJobStatus.Completed);
        finalJob.ProcessedRows.Should().Be(310);
        finalJob.CreatedCount.Should().Be(309);
        finalJob.SkippedCount.Should().Be(1);
        pageYieldCount.Should().Be(3);
        processedWhenPage3Fetched.Should().BeGreaterThanOrEqualTo(200);
        staging.Should().BeEmpty();

        await actorSystem.Terminate();
    }

    [Fact]
    public async Task CsvImportJobActor_EmptyStagingTable_CompletesJobWithoutFailure()
    {
        var dbName = $"AkkaEmptyDb_{Guid.NewGuid():N}";
        var (tableServiceClient, jobs, _, _) = CreateInMemoryTables();
        using var broadcaster = new CsvImportProgressBroadcaster();

        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var jobPk = CsvImportEntityKeys.JobPartitionKey(tenantId);
        var jobRk = CsvImportEntityKeys.JobRowKey(jobId);

        jobs[(jobPk, jobRk)] = new CsvImportJobEntity
        {
            PartitionKey = jobPk,
            RowKey = jobRk,
            TenantId = tenantId,
            JobId = jobId,
            FileName = "empty-staged.csv",
            Status = CsvImportJobStatus.Staged,
            DuplicateHandlingMode = nameof(DuplicateHandlingMode.AskPerContact),
            TotalRows = 0
        };

        var services = new ServiceCollection();
        services.AddDbContext<ContactManagementDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddSingleton(tableServiceClient);
        services.AddSingleton<ICsvImportProgressBroadcaster>(broadcaster);
        services.AddScoped<ICsvImportRowProcessor, CsvImportRowProcessor>();
        services.AddLogging();

        await using var sp = services.BuildServiceProvider();
        var actorSystemSetup = BootstrapSetup.Create()
            .And(DependencyResolverSetup.Create(sp));
        using var actorSystem = ActorSystem.Create("ContactEmptyImportTestSystem", actorSystemSetup);

        var resolver = DependencyResolver.For(actorSystem);
        var coordinator = actorSystem.ActorOf(resolver.Props<ImportCoordinatorActor>(), "import-coordinator");
        coordinator.Tell(new StartCsvImportJobMessage(tenantId, jobId));

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            var latest = broadcaster.GetLatest(tenantId, jobId);
            if (latest is not null && latest.Status == CsvImportJobStatus.Completed)
            {
                break;
            }

            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        jobs[(jobPk, jobRk)].Status.Should().Be(CsvImportJobStatus.Completed);
        jobs[(jobPk, jobRk)].ProcessedRows.Should().Be(0);

        await actorSystem.Terminate();
    }

    [Fact]
    public async Task CsvImportJobActor_WhenStoppedDuringPageFetch_HandlesCancellationCleanly()
    {
        var dbName = $"AkkaCancelDb_{Guid.NewGuid():N}";
        var (tableServiceClient, jobs, _, _) = CreateInMemoryTables();
        using var broadcaster = new CsvImportProgressBroadcaster();

        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var jobPk = CsvImportEntityKeys.JobPartitionKey(tenantId);
        var jobRk = CsvImportEntityKeys.JobRowKey(jobId);

        jobs[(jobPk, jobRk)] = new CsvImportJobEntity
        {
            PartitionKey = jobPk,
            RowKey = jobRk,
            TenantId = tenantId,
            JobId = jobId,
            FileName = "cancel.csv",
            Status = CsvImportJobStatus.Staged,
            DuplicateHandlingMode = nameof(DuplicateHandlingMode.AskPerContact),
            TotalRows = 10
        };

        var fetchStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stagingTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging);
        stagingTable
            .QueryAsync<CsvImportStagingEntity>(
                Arg.Any<Expression<Func<CsvImportStagingEntity, bool>>>(),
                Arg.Any<int?>(),
                Arg.Any<IEnumerable<string>?>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => new CancellableWaitAsyncPageable<CsvImportStagingEntity>(fetchStarted));

        var services = new ServiceCollection();
        services.AddDbContext<ContactManagementDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddSingleton(tableServiceClient);
        services.AddSingleton<ICsvImportProgressBroadcaster>(broadcaster);
        services.AddScoped<ICsvImportRowProcessor, CsvImportRowProcessor>();
        services.AddLogging();

        await using var sp = services.BuildServiceProvider();
        var actorSystemSetup = BootstrapSetup.Create()
            .And(DependencyResolverSetup.Create(sp));
        using var actorSystem = ActorSystem.Create("ContactCancelImportTestSystem", actorSystemSetup);

        var resolver = DependencyResolver.For(actorSystem);
        var jobActor = actorSystem.ActorOf(resolver.Props<CsvImportJobActor>(), "cancel-job");
        jobActor.Tell(new StartCsvImportJobMessage(tenantId, jobId));

        await fetchStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await jobActor.GracefulStop(TimeSpan.FromSeconds(5));

        jobs[(jobPk, jobRk)].Status.Should().Be(CsvImportJobStatus.Processing);
        broadcaster.GetLatest(tenantId, jobId)?.Status.Should().Be(CsvImportJobStatus.Processing);

        await actorSystem.Terminate();
    }

    private sealed class CountingRowProcessor(ICsvImportRowProcessor inner, Action onProcessed) : ICsvImportRowProcessor
    {
        public async Task<StagedRowProcessOutcome> ProcessRowAsync(
            Guid tenantId,
            CsvImportStagingEntity row,
            DuplicateHandlingMode duplicateMode,
            ContactSchema? schema,
            CancellationToken cancellationToken = default)
        {
            var result = await inner.ProcessRowAsync(tenantId, row, duplicateMode, schema, cancellationToken);
            onProcessed();
            return result;
        }
    }

    private sealed class MultiPageAsyncPageable<T>(
        IReadOnlyList<IReadOnlyList<T>> pages,
        Action<int> onBeforePageYield) : AsyncPageable<T>
        where T : notnull
    {
        public override async IAsyncEnumerable<Page<T>> AsPages(
            string? continuationToken = null,
            int? pageSizeHint = null)
        {
            for (var i = 0; i < pages.Count; i++)
            {
                await Task.Yield();
                onBeforePageYield(i);
                var nextToken = i + 1 < pages.Count ? $"page-{i + 1}" : null;
                yield return Page<T>.FromValues(pages[i], nextToken, Substitute.For<Response>());
            }
        }
    }

    private sealed class CancellableWaitAsyncPageable<T>(TaskCompletionSource fetchStarted) : AsyncPageable<T>
        where T : notnull
    {
        public override IAsyncEnumerable<Page<T>> AsPages(string? continuationToken = null, int? pageSizeHint = null) =>
            WaitUntilCanceledAsync();

        private async IAsyncEnumerable<Page<T>> WaitUntilCanceledAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            fetchStarted.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            yield break;
        }
    }

    private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    private static IConnectionMultiplexer CreateInMemoryRedisConnection()
    {
        var kv = new ConcurrentDictionary<string, RedisValue>(StringComparer.Ordinal);
        var handlers = new ConcurrentDictionary<string, Action<RedisChannel, RedisValue>>(StringComparer.Ordinal);
        var db = Substitute.For<IDatabase>();
        db.StringSet(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<Expiration>(), Arg.Any<ValueCondition>(), Arg.Any<CommandFlags>())
            .Returns(c => { kv[c.ArgAt<RedisKey>(0).ToString()] = c.ArgAt<RedisValue>(1); return true; });
        db.StringGet(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>())
            .Returns(c => kv.TryGetValue(c.ArgAt<RedisKey>(0).ToString(), out var v) ? v : RedisValue.Null);

        var sub = Substitute.For<ISubscriber>();
        sub.When(s => s.Subscribe(Arg.Any<RedisChannel>(), Arg.Any<Action<RedisChannel, RedisValue>>(), Arg.Any<CommandFlags>()))
            .Do(c => handlers[c.ArgAt<RedisChannel>(0).ToString()] = c.ArgAt<Action<RedisChannel, RedisValue>>(1));
        sub.When(s => s.Unsubscribe(Arg.Any<RedisChannel>(), Arg.Any<Action<RedisChannel, RedisValue>>(), Arg.Any<CommandFlags>()))
            .Do(c => handlers.TryRemove(c.ArgAt<RedisChannel>(0).ToString(), out _));
        sub.Publish(Arg.Any<RedisChannel>(), Arg.Any<RedisValue>(), Arg.Any<CommandFlags>())
            .Returns(c =>
            {
                var ch = c.ArgAt<RedisChannel>(0);
                if (!handlers.TryGetValue(ch.ToString(), out var h))
                {
                    return 0L;
                }

                h(ch, c.ArgAt<RedisValue>(1));
                return 1L;
            });

        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(db);
        redis.GetSubscriber(Arg.Any<object?>()).Returns(sub);
        return redis;
    }
}
