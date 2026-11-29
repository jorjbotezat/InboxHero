namespace InboxHero.SegmentationService.Infrastructure.Exports;

/// <summary>
/// Work item enqueued when a tenant initiates an asynchronous CSV export for a segment.
/// </summary>
public sealed record SegmentExportWorkItem(
    Guid JobId,
    Guid TenantId,
    Guid SegmentId);
