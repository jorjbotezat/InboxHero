using System.Threading.Channels;

using FluentAssertions;

using InboxHero.AnalyticsService.Infrastructure.Exports;
using InboxHero.Shared.Exports;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using Xunit;

namespace InboxHero.AnalyticsService.Tests.Exports;

public sealed class CampaignExcelExportWorkerTests
{
    [Fact]
    public async Task ProcessWorkItemAsync_Success_MarksCompletedWithSignedDownloadUrl()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var created = coordinator.CreateJob(tenantId);
        var signer = CreateSigner();
        var channel = Channel.CreateBounded<CampaignExcelExportWorkItem>(4);

        var fileName = $"campaign-{campaignId:N}-analytics.xlsx";
        var workbookBuilder = Substitute.For<ICampaignExcelWorkbookBuilder>();
        workbookBuilder
            .BuildAndUploadAsync(
                tenantId,
                campaignId,
                created.JobId,
                Arg.Any<Action<long, long?>?>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var progress = callInfo.ArgAt<Action<long, long?>?>(3);
                progress?.Invoke(10, 25);
                return Task.FromResult(new CampaignExcelExportResult(fileName, 4096, 25));
            });

        var scopeFactory = CreateScopeFactory(workbookBuilder);
        var worker = new CampaignExcelExportWorker(
            channel,
            scopeFactory,
            coordinator,
            signer,
            TimeProvider.System,
            NullLogger<CampaignExcelExportWorker>.Instance);

        // Act
        await worker.ProcessWorkItemAsync(
            new CampaignExcelExportWorkItem(created.JobId, tenantId, campaignId),
            CancellationToken.None);

        // Assert
        var snapshot = coordinator.GetSnapshot(tenantId, created.JobId);
        snapshot.Should().NotBeNull();
        snapshot.Status.Should().Be(ExportJobStatus.Completed);
        snapshot.FileName.Should().Be(fileName);
        snapshot.ContentType.Should().Be(CampaignExcelWorkbookBuilder.ExcelContentType);
        snapshot.FileSizeBytes.Should().Be(4096);
        snapshot.ProcessedRows.Should().Be(25);
        snapshot.ExpiresAt.Should().NotBeNull();
        snapshot.DownloadUrl.Should().StartWith($"/api/exports/analytics/{created.JobId}/download?tenantId={tenantId}&fileName=");

        var uri = new Uri($"https://localhost{snapshot.DownloadUrl}");
        var queryParams = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query);
        var expires = long.Parse(queryParams["expires"].ToString(), System.Globalization.CultureInfo.InvariantCulture);
        var sig = queryParams["sig"].ToString();
        signer.Verify("analytics", tenantId, created.JobId, fileName, expires, sig).Should().BeTrue();
    }

    [Fact]
    public async Task ProcessWorkItemAsync_BuilderThrows_MarksJobFailed()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var created = coordinator.CreateJob(tenantId);
        var signer = CreateSigner();
        var channel = Channel.CreateBounded<CampaignExcelExportWorkItem>(4);

        var workbookBuilder = Substitute.For<ICampaignExcelWorkbookBuilder>();
        workbookBuilder
            .BuildAndUploadAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<Action<long, long?>?>(),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Storage unavailable"));

        var scopeFactory = CreateScopeFactory(workbookBuilder);
        var worker = new CampaignExcelExportWorker(
            channel,
            scopeFactory,
            coordinator,
            signer,
            TimeProvider.System,
            NullLogger<CampaignExcelExportWorker>.Instance);

        // Act
        await worker.ProcessWorkItemAsync(
            new CampaignExcelExportWorkItem(created.JobId, tenantId, campaignId),
            CancellationToken.None);

        // Assert
        var snapshot = coordinator.GetSnapshot(tenantId, created.JobId);
        snapshot.Should().NotBeNull();
        snapshot.Status.Should().Be(ExportJobStatus.Failed);
        snapshot.ErrorMessage.Should().NotBeNullOrWhiteSpace();
    }

    private static ExportDownloadSigner CreateSigner()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ExportDownloadSigner.ConfigurationKey] = "test-signing-key-for-analytics-excel-worker-tests"
            })
            .Build();
        return new ExportDownloadSigner(config);
    }

    private static IServiceScopeFactory CreateScopeFactory(ICampaignExcelWorkbookBuilder workbookBuilder)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => workbookBuilder);
        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }
}
