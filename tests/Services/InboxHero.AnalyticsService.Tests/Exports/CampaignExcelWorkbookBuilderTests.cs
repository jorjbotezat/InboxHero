using System.Text.Json;

using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

using FluentAssertions;

using InboxHero.AnalyticsService.Domain;
using InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;
using InboxHero.AnalyticsService.Infrastructure.AI;
using InboxHero.AnalyticsService.Infrastructure.DbContexts;
using InboxHero.AnalyticsService.Infrastructure.Exports;
using InboxHero.Shared.Contracts.Analytics;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Exports;

using Microsoft.EntityFrameworkCore;

using NSubstitute;

using Xunit;

namespace InboxHero.AnalyticsService.Tests.Exports;

public sealed class CampaignExcelWorkbookBuilderTests
{
    private static readonly JsonSerializerOptions WebJsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task BuildAndUploadAsync_FullCampaignData_GeneratesAllFiveSheetsWithExpectedHeadersValuesAndStyles()
    {
        // Arrange
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var contactSentId = Guid.NewGuid();
        var contactFailedId = Guid.NewGuid();
        var contactPendingId = Guid.NewGuid();
        var link1Id = Guid.NewGuid();
        var link2Id = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 5, 10, 12, 0, 0, TimeSpan.Zero);

        SeedFullCampaign(db, tenantId, campaignId, contactSentId, contactFailedId, contactPendingId, link1Id, link2Id, createdAt);

        byte[]? uploadedBytes = null;
        string? uploadedContentType = null;
        string? uploadedFileName = null;

        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage
            .UploadFileAsync(
                tenantId,
                jobId,
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<Stream>(),
                Arg.Any<TimeSpan?>(),
                Arg.Any<CancellationToken>())
            .Returns(async callInfo =>
            {
                uploadedFileName = callInfo.ArgAt<string>(2);
                uploadedContentType = callInfo.ArgAt<string>(3);
                var stream = callInfo.ArgAt<Stream>(4);
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer);
                uploadedBytes = buffer.ToArray();
            });

        var builder = new CampaignExcelWorkbookBuilder(db, new CampaignMetricsSnapshotReader(db), blobStorage);
        var progressUpdates = new List<(long Processed, long? Total)>();

        // Act
        var result = await builder.BuildAndUploadAsync(
            tenantId,
            campaignId,
            jobId,
            onProgress: (processed, total) => progressUpdates.Add((processed, total)),
            cancellationToken: CancellationToken.None);

        // Assert
        result.FileName.Should().Be($"campaign-{campaignId:N}-analytics.xlsx");
        result.FileSizeBytes.Should().BeGreaterThan(0);
        result.TotalRowsWritten.Should().BeGreaterThan(0);
        uploadedFileName.Should().Be(result.FileName);
        uploadedContentType.Should().Be(CampaignExcelWorkbookBuilder.ExcelContentType);
        uploadedBytes.Should().NotBeNull();
        uploadedBytes.LongLength.Should().Be(result.FileSizeBytes);
        progressUpdates.Should().NotBeEmpty();

        var expectedTempPath = Path.Combine(Path.GetTempPath(), $"inboxhero-export-{jobId:N}.xlsx");
        File.Exists(expectedTempPath).Should().BeFalse();

        using var ms = new MemoryStream(uploadedBytes);
        using var document = SpreadsheetDocument.Open(ms, isEditable: false);

        var workbookPart = document.WorkbookPart!;
        workbookPart.Should().NotBeNull();
        workbookPart.WorkbookStylesPart.Should().NotBeNull();
        workbookPart.WorkbookStylesPart.Stylesheet.Fonts!.ChildElements.Count.Should().BeGreaterThanOrEqualTo(2);

        var sheets = workbookPart.Workbook.Sheets!.Elements<Sheet>().ToList();
        sheets.Select(s => s.Name!.Value).Should().Equal(
            CampaignExcelWorkbookBuilder.OverviewSheetName,
            CampaignExcelWorkbookBuilder.RecipientsSheetName,
            CampaignExcelWorkbookBuilder.OpensSheetName,
            CampaignExcelWorkbookBuilder.ClicksSheetName,
            CampaignExcelWorkbookBuilder.LinkSummarySheetName);

        // Sheet 1: Overview
        var overviewRows = ReadSheetRows(workbookPart, sheets[0]);
        overviewRows[0].Should().Equal("Metric", "Value");
        overviewRows.Should().Contain(r => r.SequenceEqual(new[] { "Campaign Name", "Spring Launch" }));
        overviewRows.Should().Contain(r => r.SequenceEqual(new[] { "Subject", "Big News" }));
        overviewRows.Should().Contain(r => r.SequenceEqual(new[] { "Emails Sent", "1" }));
        overviewRows.Should().Contain(r => r.SequenceEqual(new[] { "Emails Failed", "1" }));
        overviewRows.Should().Contain(r => r.SequenceEqual(new[] { "Total Clicks", "3" }));
        overviewRows.Should().Contain(r => r.SequenceEqual(new[] { "Headline", "Strong engagement across launch links" }));
        overviewRows.Should().Contain(r => r[0].StartsWith("Highlight (Positive):", StringComparison.Ordinal));
        overviewRows.Should().Contain(r => r[0] == "Link Takeaway" && r[1] == "Primary CTA drove 67% of clicks");
        overviewRows.Should().Contain(r => r[0].StartsWith("Recommendation (High):", StringComparison.Ordinal));

        // Sheet 2: Recipients (Sent & Failed)
        var recipientRows = ReadSheetRows(workbookPart, sheets[1]);
        recipientRows[0].Should().Equal("Contact ID", "Email", "First Name", "Last Name", "Company", "Delivery Status", "Delivery Timestamp (UTC)");
        recipientRows.Should().HaveCount(4);
        recipientRows.Should().Contain(r => r[1] == "alice@example.com" && r[5] == "Sent");
        recipientRows.Should().Contain(r => r[1] == "bob@example.com" && r[5] == "Failed");
        recipientRows.Should().Contain(r => r[1] == "carol@example.com" && r[5] == "Pending");

        // Sheet 3: Email Opens
        var openRows = ReadSheetRows(workbookPart, sheets[2]);
        openRows[0].Should().Equal("Event ID", "Contact ID", "Email", "Opened At (UTC)", "User Agent", "IP Hash");
        openRows.Should().HaveCount(2);
        openRows[1][2].Should().Be("alice@example.com");
        openRows[1][4].Should().Be("Mozilla/5.0");
        openRows[1][5].Should().Be("hash-open-1");

        // Sheet 4: Link Clicks
        var clickRows = ReadSheetRows(workbookPart, sheets[3]);
        clickRows[0].Should().Equal("Event ID", "Contact ID", "Email", "Link ID", "Original URL", "Clicked At (UTC)", "User Agent", "IP Hash");
        clickRows.Should().HaveCount(4);
        clickRows.Should().Contain(r => r[2] == "alice@example.com" && r[4] == "https://example.com/cta");
        clickRows.Should().Contain(r => r[2] == "bob@example.com" && r[4] == "https://example.com/pricing");

        // Sheet 5: Link Summary
        var linkSummaryRows = ReadSheetRows(workbookPart, sheets[4]);
        linkSummaryRows[0].Should().Equal("Link ID", "Original URL", "Total Clicks", "Unique Clicks", "Click Share (%)", "CTR (%)");
        linkSummaryRows.Should().HaveCount(3);
        linkSummaryRows[1][1].Should().Be("https://example.com/cta");
        linkSummaryRows[1][2].Should().Be("2");
        linkSummaryRows[1][3].Should().Be("1");
        linkSummaryRows[1][4].Should().Be("66.67");
        linkSummaryRows[1][5].Should().Be("100");
        linkSummaryRows[2][1].Should().Be("https://example.com/pricing");
        linkSummaryRows[2][2].Should().Be("1");
        linkSummaryRows[2][3].Should().Be("1");
        linkSummaryRows[2][4].Should().Be("33.33");
    }

    [Fact]
    public async Task BuildAndUploadAsync_IllegalXmlControlCharacters_StripsControlCharsAndProducesValidWorkbook()
    {
        // Arrange
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var contactId = Guid.NewGuid();

        db.CampaignSnapshots.Add(new CampaignSnapshot
        {
            Id = Guid.NewGuid(),
            CampaignId = campaignId,
            TenantId = tenantId,
            CampaignName = "Clean\u0000\u0008\u000B\u000C\u001F Name \uD800🚀",
            Subject = "Hello\u0001World\tTab\nNewline",
            FromName = "Sender\u0007",
            FromEmail = "sender@example.com",
            SegmentId = Guid.NewGuid(),
            SegmentName = "VIP\u0002",
            SegmentCriteriaJson = "{}",
            TemplateId = Guid.NewGuid(),
            HtmlTemplate = "<p>Hi</p>",
            RecipientCount = 1,
            CreatedAt = DateTimeOffset.UtcNow
        });

        db.CampaignRecipients.Add(new CampaignRecipient
        {
            Id = Guid.NewGuid(),
            CampaignId = campaignId,
            TenantId = tenantId,
            ContactId = contactId,
            ContactContent = JsonSerializer.Serialize(new ContactSearchDocument
            {
                Id = contactId,
                TenantId = tenantId,
                Email = "user\u0000@example.com",
                FirstName = "Bad\u001BChar"
            }, WebJsonOptions),
            CreatedAt = DateTimeOffset.UtcNow
        });

        await db.SaveChangesAsync();

        byte[]? uploadedBytes = null;
        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage
            .UploadFileAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<Stream>(),
                Arg.Any<TimeSpan?>(),
                Arg.Any<CancellationToken>())
            .Returns(async callInfo =>
            {
                using var ms = new MemoryStream();
                await callInfo.ArgAt<Stream>(4).CopyToAsync(ms);
                uploadedBytes = ms.ToArray();
            });

        var builder = new CampaignExcelWorkbookBuilder(db, new CampaignMetricsSnapshotReader(db), blobStorage);

        // Act
        await builder.BuildAndUploadAsync(tenantId, campaignId, jobId);

        // Assert
        uploadedBytes.Should().NotBeNull();
        using var verifyStream = new MemoryStream(uploadedBytes);
        using var document = SpreadsheetDocument.Open(verifyStream, isEditable: false);
        var sheets = document.WorkbookPart!.Workbook.Sheets!.Elements<Sheet>().ToList();

        var overviewRows = ReadSheetRows(document.WorkbookPart, sheets[0]);
        overviewRows.Should().Contain(r => r[0] == "Campaign Name" && r[1] == "Clean Name 🚀");
        overviewRows.Should().Contain(r => r[0] == "Subject" && r[1] == "HelloWorld\tTab\nNewline");

        var recipientRows = ReadSheetRows(document.WorkbookPart, sheets[1]);
        recipientRows[1][1].Should().Be("user@example.com");
        recipientRows[1][2].Should().Be("BadChar");
    }

    [Fact]
    public async Task BuildAndUploadAsync_EmptyCampaign_GeneratesValidFiveSheetWorkbookWithHeaders()
    {
        // Arrange
        await using var db = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        byte[]? uploadedBytes = null;
        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage
            .UploadFileAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<Stream>(),
                Arg.Any<TimeSpan?>(),
                Arg.Any<CancellationToken>())
            .Returns(async callInfo =>
            {
                using var ms = new MemoryStream();
                await callInfo.ArgAt<Stream>(4).CopyToAsync(ms);
                uploadedBytes = ms.ToArray();
            });

        var builder = new CampaignExcelWorkbookBuilder(db, new CampaignMetricsSnapshotReader(db), blobStorage);

        // Act
        var result = await builder.BuildAndUploadAsync(tenantId, campaignId, jobId);

        // Assert
        result.FileSizeBytes.Should().BeGreaterThan(0);
        uploadedBytes.Should().NotBeNull();

        using var ms = new MemoryStream(uploadedBytes);
        using var document = SpreadsheetDocument.Open(ms, isEditable: false);
        var sheets = document.WorkbookPart!.Workbook.Sheets!.Elements<Sheet>().ToList();
        sheets.Should().HaveCount(5);
        ReadSheetRows(document.WorkbookPart, sheets[1]).Should().HaveCount(1);
        ReadSheetRows(document.WorkbookPart, sheets[2]).Should().HaveCount(1);
        ReadSheetRows(document.WorkbookPart, sheets[3]).Should().HaveCount(1);
        ReadSheetRows(document.WorkbookPart, sheets[4]).Should().HaveCount(1);
    }

    [Fact]
    public void ExcelXmlSanitizer_NullEmptyControlCharsAndLongText_HandlesAllCases()
    {
        ExcelXmlSanitizer.Sanitize(null).Should().BeEmpty();
        ExcelXmlSanitizer.Sanitize(string.Empty).Should().BeEmpty();
        ExcelXmlSanitizer.Sanitize("A\u0000B\u001FC\uDC00D🚀").Should().Be("ABCD🚀");

        var oversized = new string('x', ExcelXmlSanitizer.MaxCellTextLength + 500);
        ExcelXmlSanitizer.Sanitize(oversized).Length.Should().Be(ExcelXmlSanitizer.MaxCellTextLength);
    }

    private static AnalyticsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase($"AnalyticsExcelTests-{Guid.NewGuid():N}")
            .Options;
        return new AnalyticsDbContext(options);
    }

    private static void SeedFullCampaign(
        AnalyticsDbContext db,
        Guid tenantId,
        Guid campaignId,
        Guid contactSentId,
        Guid contactFailedId,
        Guid contactPendingId,
        Guid link1Id,
        Guid link2Id,
        DateTimeOffset createdAt)
    {
        db.CampaignSnapshots.Add(new CampaignSnapshot
        {
            Id = Guid.NewGuid(),
            CampaignId = campaignId,
            TenantId = tenantId,
            CampaignName = "Spring Launch",
            Subject = "Big News",
            FromName = "InboxHero Team",
            FromEmail = "team@inboxhero.io",
            SegmentId = Guid.NewGuid(),
            SegmentName = "Active Users",
            SegmentCriteriaJson = "{}",
            TemplateId = Guid.NewGuid(),
            HtmlTemplate = "<p>Launch</p>",
            RecipientCount = 3,
            CreatedAt = createdAt
        });

        var summary = CampaignExecutiveSummary.Create(tenantId, campaignId);
        summary.MarkCompleted(
            ExecutiveVerdict.Strong,
            "Strong engagement across launch links",
            "Campaign achieved high open and click rates.",
            JsonSerializer.Serialize(new List<EngagementHighlightItem>
            {
                new("High CTR", "Primary CTA outperformed baseline", InsightSentiment.Positive)
            }, WebJsonOptions),
            JsonSerializer.Serialize(new List<string> { "Primary CTA drove 67% of clicks" }, WebJsonOptions),
            JsonSerializer.Serialize(new List<ActionableRecommendationItem>
            {
                new("Follow up", "Retarget non-clickers", "+10% clicks", RecommendationPriority.High)
            }, WebJsonOptions),
            "{}",
            "gemini-2.5-flash",
            createdAt.AddMinutes(30));
        db.CampaignExecutiveSummaries.Add(summary);

        db.CampaignLinks.AddRange(
            new CampaignLink(link1Id, tenantId, campaignId, "https://example.com/cta", 1),
            new CampaignLink(link2Id, tenantId, campaignId, "https://example.com/pricing", 2));

        db.CampaignRecipients.AddRange(
            new CampaignRecipient
            {
                Id = Guid.NewGuid(),
                CampaignId = campaignId,
                TenantId = tenantId,
                ContactId = contactSentId,
                ContactContent = JsonSerializer.Serialize(new ContactSearchDocument
                {
                    Id = contactSentId,
                    TenantId = tenantId,
                    Email = "alice@example.com",
                    FirstName = "Alice",
                    LastName = "Smith",
                    Company = "Acme"
                }, WebJsonOptions),
                CreatedAt = createdAt
            },
            new CampaignRecipient
            {
                Id = Guid.NewGuid(),
                CampaignId = campaignId,
                TenantId = tenantId,
                ContactId = contactFailedId,
                ContactContent = JsonSerializer.Serialize(new ContactSearchDocument
                {
                    Id = contactFailedId,
                    TenantId = tenantId,
                    Email = "bob@example.com",
                    FirstName = "Bob",
                    LastName = "Jones",
                    Company = "Contoso"
                }, WebJsonOptions),
                CreatedAt = createdAt
            },
            new CampaignRecipient
            {
                Id = Guid.NewGuid(),
                CampaignId = campaignId,
                TenantId = tenantId,
                ContactId = contactPendingId,
                ContactContent = JsonSerializer.Serialize(new ContactSearchDocument
                {
                    Id = contactPendingId,
                    TenantId = tenantId,
                    Email = "carol@example.com",
                    FirstName = "Carol",
                    LastName = "Lee",
                    Company = "Fabrikam"
                }, WebJsonOptions),
                CreatedAt = createdAt
            });

        db.AnalyticsEvents.AddRange(
            new AnalyticsEvent
            {
                Id = "evt-1-sent",
                EventType = AnalyticsEventType.EmailSent,
                CampaignId = campaignId,
                ContactId = contactSentId,
                TenantId = tenantId,
                Timestamp = createdAt.AddMinutes(1)
            },
            new AnalyticsEvent
            {
                Id = "evt-2-failed",
                EventType = AnalyticsEventType.EmailFailed,
                CampaignId = campaignId,
                ContactId = contactFailedId,
                TenantId = tenantId,
                Timestamp = createdAt.AddMinutes(2)
            },
            new AnalyticsEvent
            {
                Id = "evt-3-open",
                EventType = AnalyticsEventType.EmailOpened,
                CampaignId = campaignId,
                ContactId = contactSentId,
                TenantId = tenantId,
                Timestamp = createdAt.AddMinutes(5),
                UserAgent = "Mozilla/5.0",
                IpHash = "hash-open-1"
            },
            new AnalyticsEvent
            {
                Id = "evt-4-click1",
                EventType = AnalyticsEventType.LinkClicked,
                CampaignId = campaignId,
                ContactId = contactSentId,
                TenantId = tenantId,
                LinkId = link1Id,
                Timestamp = createdAt.AddMinutes(6),
                UserAgent = "Mozilla/5.0",
                IpHash = "hash-click-1"
            },
            new AnalyticsEvent
            {
                Id = "evt-5-click2",
                EventType = AnalyticsEventType.LinkClicked,
                CampaignId = campaignId,
                ContactId = contactSentId,
                TenantId = tenantId,
                LinkId = link1Id,
                Timestamp = createdAt.AddMinutes(7),
                UserAgent = "Mozilla/5.0",
                IpHash = "hash-click-2"
            },
            new AnalyticsEvent
            {
                Id = "evt-6-click3",
                EventType = AnalyticsEventType.LinkClicked,
                CampaignId = campaignId,
                ContactId = contactFailedId,
                TenantId = tenantId,
                LinkId = link2Id,
                Timestamp = createdAt.AddMinutes(8),
                UserAgent = "Safari",
                IpHash = "hash-click-3"
            });

        db.SaveChanges();
    }

    private static List<string[]> ReadSheetRows(WorkbookPart workbookPart, Sheet sheet)
    {
        var worksheetPart = (WorksheetPart)workbookPart.GetPartById(sheet.Id!);
        var sheetData = worksheetPart.Worksheet.GetFirstChild<SheetData>()!;
        var rows = new List<string[]>();

        foreach (var row in sheetData.Elements<Row>())
        {
            var cells = row.Elements<Cell>()
                .Select(cell => cell.InlineString?.Text?.Text ?? cell.CellValue?.Text ?? string.Empty)
                .ToArray();
            rows.Add(cells);
        }

        return rows;
    }
}
