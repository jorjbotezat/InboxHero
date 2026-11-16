using System.Text.Json.Serialization;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Analyze;
using Microsoft.AspNetCore.Mvc;

namespace InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;

public sealed class StageCsvImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/contacts/import/stage",
                async (
                    IFormFile file,
                    [FromForm] string payload,
                    ISender sender,
                    ITenantContext tenantContext,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(file, payload, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .DisableAntiforgery()
            .Produces<CsvImportJobResponse>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithTags(nameof(Contact))
            .WithName(nameof(StageCsvImportEndpoint))
            .WithSummary("Stage CSV contact import job")
            .WithDescription("Stages CSV rows into Azure Table Storage, creates missing custom fields, learns confirmed mappings, and starts background Akka.NET import processing.");
    }

    private static async Task<Accepted<CsvImportJobResponse>> HandleAsync(
        IFormFile file,
        string payload,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new BadRequestException("A non-empty CSV file is required.");
        }

        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new BadRequestException("Import configuration payload is required.");
        }

        StageCsvImportRequest? request;
        try
        {
            request = System.Text.Json.JsonSerializer.Deserialize(
                payload,
                Serialization.ContactManagementJsonContext.Default.StageCsvImportRequest);
        }
        catch (System.Text.Json.JsonException ex)
        {
            throw new BadRequestException($"Invalid import configuration payload: {ex.Message}");
        }

        if (request is null)
        {
            throw new BadRequestException("Import configuration payload could not be parsed.");
        }

        await using var stream = file.OpenReadStream();
        var command = new StageCsvImportCommand(tenantContext.TenantId, file.FileName, stream, request);
        var result = await sender.Send(command, cancellationToken);
        return TypedResults.Accepted($"/api/contacts/import/{result.JobId}", result);
    }
}

[JsonConverter(typeof(JsonStringEnumConverter<DuplicateHandlingMode>))]
public enum DuplicateHandlingMode
{
    AskPerContact,
    SkipAll,
    MergeAll,
    ReplaceAll
}

public sealed record StageCsvImportRequest(
    DuplicateHandlingMode DuplicateHandlingMode,
    IReadOnlyList<CsvColumnMappingItem> Mappings,
    bool CreateMissingCustomFields = true
);

public sealed record CsvImportJobResponse(
    Guid JobId,
    Guid TenantId,
    string FileName,
    string Status,
    DuplicateHandlingMode DuplicateHandlingMode,
    int TotalRows,
    int ProcessedRows,
    int CreatedCount,
    int UpdatedCount,
    int SkippedCount,
    int ConflictCount,
    int FailedCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    string? ErrorMessage = null
);
