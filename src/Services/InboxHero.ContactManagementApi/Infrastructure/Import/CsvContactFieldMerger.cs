using System.Text.Json;
using InboxHero.ContactManagementApi.Features.Contacts.Import.GetConflicts;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Infrastructure.Import;

public static class CsvContactFieldMerger
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static Dictionary<string, string?> DeserializeCustomFields(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, string?>(StringComparer.Ordinal);
        }

        var parsed = JsonSerializer.Deserialize<Dictionary<string, string?>>(json, JsonOptions);
        return parsed is null
            ? new Dictionary<string, string?>(StringComparer.Ordinal)
            : new Dictionary<string, string?>(parsed, StringComparer.Ordinal);
    }

    public static ContactFieldSnapshotItem ToSnapshot(Contact contact) =>
        new(
            contact.Email.Value,
            contact.FirstName,
            contact.LastName,
            contact.PhoneNumber,
            contact.Company,
            contact.JobTitle,
            new Dictionary<string, string>(contact.CustomFields, StringComparer.Ordinal));

    public static ContactFieldSnapshotItem ToSnapshot(CsvImportStagingEntity staged)
    {
        var customFields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in DeserializeCustomFields(staged.CustomFieldsJson))
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                customFields[key] = value.Trim();
            }
        }

        return new ContactFieldSnapshotItem(
            staged.Email,
            staged.FirstName,
            staged.LastName,
            staged.PhoneNumber,
            staged.Company,
            staged.JobTitle,
            customFields);
    }

    public static void ApplyMerge(Contact existing, CsvImportStagingEntity incoming, ContactSchema? schema)
    {
        var firstName = FirstNonEmpty(existing.FirstName, incoming.FirstName);
        var lastName = FirstNonEmpty(existing.LastName, incoming.LastName);
        var phoneNumber = FirstNonEmpty(existing.PhoneNumber, incoming.PhoneNumber);
        var company = FirstNonEmpty(existing.Company, incoming.Company);
        var jobTitle = FirstNonEmpty(existing.JobTitle, incoming.JobTitle);

        var mergedCustom = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, val) in existing.CustomFields)
        {
            mergedCustom[key] = val;
        }

        foreach (var (key, val) in DeserializeCustomFields(incoming.CustomFieldsJson))
        {
            if (string.IsNullOrWhiteSpace(val))
            {
                continue;
            }

            if (!mergedCustom.TryGetValue(key, out var existingVal) || string.IsNullOrWhiteSpace(existingVal))
            {
                mergedCustom[key] = val.Trim();
            }
        }

        existing.Update(firstName, lastName, phoneNumber, company, jobTitle, mergedCustom, schema);
    }

    public static void ApplyReplace(Contact existing, CsvImportStagingEntity incoming, ContactSchema? schema)
    {
        var firstName = FirstNonEmpty(incoming.FirstName, existing.FirstName);
        var lastName = FirstNonEmpty(incoming.LastName, existing.LastName);
        var phoneNumber = FirstNonEmpty(incoming.PhoneNumber, existing.PhoneNumber);
        var company = FirstNonEmpty(incoming.Company, existing.Company);
        var jobTitle = FirstNonEmpty(incoming.JobTitle, existing.JobTitle);

        var updatedCustom = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, val) in existing.CustomFields)
        {
            updatedCustom[key] = val;
        }

        foreach (var (key, val) in DeserializeCustomFields(incoming.CustomFieldsJson))
        {
            if (!string.IsNullOrWhiteSpace(val))
            {
                updatedCustom[key] = val.Trim();
            }
        }

        existing.Update(firstName, lastName, phoneNumber, company, jobTitle, updatedCustom, schema);
    }

    public static CsvImportJobResponse ToJobResponse(CsvImportJobEntity entity)
    {
        var duplicateMode = Enum.TryParse<DuplicateHandlingMode>(entity.DuplicateHandlingMode, ignoreCase: true, out var parsed)
            ? parsed
            : DuplicateHandlingMode.AskPerContact;

        return new CsvImportJobResponse(
            entity.JobId,
            entity.TenantId,
            entity.FileName,
            entity.Status,
            duplicateMode,
            entity.TotalRows,
            entity.ProcessedRows,
            entity.CreatedCount,
            entity.UpdatedCount,
            entity.SkippedCount,
            entity.ConflictCount,
            entity.FailedCount,
            entity.CreatedAt,
            entity.CompletedAt,
            entity.ErrorMessage);
    }

    private static string? FirstNonEmpty(string? primary, string? fallback)
    {
        if (!string.IsNullOrWhiteSpace(primary))
        {
            return primary.Trim();
        }

        return !string.IsNullOrWhiteSpace(fallback) ? fallback.Trim() : null;
    }
}
