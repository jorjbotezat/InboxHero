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

        var totalStart = Stopwatch.GetTimestamp();
        var mode = "ef_core";
        var currentStage = "prepare";
        metrics?.BatchStarted();

        try
        {
            var schema = await dbContext.ContactSchemas
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.TenantId == tenantId, context.CancellationToken);

            var useBulkCosmos = bulkCosmosClient is not null && (dbContext.Database.IsCosmos() || forceBulkCosmos);
            mode = useBulkCosmos ? "cosmos_bulk" : "ef_core";

            HashSet<string> seenEmails;
            if (useBulkCosmos)
            {
                seenEmails = [with(StringComparer.OrdinalIgnoreCase)];
            }
            else
            {
                var existingEmails = await dbContext.Contacts
                    .AsNoTracking()
                    .Where(c => c.TenantId == tenantId)
                    .Select(c => c.Email)
                    .ToListAsync(context.CancellationToken);

                seenEmails = [with(StringComparer.OrdinalIgnoreCase), .. existingEmails.Select(e => e.Value)];
            }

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

                var customFieldsDict = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                foreach (var kvp in item.CustomFields)
                {
                    customFieldsDict[kvp.Key] = kvp.Value;
                }

                ContactCustomFieldsDocument? searchFields = null;
                if (schema is not null)
                {
                    var (_, sf) = schema.ValidateAndNormalize(customFieldsDict);
                    searchFields = sf;
                }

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

                searchDocs.Add(new ContactSearchDocument
                {
                    TenantId = tenantId,
                    Id = contact.Id,
                    Email = email.Value,
                    FirstName = contact.FirstName,
                    LastName = contact.LastName,
                    PhoneNumber = contact.PhoneNumber,
                    Company = contact.Company,
                    JobTitle = contact.JobTitle,
                    CustomFields = searchFields ?? new ContactCustomFieldsDocument(),
                    CreatedAt = contact.CreatedAt,
                    LastModifiedAt = contact.LastModifiedAt
                });
            }

            metrics?.ContactsSkipped(emptyEmailCount, duplicateEmailCount);

            if (contactsToInsert.Count == 0)
            {
                return new SeedContactsResponse
                {
                    Success = true,
                    ContactsCreated = 0,
                    Message = "No new contacts to insert (all provided emails already exist for this tenant)."
                };
            }

            currentStage = "cosmos";
            var cosmosStart = Stopwatch.GetTimestamp();

            if (useBulkCosmos)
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

                    cosmosTasks.Add(container.UpsertItemAsync(doc, partitionKey, cancellationToken: context.CancellationToken));
                }

                await Task.WhenAll(cosmosTasks);
            }
            else
            {
                // Save in batches of 50 to avoid Cosmos DB batch limits
                const int batchSize = 50;
                for (var i = 0; i < contactsToInsert.Count; i += batchSize)
                {
                    var currentBatch = contactsToInsert.Skip(i).Take(batchSize).ToList();
                    dbContext.Contacts.AddRange(currentBatch);
                    await dbContext.SaveChangesAsync(context.CancellationToken);
                }
            }

            var cosmosDuration = Stopwatch.GetElapsedTime(cosmosStart);

            // Bulk index into Elasticsearch in batches of 1000
            currentStage = "elasticsearch";
            var esStart = Stopwatch.GetTimestamp();
            var indexName = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(tenantId);
            const int esBatchSize = 1000;
            for (var i = 0; i < searchDocs.Count; i += esBatchSize)
            {
                var currentBatch = searchDocs.Skip(i).Take(esBatchSize).ToList();
                var bulkResponse = await esClient.BulkAsync(b => b
                    .Index(indexName)
                    .IndexMany(currentBatch, (d, doc) => d.Id(ContactSearchDocument.ComposeEsId(doc.TenantId, doc.Id))),
                    context.CancellationToken);

                if (!bulkResponse.IsValidResponse)
                {
                    metrics?.BatchFailed(mode, "elasticsearch", Stopwatch.GetElapsedTime(totalStart));
                    logger.LogWarning("Elasticsearch bulk index reported issues: {DebugInfo}", bulkResponse.DebugInformation);
                    return new SeedContactsResponse
                    {
                        Success = false,
                        ContactsCreated = contactsToInsert.Count,
                        Message = $"Saved {contactsToInsert.Count} contacts in Cosmos DB, but Elasticsearch bulk indexing failed: {bulkResponse.DebugInformation}"
                    };
                }
            }

            // Refresh index so subsequent queries find all contacts immediately
            await esClient.Indices.RefreshAsync(indexName, context.CancellationToken);

            var esDuration = Stopwatch.GetElapsedTime(esStart);
            var totalDuration = Stopwatch.GetElapsedTime(totalStart);
            metrics?.BatchSucceeded(mode, contactsToInsert.Count, cosmosDuration, esDuration, totalDuration);

            logger.LogInformation("Successfully seeded and indexed {Count} contacts for tenant {TenantId}.", contactsToInsert.Count, tenantId);

            return new SeedContactsResponse
            {
                Success = true,
                ContactsCreated = contactsToInsert.Count,
                Message = $"Successfully seeded {contactsToInsert.Count} contacts in Cosmos DB and Elasticsearch."
            };
        }
        catch (Exception ex)
        {
            metrics?.BatchFailed(mode, currentStage, Stopwatch.GetElapsedTime(totalStart));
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

    private void EnsureDevelopmentEnvironment()
    {
        if (environment is not null && !environment.IsDevelopment())
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "Seed gRPC endpoints are only available in the Development environment."));
        }
    }
}
