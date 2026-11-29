using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Text;
using Akka.Actor;
using Akka.DependencyInjection;
using Azure;
using Azure.Data.Tables;
using FluentAssertions;
using InboxHero.ContactManagement.Domain.ContactAggregate;
using InboxHero.ContactManagementApi.Domain.ContactSchemaAggregate;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;
using InboxHero.ContactManagementApi.Features.Contacts.Import.ResolveConflicts;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;
using InboxHero.ContactManagementApi.Features.Contacts.Import.StreamProgress;
using InboxHero.ContactManagementApi.Infrastructure.DbContexts;
using InboxHero.ContactManagementApi.Infrastructure.Import;
using InboxHero.ContactManagementApi.Infrastructure.Import.Actors;
using InboxHero.ContactManagementApi.Infrastructure.Import.Actors.Messages;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;
using InboxHero.Shared.Aspire;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Ef;
using InboxHero.Shared.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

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
            .Returns(Task.FromResult(Substitute.For<Response<Azure.Data.Tables.Models.TableItem>>()));

        stagingTable
            .CreateIfNotExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Substitute.For<Response<Azure.Data.Tables.Models.TableItem>>()));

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

                IReadOnlyList<Response> emptyResponses = Array.Empty<Response>();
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
        await db.SaveChangesAsync();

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

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csvBuilder.ToString()));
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

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csvBuilder.ToString()));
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

        var savedSchema = await db.ContactSchemas.FirstOrDefaultAsync(s => s.TenantId == tenantId);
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
        await using var validStream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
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
        await using var dupStream = new MemoryStream(Encoding.UTF8.GetBytes("Email,email\na@b.com,c@d.com\n"));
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

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Email,IgnoredColumn\n  grace@example.com , skip-me \n"));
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
        await db.SaveChangesAsync();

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

        var outcome = await processor.ProcessRowAsync(tenantId, row, DuplicateHandlingMode.AskPerContact, schema);

        outcome.Outcome.Should().Be(RowOutcome.Created);

        var contact = await db.Contacts.FirstOrDefaultAsync(c => c.TenantId == tenantId);
        contact.Should().NotBeNull();
        contact.Email.Value.Should().Be("ada@example.com");
        contact.FirstName.Should().Be("Ada");
        contact.CustomFields["tier"].Should().Be("VIP");

        var outboxMessages = await db.Set<OutboxMessage>().ToListAsync();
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
        await db.SaveChangesAsync();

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

        var outcome = await processor.ProcessRowAsync(tenantId, row, DuplicateHandlingMode.AskPerContact, schema: null);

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
        await db.SaveChangesAsync();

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

        var mergeOutcome = await processor.ProcessRowAsync(tenantId, mergeRow, DuplicateHandlingMode.MergeAll, schema: null);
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

        var replaceOutcome = await processor.ProcessRowAsync(tenantId, replaceRow, DuplicateHandlingMode.ReplaceAll, schema: null);
        replaceOutcome.Outcome.Should().Be(RowOutcome.Updated);
        existing.FirstName.Should().Be("Rear Admiral Grace");
        existing.Company.Should().Be("COBOL");

        var skipOutcome = await processor.ProcessRowAsync(tenantId, replaceRow, DuplicateHandlingMode.SkipAll, schema: null);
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
        await db.SaveChangesAsync();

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

        var outbox = await db.Set<OutboxMessage>().ToListAsync();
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
        });

        await Task.Delay(50);

        broadcaster.Publish(new CsvImportProgressResponse(
            jobId, tenantId, CsvImportJobStatus.Processing, 2, 1, 1, 0, 0, 0, 0, DateTimeOffset.UtcNow));
        broadcaster.Publish(new CsvImportProgressResponse(
            jobId, tenantId, CsvImportJobStatus.Completed, 2, 2, 2, 0, 0, 0, 0, DateTimeOffset.UtcNow));

        await subscriberTask.WaitAsync(TimeSpan.FromSeconds(5));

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

            await Task.Delay(50);
        }

        var finalJob = jobs[(jobPk, jobRk)];
        finalJob.Status.Should().Be(CsvImportJobStatus.AwaitingConflictResolution);
        finalJob.ProcessedRows.Should().Be(3);
        finalJob.CreatedCount.Should().Be(2);
        finalJob.ConflictCount.Should().Be(1);
        staging.Values.Should().ContainSingle(r => r.Status == CsvImportStagingStatus.Conflict && r.RowNumber == 3);

        await using var verifyScope = sp.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ContactManagementDbContext>();
        var createdContacts = await verifyDb.Contacts.Where(c => c.TenantId == tenantId).ToListAsync();
        createdContacts.Select(c => c.Email.Value).Should().BeEquivalentTo("linus@example.com", "margaret@example.com");

        await actorSystem.Terminate();
    }
}
