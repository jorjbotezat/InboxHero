using System.Diagnostics;
using System.Text.Json;
using Elastic.Clients.Elasticsearch;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Azure.Cosmos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using InboxHero.ContactManagement.Domain.ContactAggregate;
using InboxHero.ContactManagementApi.Domain.ContactSchemaAggregate;
using InboxHero.ContactManagementApi.Infrastructure;
using InboxHero.ContactManagementApi.Infrastructure.DbContexts;
using InboxHero.Shared.Aspire;
using InboxHero.Shared.Contracts.Contacts;

namespace InboxHero.ContactManagementApi.Grpc.Services;

/// <summary>
/// Development-only gRPC service for seeding demo custom fields and contacts.
/// </summary>
[AllowAnonymous]
public sealed class ContactSeedGrpcService(
    ContactManagementDbContext dbContext,
    ElasticsearchClient esClient,
    ILogger<ContactSeedGrpcService> logger,
    IHostEnvironment? environment = null,
    CosmosClient? bulkCosmosClient = null,
    bool forceBulkCosmos = false,
    ContactSeedMetrics? metrics = null) : ContactSeedGrpc.ContactSeedGrpcBase
{
    public override async Task<SeedCustomFieldsResponse> SeedCustomFields(
        SeedCustomFieldsRequest request,
        ServerCallContext context)
    {
        EnsureDevelopmentEnvironment();

        if (!Guid.TryParse(request.TenantId, out var tenantId) || tenantId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Valid TenantId is required."));
        }

        logger.LogInformation("Seeding custom fields for tenant {TenantId}...", tenantId);

        try
        {
            var definitions = new List<CustomFieldDefinition>
            {
                new("subscription_tier", "Subscription Tier", ContactFieldType.String, isRequired: false),
                new("country", "Country", ContactFieldType.String, isRequired: false),
                new("lifetime_value", "Lifetime Value", ContactFieldType.Number, isRequired: false),
                new("is_vip", "Is VIP", ContactFieldType.Boolean, isRequired: false),
                new("signup_date", "Signup Date", ContactFieldType.Date, isRequired: false)
            };

            var schema = await dbContext.ContactSchemas
                .FirstOrDefaultAsync(s => s.TenantId == tenantId, context.CancellationToken);

            if (schema is null)
            {
                schema = new ContactSchema(tenantId, definitions);
                schema.ClearDomainEvents();
                dbContext.ContactSchemas.Add(schema);
            }
            else
            {
                schema.ReplaceFields(definitions);
                schema.ClearDomainEvents();
            }

            await dbContext.SaveChangesAsync(context.CancellationToken);

            logger.LogInformation("Custom fields successfully seeded for tenant {TenantId}.", tenantId);

            return new SeedCustomFieldsResponse
            {
                Success = true,
                FieldsCreated = definitions.Count,
                Message = $"Successfully seeded {definitions.Count} custom field definitions."
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to seed custom fields for tenant {TenantId}", tenantId);
            return new SeedCustomFieldsResponse
            {
                Success = false,
                FieldsCreated = 0,
                Message = $"Error seeding custom fields: {ex.Message}"
            };
        }
    }

    public override async Task<SeedContactsResponse> SeedContacts(
        SeedContactsRequest request,
        ServerCallContext context)
    {
        EnsureDevelopmentEnvironment();

        if (!Guid.TryParse(request.TenantId, out var tenantId) || tenantId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Valid TenantId is required."));
        }

        logger.LogInformation("Seeding {Count} contacts for tenant {TenantId}...", request.Contacts.Count, tenantId);

        var state = new SeedExecutionState();
        metrics?.BatchStarted();

        try
        {
            return await RunSeedPipelineAsync(request, tenantId, state, context.CancellationToken);
        }
        catch (Exception ex)
        {
            metrics?.BatchFailed(state.Mode, state.Stage, Stopwatch.GetElapsedTime(state.TotalStart));
            logger.LogError(ex, "Failed to seed contacts for tenant {TenantId}", tenantId);
            return new SeedContactsResponse
            {
                Success = false,
                ContactsCreated = 0,
                Message = $"Error seeding contacts: {ex.Message}"
            };
        }
        finally
        {
            metrics?.BatchCompleted();
        }
    }

    private async Task<SeedContactsResponse> RunSeedPipelineAsync(
        SeedContactsRequest request,
        Guid tenantId,
        SeedExecutionState state,
        CancellationToken cancellationToken)
    {
        var (schema, useBulkCosmos, seenEmails) = await LoadSeedingContextAsync(tenantId, cancellationToken);
        state.Mode = useBulkCosmos ? "cosmos_bulk" : "ef_core";

        var (contactsToInsert, searchDocs, emptyEmailCount, duplicateEmailCount) =
            PrepareContacts(request, tenantId, schema, seenEmails);
        metrics?.ContactsSkipped(emptyEmailCount, duplicateEmailCount);

        if (contactsToInsert.Count == 0)
        {
            return CreateSuccessResponse(0, "No new contacts to insert (all provided emails already exist for this tenant).");
        }

        state.Stage = "cosmos";
        var cosmosDuration = await PersistContactsAsync(contactsToInsert, tenantId, useBulkCosmos, cancellationToken);

        state.Stage = "elasticsearch";
        var (esDuration, failureResponse) = await IndexSearchDocumentsAsync(
            tenantId, searchDocs, contactsToInsert.Count, state, cancellationToken);
        if (failureResponse is not null)
        {
            return failureResponse;
        }

        metrics?.BatchSucceeded(state.Mode, contactsToInsert.Count, cosmosDuration, esDuration, Stopwatch.GetElapsedTime(state.TotalStart));
        logger.LogInformation("Successfully seeded and indexed {Count} contacts for tenant {TenantId}.", contactsToInsert.Count, tenantId);

        return CreateSuccessResponse(
            contactsToInsert.Count,
            $"Successfully seeded {contactsToInsert.Count} contacts in Cosmos DB and Elasticsearch.");
    }

    private async Task<(ContactSchema? Schema, bool UseBulkCosmos, HashSet<string> SeenEmails)> LoadSeedingContextAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var schema = await dbContext.ContactSchemas
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);

        var useBulkCosmos = bulkCosmosClient is not null && (dbContext.Database.IsCosmos() || forceBulkCosmos);
        if (useBulkCosmos)
        {
            return (schema, true, [with(StringComparer.OrdinalIgnoreCase)]);
        }

        var existingEmails = await dbContext.Contacts
            .AsNoTracking()
            .Where(c => c.TenantId == tenantId)
            .Select(c => c.Email)
            .ToListAsync(cancellationToken);

        HashSet<string> seenEmails = [with(StringComparer.OrdinalIgnoreCase), .. existingEmails.Select(e => e.Value)];
        return (schema, false, seenEmails);
    }

    private static (List<Contact> Contacts, List<ContactSearchDocument> SearchDocs, int EmptyEmailCount, int DuplicateEmailCount)
        PrepareContacts(
            SeedContactsRequest request,
            Guid tenantId,
            ContactSchema? schema,
            HashSet<string> seenEmails)
    {
        List<Contact> contactsToInsert = [with(capacity: request.Contacts.Count)];
        List<ContactSearchDocument> searchDocs = [with(capacity: request.Contacts.Count)];
        var emptyEmailCount = 0;
        var duplicateEmailCount = 0;

        foreach (var item in request.Contacts)
        {
            if (string.IsNullOrWhiteSpace(item.Email))
            {
                emptyEmailCount++;
                continue;
            }

            var email = new EmailAddress(item.Email);
            if (!seenEmails.Add(email.Value))
            {
                duplicateEmailCount++;
                continue;
            }

            var customFieldsDict = BuildCustomFieldsDictionary(item.CustomFields);
            var searchFields = schema?.ValidateAndNormalize(customFieldsDict).SearchFields;

            var contact = new Contact(
                tenantId: tenantId,
                email: email,
                firstName: item.FirstName,
                lastName: item.LastName,
                phoneNumber: item.PhoneNumber,
                company: item.Company,
                jobTitle: item.JobTitle,
                customFields: customFieldsDict,
                schema: schema);

            contact.ClearDomainEvents();
            contactsToInsert.Add(contact);
            searchDocs.Add(CreateContactSearchDocument(tenantId, contact, email.Value, searchFields));
        }

        return (contactsToInsert, searchDocs, emptyEmailCount, duplicateEmailCount);
    }

    private static Dictionary<string, string?> BuildCustomFieldsDictionary(IDictionary<string, string> source)
    {
        var dict = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var kvp in source)
        {
            dict[kvp.Key] = kvp.Value;
        }

        return dict;
    }

    private static ContactSearchDocument CreateContactSearchDocument(
        Guid tenantId,
        Contact contact,
        string email,
        ContactCustomFieldsDocument? searchFields) =>
        new()
        {
            TenantId = tenantId,
            Id = contact.Id,
            Email = email,
            FirstName = contact.FirstName,
            LastName = contact.LastName,
            PhoneNumber = contact.PhoneNumber,
            Company = contact.Company,
            JobTitle = contact.JobTitle,
            CustomFields = searchFields ?? new ContactCustomFieldsDocument(),
            CreatedAt = contact.CreatedAt,
            LastModifiedAt = contact.LastModifiedAt
        };

    private async Task<TimeSpan> PersistContactsAsync(
        List<Contact> contactsToInsert,
        Guid tenantId,
        bool useBulkCosmos,
        CancellationToken cancellationToken)
    {
        var cosmosStart = Stopwatch.GetTimestamp();

        if (useBulkCosmos)
        {
            await UpsertBulkCosmosAsync(contactsToInsert, tenantId, cancellationToken);
        }
        else
        {
            await SaveEfCoreBatchesAsync(contactsToInsert, cancellationToken);
        }

        return Stopwatch.GetElapsedTime(cosmosStart);
    }

    private async Task UpsertBulkCosmosAsync(
        List<Contact> contactsToInsert,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var container = bulkCosmosClient!.GetContainer(
            ResourceNames.CosmosDatabase.Contacts,
            ResourceNames.CosmosContainer.Contacts);

        var partitionKey = new PartitionKey(tenantId.ToString());
        List<Task> cosmosTasks = [with(capacity: contactsToInsert.Count)];

        foreach (var contact in contactsToInsert)
        {
            var doc = new Dictionary<string, object?>
            {
                ["id"] = contact.Id.ToString(),
                ["tenantId"] = tenantId.ToString(),
                ["email"] = contact.Email.Value,
                ["firstName"] = contact.FirstName,
                ["lastName"] = contact.LastName,
                ["phoneNumber"] = contact.PhoneNumber,
                ["company"] = contact.Company,
                ["jobTitle"] = contact.JobTitle,
                ["customFields"] = JsonSerializer.Serialize(contact.CustomFields),
                ["createdAt"] = contact.CreatedAt,
                ["lastModifiedAt"] = contact.LastModifiedAt,
                ["$type"] = "Contact"
            };

            cosmosTasks.Add(container.UpsertItemAsync(doc, partitionKey, cancellationToken: cancellationToken));
        }

        await Task.WhenAll(cosmosTasks);
    }

    private async Task SaveEfCoreBatchesAsync(List<Contact> contactsToInsert, CancellationToken cancellationToken)
    {
        // Save in batches of 50 to avoid Cosmos DB batch limits
        const int batchSize = 50;
        for (var i = 0; i < contactsToInsert.Count; i += batchSize)
        {
            var currentBatch = contactsToInsert.Skip(i).Take(batchSize).ToList();
            dbContext.Contacts.AddRange(currentBatch);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<(TimeSpan Duration, SeedContactsResponse? FailureResponse)> IndexSearchDocumentsAsync(
        Guid tenantId,
        List<ContactSearchDocument> searchDocs,
        int contactsCreated,
        SeedExecutionState state,
        CancellationToken cancellationToken)
    {
        var esStart = Stopwatch.GetTimestamp();
        var indexName = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(tenantId);
        const int esBatchSize = 1000;

        for (var i = 0; i < searchDocs.Count; i += esBatchSize)
        {
            var currentBatch = searchDocs.Skip(i).Take(esBatchSize).ToList();
            var bulkResponse = await esClient.BulkAsync(b => b
                .Index(indexName)
                .IndexMany(currentBatch, (d, doc) => d.Id(ContactSearchDocument.ComposeEsId(doc.TenantId, doc.Id))),
                cancellationToken);

            if (!bulkResponse.IsValidResponse)
            {
                metrics?.BatchFailed(state.Mode, "elasticsearch", Stopwatch.GetElapsedTime(state.TotalStart));
                logger.LogWarning("Elasticsearch bulk index reported issues: {DebugInfo}", bulkResponse.DebugInformation);
                return (TimeSpan.Zero, new SeedContactsResponse
                {
                    Success = false,
                    ContactsCreated = contactsCreated,
                    Message = $"Saved {contactsCreated} contacts in Cosmos DB, but Elasticsearch bulk indexing failed: {bulkResponse.DebugInformation}"
                });
            }
        }

        // Refresh index so subsequent queries find all contacts immediately
        await esClient.Indices.RefreshAsync(indexName, cancellationToken);
        return (Stopwatch.GetElapsedTime(esStart), null);
    }

    private static SeedContactsResponse CreateSuccessResponse(int contactsCreated, string message) =>
        new()
        {
            Success = true,
            ContactsCreated = contactsCreated,
            Message = message
        };

    private sealed class SeedExecutionState
    {
        public long TotalStart { get; } = Stopwatch.GetTimestamp();
        public string Mode { get; set; } = "ef_core";
        public string Stage { get; set; } = "prepare";
    }

    private void EnsureDevelopmentEnvironment()
    {
        if (environment is not null && !environment.IsDevelopment())
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "Seed gRPC endpoints are only available in the Development environment."));
        }
    }
}
