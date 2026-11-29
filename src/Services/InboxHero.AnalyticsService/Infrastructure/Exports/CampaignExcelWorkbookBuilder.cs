using System.Globalization;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;
using InboxHero.AnalyticsService.Infrastructure.AI;
using InboxHero.AnalyticsService.Serialization;

namespace InboxHero.AnalyticsService.Infrastructure.Exports;

public sealed class CampaignExcelWorkbookBuilder(
    AnalyticsDbContext db,
    ICampaignMetricsSnapshotReader metricsReader,
    IExportBlobStorage blobStorage) : ICampaignExcelWorkbookBuilder
{
    public const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const int ChunkSize = 2000;

    public const string OverviewSheetName = "Overview";
    public const string RecipientsSheetName = "Recipients (Sent & Failed)";
    public const string OpensSheetName = "Email Opens";
    public const string ClicksSheetName = "Link Clicks";
    public const string LinkSummarySheetName = "Link Summary";

    private static readonly JsonSerializerOptions ContactJsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<CampaignExcelExportResult> BuildAndUploadAsync(
        Guid tenantId,
        Guid campaignId,
        Guid jobId,
        Action<long, long?>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        var fileName = $"campaign-{campaignId:N}-analytics.xlsx";
        var tempPath = Path.Combine(Path.GetTempPath(), $"inboxhero-export-{jobId:N}.xlsx");

        try
        {
            var totalRowsWritten = await WriteWorkbookToFileAsync(
                tenantId,
                campaignId,
                tempPath,
                onProgress,
                cancellationToken);

            var fileSizeBytes = new FileInfo(tempPath).Length;
            await using var readStream = File.OpenRead(tempPath);
            await blobStorage.UploadFileAsync(
                tenantId,
                jobId,
                fileName,
                ExcelContentType,
                readStream,
                cancellationToken: cancellationToken);

            return new CampaignExcelExportResult(fileName, fileSizeBytes, totalRowsWritten);
        }
        finally
        {
            DeleteTempFileSafe(tempPath);
        }
    }

    internal async Task<long> WriteWorkbookToFileAsync(
        Guid tenantId,
        Guid campaignId,
        string filePath,
        Action<long, long?>? onProgress,
        CancellationToken cancellationToken)
    {
        var context = await LoadExportContextAsync(tenantId, campaignId, cancellationToken);
        long processedRows = 0;

        using var document = SpreadsheetDocument.Create(filePath, SpreadsheetDocumentType.Workbook);
        var workbookPart = document.AddWorkbookPart();
        var stylesPart = workbookPart.AddNewPart<WorkbookStylesPart>();
        stylesPart.Stylesheet = ExcelWorkbookStyles.CreateStylesheet();

        List<(string Name, uint SheetId, string RelationshipId)> sheetDescriptors = [with(capacity: 5)];

        sheetDescriptors.Add(AddWorksheetPart(workbookPart, OverviewSheetName, 1u, out var overviewPart));
        processedRows += WriteOverviewSheet(overviewPart, context);
        onProgress?.Invoke(processedRows, context.EstimatedTotalRows);

        sheetDescriptors.Add(AddWorksheetPart(workbookPart, RecipientsSheetName, 2u, out var recipientsPart));
        processedRows += await WriteRecipientsSheetAsync(
            recipientsPart, tenantId, campaignId, processedRows, context.EstimatedTotalRows, onProgress, cancellationToken);

        sheetDescriptors.Add(AddWorksheetPart(workbookPart, OpensSheetName, 3u, out var opensPart));
        processedRows += await WriteOpensSheetAsync(
            opensPart, tenantId, campaignId, processedRows, context.EstimatedTotalRows, onProgress, cancellationToken);

        sheetDescriptors.Add(AddWorksheetPart(workbookPart, ClicksSheetName, 4u, out var clicksPart));
        processedRows += await WriteClicksSheetAsync(
            clicksPart, tenantId, campaignId, context.LinkUrls, processedRows, context.EstimatedTotalRows, onProgress, cancellationToken);

        sheetDescriptors.Add(AddWorksheetPart(workbookPart, LinkSummarySheetName, 5u, out var linkSummaryPart));
        processedRows += await WriteLinkSummarySheetAsync(
            linkSummaryPart, tenantId, campaignId, context, cancellationToken);
        onProgress?.Invoke(processedRows, context.EstimatedTotalRows);

        WriteWorkbookDefinition(workbookPart, sheetDescriptors);
        return processedRows;
    }

    private async Task<ExportContext> LoadExportContextAsync(
        Guid tenantId,
        Guid campaignId,
        CancellationToken cancellationToken)
    {
        var snapshot = await db.CampaignSnapshots
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.CampaignId == campaignId, cancellationToken);

        var metricsInput = await metricsReader.ReadAsync(tenantId, campaignId, cancellationToken);

        var executiveSummary = await db.CampaignExecutiveSummaries
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.CampaignId == campaignId, cancellationToken);

        var links = await db.CampaignLinks
            .AsNoTracking()
            .Where(l => l.TenantId == tenantId && l.CampaignId == campaignId)
            .OrderBy(l => l.Position)
            .ToListAsync(cancellationToken);

        var linkUrls = links.ToDictionary(l => l.Id, l => l.OriginalUrl);
        long? estimatedRows = metricsInput is null
            ? null
            : metricsInput.Metrics.TotalRecipients + metricsInput.Metrics.TotalOpens + metricsInput.Metrics.TotalClicks + links.Count;

        return new ExportContext(campaignId, snapshot, metricsInput, executiveSummary, links, linkUrls, estimatedRows);
    }

    private static (string Name, uint SheetId, string RelationshipId) AddWorksheetPart(
        WorkbookPart workbookPart,
        string name,
        uint sheetId,
        out WorksheetPart worksheetPart)
    {
        worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
        return (name, sheetId, workbookPart.GetIdOfPart(worksheetPart));
    }

    private static void WriteWorkbookDefinition(
        WorkbookPart workbookPart,
        List<(string Name, uint SheetId, string RelationshipId)> sheets)
    {
        var sheetsElement = new Sheets();
        foreach (var (name, sheetId, relationshipId) in sheets)
        {
            sheetsElement.AppendChild(new Sheet
            {
                Id = relationshipId,
                SheetId = sheetId,
                Name = name
            });
        }

        var workbook = new Workbook();
        workbook.AppendChild(sheetsElement);
        workbookPart.Workbook = workbook;
    }

    private static long WriteOverviewSheet(WorksheetPart worksheetPart, ExportContext context)
    {
        using var writer = OpenXmlWriter.Create(worksheetPart);
        writer.WriteStartElement(new Worksheet());
        writer.WriteStartElement(new SheetData());

        ExcelWorkbookStyles.WriteHeaderRow(writer, "Metric", "Value");
        long rows = WriteOverviewMetadata(writer, context);
        rows += WriteOverviewKpis(writer, context.MetricsInput?.Metrics);
        rows += WriteOverviewExecutiveSummary(writer, context.ExecutiveSummary);

        writer.WriteEndElement();
        writer.WriteEndElement();
        return rows;
    }

    private static long WriteOverviewMetadata(OpenXmlWriter writer, ExportContext context)
    {
        var snapshot = context.Snapshot;
        ExcelWorkbookStyles.WriteSectionRow(writer, "Campaign Metadata");
        ExcelWorkbookStyles.WriteKeyValueRow(writer, "Campaign ID", context.CampaignId.ToString());
        ExcelWorkbookStyles.WriteKeyValueRow(writer, "Campaign Name", snapshot?.CampaignName ?? context.MetricsInput?.CampaignName ?? string.Empty);
        ExcelWorkbookStyles.WriteKeyValueRow(writer, "Subject", snapshot?.Subject ?? context.MetricsInput?.Subject ?? string.Empty);
        ExcelWorkbookStyles.WriteKeyValueRow(writer, "From Name", snapshot?.FromName ?? context.MetricsInput?.FromName ?? string.Empty);
        ExcelWorkbookStyles.WriteKeyValueRow(writer, "From Email", snapshot?.FromEmail ?? string.Empty);
        ExcelWorkbookStyles.WriteKeyValueRow(writer, "Segment Name", snapshot?.SegmentName ?? context.MetricsInput?.SegmentName ?? string.Empty);
        ExcelWorkbookStyles.WriteKeyValueRow(writer, "Created At (UTC)", FormatTimestamp(snapshot?.CreatedAt ?? context.MetricsInput?.CampaignStartedAt));
        return 7;
    }

    private static long WriteOverviewKpis(OpenXmlWriter writer, ExecutiveSummaryMetricsItem? metrics)
    {
        ExcelWorkbookStyles.WriteSectionRow(writer, "Key Performance Indicators");
        ExcelWorkbookStyles.WriteKeyValueNumberRow(writer, "Total Recipients", metrics?.TotalRecipients ?? 0);
        ExcelWorkbookStyles.WriteKeyValueNumberRow(writer, "Emails Sent", metrics?.EmailsSent ?? 0);
        ExcelWorkbookStyles.WriteKeyValueNumberRow(writer, "Emails Failed", metrics?.EmailsFailed ?? 0);
        ExcelWorkbookStyles.WriteKeyValueNumberRow(writer, "Delivery Rate (%)", metrics?.DeliveryRatePercent ?? 0d);
        ExcelWorkbookStyles.WriteKeyValueNumberRow(writer, "Bounce / Failure Rate (%)", metrics?.BounceFailureRatePercent ?? 0d);
        ExcelWorkbookStyles.WriteKeyValueNumberRow(writer, "Total Opens", metrics?.TotalOpens ?? 0);
        ExcelWorkbookStyles.WriteKeyValueNumberRow(writer, "Unique Opens", metrics?.UniqueOpens ?? 0);
        ExcelWorkbookStyles.WriteKeyValueNumberRow(writer, "Open Rate (%)", metrics?.OpenRatePercent ?? 0d);
        ExcelWorkbookStyles.WriteKeyValueNumberRow(writer, "Total Clicks", metrics?.TotalClicks ?? 0);
        ExcelWorkbookStyles.WriteKeyValueNumberRow(writer, "Unique Clicks", metrics?.UniqueClicks ?? 0);
        ExcelWorkbookStyles.WriteKeyValueNumberRow(writer, "Click-Through Rate (%)", metrics?.ClickThroughRatePercent ?? 0d);
        ExcelWorkbookStyles.WriteKeyValueNumberRow(writer, "Click-to-Open Rate (%)", metrics?.ClickToOpenRatePercent ?? 0d);
        return 12;
    }

    private static long WriteOverviewExecutiveSummary(OpenXmlWriter writer, CampaignExecutiveSummary? summary)
    {
        if (summary is null)
        {
            return 0;
        }

        long rows = 0;
        ExcelWorkbookStyles.WriteSectionRow(writer, "AI Executive Summary");
        ExcelWorkbookStyles.WriteKeyValueRow(writer, "Status", summary.Status.ToString());
        rows++;

        if (summary.Status != ExecutiveSummaryStatus.Completed)
        {
            if (!string.IsNullOrWhiteSpace(summary.FailureReason))
            {
                ExcelWorkbookStyles.WriteKeyValueRow(writer, "Details", summary.FailureReason);
                rows++;
            }

            return rows;
        }

        ExcelWorkbookStyles.WriteKeyValueRow(writer, "Verdict", summary.Verdict?.ToString() ?? string.Empty);
        ExcelWorkbookStyles.WriteKeyValueRow(writer, "Headline", summary.Headline);
        ExcelWorkbookStyles.WriteKeyValueRow(writer, "Overview", summary.Overview);
        ExcelWorkbookStyles.WriteKeyValueRow(writer, "Model", summary.ModelId ?? string.Empty);
        ExcelWorkbookStyles.WriteKeyValueRow(writer, "Generated At (UTC)", FormatTimestamp(summary.GeneratedAt));
        rows += 5;

        rows += WriteExecutiveSummaryCollections(writer, summary);
        return rows;
    }

    private static long WriteExecutiveSummaryCollections(OpenXmlWriter writer, CampaignExecutiveSummary summary)
    {
        long rows = 0;

        foreach (var highlight in DeserializeList(summary.HighlightsJson, AnalyticsJsonContext.Default.ListEngagementHighlightItem))
        {
            ExcelWorkbookStyles.WriteKeyValueRow(writer, $"Highlight ({highlight.Sentiment}): {highlight.Title}", highlight.Detail);
            rows++;
        }

        foreach (var takeaway in DeserializeList(summary.LinkTakeawaysJson, AnalyticsJsonContext.Default.ListString))
        {
            ExcelWorkbookStyles.WriteKeyValueRow(writer, "Link Takeaway", takeaway);
            rows++;
        }

        foreach (var rec in DeserializeList(summary.RecommendationsJson, AnalyticsJsonContext.Default.ListActionableRecommendationItem))
        {
            ExcelWorkbookStyles.WriteKeyValueRow(writer, $"Recommendation ({rec.Priority}): {rec.Title}", $"{rec.Action} (Impact: {rec.ExpectedImpact})");
            rows++;
        }

        return rows;
    }

    private async Task<long> WriteRecipientsSheetAsync(
        WorksheetPart worksheetPart,
        Guid tenantId,
        Guid campaignId,
        long initialProcessed,
        long? estimatedTotal,
        Action<long, long?>? onProgress,
        CancellationToken cancellationToken)
    {
        using var writer = OpenXmlWriter.Create(worksheetPart);
        writer.WriteStartElement(new Worksheet());
        writer.WriteStartElement(new SheetData());
        ExcelWorkbookStyles.WriteHeaderRow(
            writer, "Contact ID", "Email", "First Name", "Last Name", "Company", "Delivery Status", "Delivery Timestamp (UTC)");

        long rowsWritten = 0;
        Guid? lastId = null;

        while (true)
        {
            var chunk = await ReadRecipientChunkAsync(tenantId, campaignId, lastId, cancellationToken);
            if (chunk.Count == 0)
            {
                break;
            }

            var deliveryMap = await ReadDeliveryStatusMapAsync(tenantId, campaignId, chunk, cancellationToken);
            WriteRecipientChunk(writer, chunk, deliveryMap);

            rowsWritten += chunk.Count;
            lastId = chunk[^1].Id;
            onProgress?.Invoke(initialProcessed + rowsWritten, estimatedTotal);

            if (chunk.Count < ChunkSize)
            {
                break;
            }
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
        return rowsWritten;
    }

    private async Task<List<CampaignRecipient>> ReadRecipientChunkAsync(
        Guid tenantId,
        Guid campaignId,
        Guid? lastId,
        CancellationToken cancellationToken)
    {
        var query = db.CampaignRecipients
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.CampaignId == campaignId);

        if (lastId.HasValue)
        {
            var cursor = lastId.Value;
            query = query.Where(r => r.Id.CompareTo(cursor) > 0);
        }

        return await query
            .OrderBy(r => r.Id)
            .Take(ChunkSize)
            .ToListAsync(cancellationToken);
    }

    private async Task<Dictionary<Guid, (string Status, DateTimeOffset Timestamp)>> ReadDeliveryStatusMapAsync(
        Guid tenantId,
        Guid campaignId,
        List<CampaignRecipient> chunk,
        CancellationToken cancellationToken)
    {
        var contactIds = chunk.Select(r => r.ContactId).Distinct().ToList();
        var events = await db.AnalyticsEvents
            .AsNoTracking()
            .Where(e => e.TenantId == tenantId
                && e.CampaignId == campaignId
                && contactIds.Contains(e.ContactId)
                && (e.EventType == AnalyticsEventType.EmailSent || e.EventType == AnalyticsEventType.EmailFailed))
            .Select(e => new { e.ContactId, e.EventType, e.Timestamp })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<Guid, (string Status, DateTimeOffset Timestamp)>(events.Count);
        foreach (var ev in events)
        {
            var status = ev.EventType == AnalyticsEventType.EmailSent ? "Sent" : "Failed";
            map[ev.ContactId] = (status, ev.Timestamp);
        }

        return map;
    }

    private static void WriteRecipientChunk(
        OpenXmlWriter writer,
        List<CampaignRecipient> chunk,
        Dictionary<Guid, (string Status, DateTimeOffset Timestamp)> deliveryMap)
    {
        foreach (var recipient in chunk)
        {
            var contact = TryParseContact(recipient.ContactContent);
            var hasDelivery = deliveryMap.TryGetValue(recipient.ContactId, out var delivery);

            writer.WriteStartElement(new Row());
            ExcelWorkbookStyles.WriteInlineStringCell(writer, recipient.ContactId.ToString());
            ExcelWorkbookStyles.WriteInlineStringCell(writer, contact?.Email);
            ExcelWorkbookStyles.WriteInlineStringCell(writer, contact?.FirstName);
            ExcelWorkbookStyles.WriteInlineStringCell(writer, contact?.LastName);
            ExcelWorkbookStyles.WriteInlineStringCell(writer, contact?.Company);
            ExcelWorkbookStyles.WriteInlineStringCell(writer, hasDelivery ? delivery.Status : "Pending");
            ExcelWorkbookStyles.WriteInlineStringCell(writer, hasDelivery ? FormatTimestamp(delivery.Timestamp) : string.Empty);
            writer.WriteEndElement();
        }
    }

    private async Task<long> WriteOpensSheetAsync(
        WorksheetPart worksheetPart,
        Guid tenantId,
        Guid campaignId,
        long initialProcessed,
        long? estimatedTotal,
        Action<long, long?>? onProgress,
        CancellationToken cancellationToken)
    {
        using var writer = OpenXmlWriter.Create(worksheetPart);
        writer.WriteStartElement(new Worksheet());
        writer.WriteStartElement(new SheetData());
        ExcelWorkbookStyles.WriteHeaderRow(
            writer, "Event ID", "Contact ID", "Email", "Opened At (UTC)", "User Agent", "IP Hash");

        long rowsWritten = 0;
        string? lastId = null;

        while (true)
        {
            var chunk = await ReadEventChunkAsync(tenantId, campaignId, AnalyticsEventType.EmailOpened, lastId, cancellationToken);
            if (chunk.Count == 0)
            {
                break;
            }

            var emailMap = await ReadRecipientEmailMapAsync(tenantId, campaignId, chunk, cancellationToken);
            WriteOpenChunk(writer, chunk, emailMap);

            rowsWritten += chunk.Count;
            lastId = chunk[^1].Id;
            onProgress?.Invoke(initialProcessed + rowsWritten, estimatedTotal);

            if (chunk.Count < ChunkSize)
            {
                break;
            }
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
        return rowsWritten;
    }

    private static void WriteOpenChunk(
        OpenXmlWriter writer,
        List<AnalyticsEvent> chunk,
        Dictionary<Guid, string> emailMap)
    {
        foreach (var ev in chunk)
        {
            emailMap.TryGetValue(ev.ContactId, out var email);

            writer.WriteStartElement(new Row());
            ExcelWorkbookStyles.WriteInlineStringCell(writer, ev.Id);
            ExcelWorkbookStyles.WriteInlineStringCell(writer, ev.ContactId.ToString());
            ExcelWorkbookStyles.WriteInlineStringCell(writer, email);
            ExcelWorkbookStyles.WriteInlineStringCell(writer, FormatTimestamp(ev.Timestamp));
            ExcelWorkbookStyles.WriteInlineStringCell(writer, ev.UserAgent);
            ExcelWorkbookStyles.WriteInlineStringCell(writer, ev.IpHash);
            writer.WriteEndElement();
        }
    }

    private async Task<long> WriteClicksSheetAsync(
        WorksheetPart worksheetPart,
        Guid tenantId,
        Guid campaignId,
        Dictionary<Guid, string> linkUrls,
        long initialProcessed,
        long? estimatedTotal,
        Action<long, long?>? onProgress,
        CancellationToken cancellationToken)
    {
        using var writer = OpenXmlWriter.Create(worksheetPart);
        writer.WriteStartElement(new Worksheet());
        writer.WriteStartElement(new SheetData());
        ExcelWorkbookStyles.WriteHeaderRow(
            writer, "Event ID", "Contact ID", "Email", "Link ID", "Original URL", "Clicked At (UTC)", "User Agent", "IP Hash");

        long rowsWritten = 0;
        string? lastId = null;

        while (true)
        {
            var chunk = await ReadEventChunkAsync(tenantId, campaignId, AnalyticsEventType.LinkClicked, lastId, cancellationToken);
            if (chunk.Count == 0)
            {
                break;
            }

            var emailMap = await ReadRecipientEmailMapAsync(tenantId, campaignId, chunk, cancellationToken);
            WriteClickChunk(writer, chunk, emailMap, linkUrls);

            rowsWritten += chunk.Count;
            lastId = chunk[^1].Id;
            onProgress?.Invoke(initialProcessed + rowsWritten, estimatedTotal);

            if (chunk.Count < ChunkSize)
            {
                break;
            }
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
        return rowsWritten;
    }

    private static void WriteClickChunk(
        OpenXmlWriter writer,
        List<AnalyticsEvent> chunk,
        Dictionary<Guid, string> emailMap,
        Dictionary<Guid, string> linkUrls)
    {
        foreach (var ev in chunk)
        {
            emailMap.TryGetValue(ev.ContactId, out var email);
            var originalUrl = ev.LinkId.HasValue && linkUrls.TryGetValue(ev.LinkId.Value, out var mappedUrl)
                ? mappedUrl
                : ev.Url;

            writer.WriteStartElement(new Row());
            ExcelWorkbookStyles.WriteInlineStringCell(writer, ev.Id);
            ExcelWorkbookStyles.WriteInlineStringCell(writer, ev.ContactId.ToString());
            ExcelWorkbookStyles.WriteInlineStringCell(writer, email);
            ExcelWorkbookStyles.WriteInlineStringCell(writer, ev.LinkId?.ToString());
            ExcelWorkbookStyles.WriteInlineStringCell(writer, originalUrl);
            ExcelWorkbookStyles.WriteInlineStringCell(writer, FormatTimestamp(ev.Timestamp));
            ExcelWorkbookStyles.WriteInlineStringCell(writer, ev.UserAgent);
            ExcelWorkbookStyles.WriteInlineStringCell(writer, ev.IpHash);
            writer.WriteEndElement();
        }
    }

    private async Task<long> WriteLinkSummarySheetAsync(
        WorksheetPart worksheetPart,
        Guid tenantId,
        Guid campaignId,
        ExportContext context,
        CancellationToken cancellationToken)
    {
        var clickStats = await ReadAllLinkClickStatsAsync(tenantId, campaignId, cancellationToken);
        var totalCampaignClicks = clickStats.Values.Sum(s => s.TotalClicks);
        var emailsSent = context.MetricsInput?.Metrics.EmailsSent ?? 0;

        var rows = context.Links
            .Select(link =>
            {
                clickStats.TryGetValue(link.Id, out var stats);
                return new LinkSummaryRow(
                    link.Id,
                    link.OriginalUrl,
                    stats.TotalClicks,
                    stats.UniqueClicks,
                    ComputePercent(stats.TotalClicks, totalCampaignClicks),
                    ComputePercent(stats.UniqueClicks, emailsSent));
            })
            .OrderByDescending(r => r.TotalClicks)
            .ThenByDescending(r => r.UniqueClicks)
            .ToList();

        using var writer = OpenXmlWriter.Create(worksheetPart);
        writer.WriteStartElement(new Worksheet());
        writer.WriteStartElement(new SheetData());
        ExcelWorkbookStyles.WriteHeaderRow(
            writer, "Link ID", "Original URL", "Total Clicks", "Unique Clicks", "Click Share (%)", "CTR (%)");

        foreach (var row in rows)
        {
            writer.WriteStartElement(new Row());
            ExcelWorkbookStyles.WriteInlineStringCell(writer, row.LinkId.ToString());
            ExcelWorkbookStyles.WriteInlineStringCell(writer, row.OriginalUrl);
            ExcelWorkbookStyles.WriteNumberCell(writer, row.TotalClicks);
            ExcelWorkbookStyles.WriteNumberCell(writer, row.UniqueClicks);
            ExcelWorkbookStyles.WriteNumberCell(writer, row.ClickSharePercent);
            ExcelWorkbookStyles.WriteNumberCell(writer, row.CtrPercent);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
        return rows.Count;
    }

    private async Task<Dictionary<Guid, (long TotalClicks, long UniqueClicks)>> ReadAllLinkClickStatsAsync(
        Guid tenantId,
        Guid campaignId,
        CancellationToken cancellationToken)
    {
        var clickEvents = await db.AnalyticsEvents
            .AsNoTracking()
            .Where(e => e.TenantId == tenantId
                && e.CampaignId == campaignId
                && e.EventType == AnalyticsEventType.LinkClicked
                && e.LinkId != null)
            .Select(e => new { LinkId = e.LinkId!.Value, e.ContactId })
            .ToListAsync(cancellationToken);

        return clickEvents
            .GroupBy(e => e.LinkId)
            .ToDictionary(
                g => g.Key,
                g => (TotalClicks: g.LongCount(), UniqueClicks: g.Select(x => x.ContactId).Distinct().LongCount()));
    }

    private async Task<List<AnalyticsEvent>> ReadEventChunkAsync(
        Guid tenantId,
        Guid campaignId,
        AnalyticsEventType eventType,
        string? lastId,
        CancellationToken cancellationToken)
    {
        var query = db.AnalyticsEvents
            .AsNoTracking()
            .Where(e => e.TenantId == tenantId && e.CampaignId == campaignId && e.EventType == eventType);

        if (lastId is not null)
        {
            query = query.Where(e => string.Compare(e.Id, lastId) > 0);
        }

        return await query
            .OrderBy(e => e.Id)
            .Take(ChunkSize)
            .ToListAsync(cancellationToken);
    }

    private async Task<Dictionary<Guid, string>> ReadRecipientEmailMapAsync(
        Guid tenantId,
        Guid campaignId,
        List<AnalyticsEvent> chunk,
        CancellationToken cancellationToken)
    {
        var contactIds = chunk.Select(e => e.ContactId).Distinct().ToList();
        var recipients = await db.CampaignRecipients
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.CampaignId == campaignId && contactIds.Contains(r.ContactId))
            .Select(r => new { r.ContactId, r.ContactContent })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<Guid, string>(recipients.Count);
        foreach (var recipient in recipients)
        {
            var contact = TryParseContact(recipient.ContactContent);
            if (!string.IsNullOrWhiteSpace(contact?.Email))
            {
                map[recipient.ContactId] = contact.Email;
            }
        }

        return map;
    }

    private static ContactSearchDocument? TryParseContact(string? rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ContactSearchDocument>(rawJson, ContactJsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static List<T> DeserializeList<T>(string? rawJson, System.Text.Json.Serialization.Metadata.JsonTypeInfo<List<T>> typeInfo)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize(rawJson, typeInfo) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string FormatTimestamp(DateTimeOffset? value) =>
        value.HasValue ? value.Value.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : string.Empty;

    private static double ComputePercent(long numerator, long denominator) =>
        denominator > 0 ? Math.Round(numerator * 100.0 / denominator, 2) : 0d;

    private static void DeleteTempFileSafe(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup of temp export file.
        }
    }

    private sealed record ExportContext(
        Guid CampaignId,
        CampaignSnapshot? Snapshot,
        CampaignMetricsInput? MetricsInput,
        CampaignExecutiveSummary? ExecutiveSummary,
        List<CampaignLink> Links,
        Dictionary<Guid, string> LinkUrls,
        long? EstimatedTotalRows);

    private sealed record LinkSummaryRow(
        Guid LinkId,
        string OriginalUrl,
        long TotalClicks,
        long UniqueClicks,
        double ClickSharePercent,
        double CtrPercent);
}
