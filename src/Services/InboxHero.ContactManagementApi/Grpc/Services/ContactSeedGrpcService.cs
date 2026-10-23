using Elastic.Clients.Elasticsearch;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using InboxHero.ContactManagement.Domain.ContactAggregate;
using InboxHero.ContactManagementApi.Domain.ContactSchemaAggregate;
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
    ILogger<ContactSeedGrpcService> logger) : ContactSeedGrpc.ContactSeedGrpcBase
{
    public override async Task<SeedCustomFieldsResponse> SeedCustomFields(
        SeedCustomFieldsRequest request,
        ServerCallContext context)
    {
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
        if (!Guid.TryParse(request.TenantId, out var tenantId) || tenantId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Valid TenantId is required."));
        }

        logger.LogInformation("Seeding {Count} contacts for tenant {TenantId}...", request.Contacts.Count, tenantId);

        try
        {
            var schema = await dbContext.ContactSchemas
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.TenantId == tenantId, context.CancellationToken);

            var contactsToInsert = new List<Contact>(request.Contacts.Count);
            var searchDocs = new List<ContactSearchDocument>(request.Contacts.Count);

            foreach (var item in request.Contacts)
            {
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

                var email = new EmailAddress(item.Email);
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

            // Save in batches of 50 to avoid Cosmos DB batch limits
            const int batchSize = 50;
            for (var i = 0; i < contactsToInsert.Count; i += batchSize)
            {
                var currentBatch = contactsToInsert.Skip(i).Take(batchSize).ToList();
                dbContext.Contacts.AddRange(currentBatch);
                await dbContext.SaveChangesAsync(context.CancellationToken);
            }

            // Bulk index into Elasticsearch
            var indexName = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(tenantId);
            var bulkResponse = await esClient.BulkAsync(b => b
                .Index(indexName)
                .IndexMany(searchDocs, (d, doc) => d.Id(ContactSearchDocument.ComposeEsId(doc.TenantId, doc.Id))),
                context.CancellationToken);

            if (!bulkResponse.IsValidResponse)
            {
                logger.LogWarning("Elasticsearch bulk index reported issues: {DebugInfo}", bulkResponse.DebugInformation);
            }

            // Refresh index so subsequent queries find all contacts immediately
            await esClient.Indices.RefreshAsync(indexName, context.CancellationToken);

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
            logger.LogError(ex, "Failed to seed contacts for tenant {TenantId}", tenantId);
            return new SeedContactsResponse
            {
                Success = false,
                ContactsCreated = 0,
                Message = $"Error seeding contacts: {ex.Message}"
            };
        }
    }
}
