using System.Text.Json.Serialization;

namespace InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;

public sealed class AnalyzeCsvImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/contacts/import/analyze",
                async (
                    IFormFile file,
                    ISender sender,
                    ITenantContext tenantContext,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(file, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .DisableAntiforgery()
            .Produces<AnalyzeCsvImportResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithTags(nameof(Contact))
            .WithName(nameof(AnalyzeCsvImportEndpoint))
            .WithSummary("Analyze CSV file for contact import")
            .WithDescription("Parses the CSV header and sample rows, then proposes column mappings using pgvector similarity search and Gemini AI.");
    }

    private static async Task<Ok<AnalyzeCsvImportResponse>> HandleAsync(
        IFormFile file,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new BadRequestException("A non-empty CSV file is required.");
        }

        await using var stream = file.OpenReadStream();
        var command = new AnalyzeCsvImportCommand(tenantContext.TenantId, file.FileName, stream);
        var result = await sender.Send(command, cancellationToken);
        return TypedResults.Ok(result);
    }
}

[JsonConverter(typeof(JsonStringEnumConverter<CsvTargetFieldKind>))]
public enum CsvTargetFieldKind
{
    StandardField,
    ExistingCustomField,
    NewCustomField,
    Ignore
}

public sealed record CsvColumnMappingItem(
    string CsvHeader,
    string? SampleValue,
    CsvTargetFieldKind TargetKind,
    string? TargetFieldName,
    ContactFieldType? SuggestedFieldType,
    double Confidence,
    string? Reasoning = null
);

public sealed record AnalyzeCsvImportResponse(
    string FileName,
    int TotalRows,
    IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyDictionary<string, string>> SampleRows,
    IReadOnlyList<CsvColumnMappingItem> ProposedMappings,
    IReadOnlyList<CustomFieldDefinition> ExistingCustomFields
);
