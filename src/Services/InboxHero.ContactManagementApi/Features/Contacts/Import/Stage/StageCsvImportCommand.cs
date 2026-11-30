using System.Globalization;
using System.Text.Json;

using Azure;
using Azure.Data.Tables;

using CsvHelper;

using InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;
using InboxHero.ContactManagementApi.Infrastructure.Import;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;

public sealed record StageCsvImportCommand(
    Guid TenantId,
    string FileName,
    Stream CsvStream,
    StageCsvImportRequest Request
) : IRequest<CsvImportJobResponse>;

public sealed class StageCsvImportCommandHandler(
    ContactManagementDbContext dbContext,
    TableServiceClient tableServiceClient,
    ICsvColumnAiMapper aiMapper,
    ICsvImportJobDispatcher dispatcher) : IRequestHandler<StageCsvImportCommand, CsvImportJobResponse>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly CsvReaderOptions CsvOptions = new()
    {
        Separator = ',',
        FormatProvider = CultureInfo.InvariantCulture,
        TrimWhitespace = true,
        MissingField = CsvMissingFieldHandling.ReturnEmpty,
        MalformedData = CsvMalformedDataHandling.Recover,
        FieldCountMismatch = CsvFieldCountHandling.Allow
    };

    public async Task<CsvImportJobResponse> Handle(
        StageCsvImportCommand command,
        CancellationToken cancellationToken)
    {
        var mappings = command.Request.Mappings ?? [];
        ValidateEmailMapping(mappings);

        var effectiveMappings = await EnsureCustomFieldsAsync(
            command.TenantId, mappings, command.Request.CreateMissingCustomFields, cancellationToken);

        await aiMapper.LearnUserMappingsAsync(command.TenantId, effectiveMappings, cancellationToken);

        var jobsTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);
        var stagingTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportStaging);
        await jobsTable.CreateIfNotExistsAsync(cancellationToken);
        await stagingTable.CreateIfNotExistsAsync(cancellationToken);

        var jobId = Guid.NewGuid();
        var totalRows = await StageCsvRowsAsync(
            command.TenantId, jobId, command.CsvStream, effectiveMappings, stagingTable, cancellationToken);

        var jobEntity = CreateJobEntity(command, jobId, totalRows, effectiveMappings);
        await jobsTable.UpsertEntityAsync(jobEntity, TableUpdateMode.Replace, cancellationToken);
        await dispatcher.DispatchStartJobAsync(command.TenantId, jobId, cancellationToken);

        return CsvContactFieldMerger.ToJobResponse(jobEntity);
    }

    private static void ValidateEmailMapping(IReadOnlyList<CsvColumnMappingItem> mappings)
    {
        var hasEmailMapping = mappings.Any(m =>
            m.TargetKind == CsvTargetFieldKind.StandardField &&
            string.Equals(m.TargetFieldName, "email", StringComparison.OrdinalIgnoreCase));

        if (!hasEmailMapping)
        {
            throw new BadRequestException("An Email column mapping is required to import contacts.");
        }
    }

    private static async Task<int> StageCsvRowsAsync(
        Guid tenantId,
        Guid jobId,
        Stream csvStream,
        IReadOnlyList<CsvColumnMappingItem> effectiveMappings,
        TableClient stagingTable,
        CancellationToken cancellationToken)
    {
        var stagingPk = CsvImportEntityKeys.StagingPartitionKey(tenantId, jobId);
        await using var csv = CsvReader.Create(csvStream, CsvOptions, leaveOpen: true);

        await csv.ReadHeaderAsync(cancellationToken);
        if (csv.Headers.Count == 0)
        {
            throw new BadRequestException("CSV file does not contain a header row.");
        }

        var mappedColumns = ResolveMappedColumns(csv, effectiveMappings);

        var rowNumber = 0;
        var batch = new List<CsvImportStagingEntity>(AzureTableBatchHelper.MaxBatchSize);
        while (await csv.ReadAsync(cancellationToken))
        {
            var entity = BuildStagingEntity(tenantId, jobId, stagingPk, rowNumber + 1, csv, mappedColumns);
            if (entity is null)
            {
                continue;
            }

            rowNumber++;
            batch.Add(entity);
            await FlushBatchIfFullAsync(stagingTable, batch, force: false, cancellationToken);
        }

        await FlushBatchIfFullAsync(stagingTable, batch, force: true, cancellationToken);
        return rowNumber > 0 ? rowNumber : throw new BadRequestException("CSV file does not contain any importable data rows.");
    }

    private static List<(int FieldIndex, CsvColumnMappingItem Mapping)> ResolveMappedColumns(
        CsvReader csv,
        IReadOnlyList<CsvColumnMappingItem> effectiveMappings)
    {
        var seenHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var mappedColumns = new List<(int FieldIndex, CsvColumnMappingItem Mapping)>(effectiveMappings.Count);

        foreach (var mapping in effectiveMappings)
        {
            if (mapping.TargetKind == CsvTargetFieldKind.Ignore || string.IsNullOrWhiteSpace(mapping.TargetFieldName))
            {
                continue;
            }

            var header = mapping.CsvHeader.Trim();
            if (seenHeaders.Add(header) && csv.TryGetFieldIndex(header, out var fieldIndex))
            {
                mappedColumns.Add((fieldIndex, mapping));
            }
        }

        return mappedColumns;
    }

    private static async Task FlushBatchIfFullAsync(
        TableClient stagingTable,
        List<CsvImportStagingEntity> batch,
        bool force,
        CancellationToken cancellationToken)
    {
        if (batch.Count == 0 || (!force && batch.Count < AzureTableBatchHelper.MaxBatchSize))
        {
            return;
        }

        await AzureTableBatchHelper.SubmitUpsertBatchAsync(
            stagingTable, batch, TableTransactionActionType.UpsertReplace, cancellationToken);
        batch.Clear();
    }

    private static CsvImportJobEntity CreateJobEntity(
        StageCsvImportCommand command,
        Guid jobId,
        int totalRows,
        IReadOnlyList<CsvColumnMappingItem> effectiveMappings)
    {
        var now = DateTimeOffset.UtcNow;
        return new CsvImportJobEntity
        {
            PartitionKey = CsvImportEntityKeys.JobPartitionKey(command.TenantId),
            RowKey = CsvImportEntityKeys.JobRowKey(jobId),
            ETag = ETag.All,
            TenantId = command.TenantId,
            JobId = jobId,
            FileName = string.IsNullOrWhiteSpace(command.FileName) ? "contacts.csv" : command.FileName,
            Status = CsvImportJobStatus.Staged,
            DuplicateHandlingMode = command.Request.DuplicateHandlingMode.ToString(),
            TotalRows = totalRows,
            ColumnMappingsJson = JsonSerializer.Serialize(effectiveMappings, JsonOptions),
            CreatedAt = now,
            ExpiresAt = now.AddDays(7)
        };
    }

    private async Task<List<CsvColumnMappingItem>> EnsureCustomFieldsAsync(
        Guid tenantId,
        IReadOnlyList<CsvColumnMappingItem> mappings,
        bool createMissingCustomFields,
        CancellationToken cancellationToken)
    {
        var schema = await dbContext.ContactSchemas.FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);
        var currentFields = schema?.Fields.ToList() ?? [];
        var existingByName = currentFields.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);

        var updatedMappings = new List<CsvColumnMappingItem>(mappings.Count);
        var schemaChanged = false;

        foreach (var mapping in mappings)
        {
            var (resolved, added) = ResolveCustomFieldMapping(mapping, createMissingCustomFields, currentFields, existingByName);
            updatedMappings.Add(resolved);
            schemaChanged |= added;
        }

        if (schemaChanged)
        {
            await PersistSchemaUpdatesAsync(tenantId, schema, currentFields, cancellationToken);
        }

        return updatedMappings;
    }

    private static (CsvColumnMappingItem Resolved, bool Added) ResolveCustomFieldMapping(
        CsvColumnMappingItem mapping,
        bool createMissingCustomFields,
        List<CustomFieldDefinition> currentFields,
        Dictionary<string, CustomFieldDefinition> existingByName)
    {
        if (mapping.TargetKind != CsvTargetFieldKind.NewCustomField || string.IsNullOrWhiteSpace(mapping.TargetFieldName))
        {
            return (mapping, false);
        }

        var safeKey = CsvColumnAiMapper.ToSafeCustomFieldKey(mapping.TargetFieldName);
        if (existingByName.TryGetValue(safeKey, out var alreadyExists))
        {
            var promoted = mapping with { TargetKind = CsvTargetFieldKind.ExistingCustomField, TargetFieldName = alreadyExists.Name, SuggestedFieldType = alreadyExists.Type };
            return (promoted, false);
        }

        if (!createMissingCustomFields)
        {
            return (mapping, false);
        }

        var displayName = string.IsNullOrWhiteSpace(mapping.CsvHeader) ? safeKey : mapping.CsvHeader.Trim();
        displayName = displayName.Length > 100 ? displayName[..100] : displayName;
        var newDef = new CustomFieldDefinition(safeKey, displayName, mapping.SuggestedFieldType ?? ContactFieldType.String, isRequired: false);

        currentFields.Add(newDef);
        existingByName[newDef.Name] = newDef;
        return (mapping with { TargetKind = CsvTargetFieldKind.ExistingCustomField, TargetFieldName = newDef.Name, SuggestedFieldType = newDef.Type }, true);
    }

    private async Task PersistSchemaUpdatesAsync(
        Guid tenantId,
        ContactSchema? schema,
        List<CustomFieldDefinition> currentFields,
        CancellationToken cancellationToken)
    {
        if (schema is null)
        {
            await dbContext.ContactSchemas.AddAsync(new ContactSchema(tenantId, currentFields), cancellationToken);
        }
        else
        {
            schema.ReplaceFields(currentFields);
            dbContext.ContactSchemas.Update(schema);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static CsvImportStagingEntity? BuildStagingEntity(
        Guid tenantId,
        Guid jobId,
        string partitionKey,
        int rowNumber,
        CsvReader csv,
        IReadOnlyList<(int FieldIndex, CsvColumnMappingItem Mapping)> mappedColumns)
    {
        var builder = new StagingRowBuilder();
        var hasAnyValue = false;

        foreach (var (fieldIndex, mapping) in mappedColumns)
        {
            var rawVal = csv.GetString(fieldIndex).Trim();
            if (string.IsNullOrWhiteSpace(rawVal))
            {
                continue;
            }

            hasAnyValue = true;
            builder.Apply(mapping, rawVal);
        }

        return hasAnyValue ? builder.Build(tenantId, jobId, partitionKey, rowNumber) : null;
    }

    private sealed class StagingRowBuilder
    {
        private string _email = string.Empty;
        private string? _firstName;
        private string? _lastName;
        private string? _phoneNumber;
        private string? _company;
        private string? _jobTitle;
        private readonly Dictionary<string, string?> _customFields = new(StringComparer.Ordinal);

        public void Apply(CsvColumnMappingItem mapping, string rawVal)
        {
            if (mapping.TargetKind == CsvTargetFieldKind.StandardField)
            {
                ApplyStandardField(mapping.TargetFieldName, rawVal);
            }
            else if (mapping.TargetKind is CsvTargetFieldKind.ExistingCustomField or CsvTargetFieldKind.NewCustomField
                     && !string.IsNullOrWhiteSpace(mapping.TargetFieldName))
            {
                _customFields[mapping.TargetFieldName] = rawVal;
            }
        }

        private void ApplyStandardField(string? fieldName, string rawVal)
        {
            switch (fieldName?.ToLowerInvariant())
            {
                case "email": _email = rawVal; break;
                case "firstname": _firstName = rawVal; break;
                case "lastname": _lastName = rawVal; break;
                case "phonenumber": _phoneNumber = rawVal; break;
                case "company": _company = rawVal; break;
                case "jobtitle": _jobTitle = rawVal; break;
            }
        }

        public CsvImportStagingEntity Build(Guid tenantId, Guid jobId, string partitionKey, int rowNumber) =>
            new()
            {
                PartitionKey = partitionKey,
                RowKey = CsvImportEntityKeys.StagingRowKey(rowNumber),
                ETag = ETag.All,
                TenantId = tenantId,
                JobId = jobId,
                RowNumber = rowNumber,
                Email = _email,
                FirstName = _firstName,
                LastName = _lastName,
                PhoneNumber = _phoneNumber,
                Company = _company,
                JobTitle = _jobTitle,
                CustomFieldsJson = _customFields.Count > 0 ? JsonSerializer.Serialize(_customFields, JsonOptions) : null,
                Status = CsvImportStagingStatus.Pending
            };
    }
}
