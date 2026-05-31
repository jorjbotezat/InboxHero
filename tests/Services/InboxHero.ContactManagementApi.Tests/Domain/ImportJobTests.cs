using InboxHero.ContactManagement.Domain.ImportAggregate;

namespace InboxHero.ContactManagementApi.Tests.Domain;

public class ImportJobTests
{
    private static readonly Guid ValidTenantId = Guid.NewGuid();
    private const string ValidFileName = "contacts.csv";
    private const string ValidBlobPath = "tenant/abc123/contacts.csv";

    private static Dictionary<string, string> ValidMappings() => new()
    {
        { "Email Address", "Email" },
        { "First", "FirstName" }
    };

    // ── Constructor ───────────────────────────────────────────────────────

    [Fact]
    public void Constructor_ValidArguments_SetsPropertiesAndDefaultsToUploaded()
    {
        var job = new ImportJob(ValidTenantId, ValidFileName, ValidBlobPath);

        job.TenantId.Should().Be(ValidTenantId);
        job.FileName.Should().Be(ValidFileName);
        job.BlobPath.Should().Be(ValidBlobPath);
        job.Status.Should().Be(ImportJobStatus.Uploaded);
        job.TotalRows.Should().Be(0);
        job.ProcessedRows.Should().Be(0);
        job.SkippedRows.Should().Be(0);
        job.ErrorCount.Should().Be(0);
        job.ErrorLogBlobPath.Should().BeNull();
        job.ColumnMappings.Should().BeEmpty();
        job.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Constructor_EmptyTenantId_ThrowsArgumentException()
    {
        var act = () => new ImportJob(Guid.Empty, ValidFileName, ValidBlobPath);

        act.Should().Throw<ArgumentException>().WithParameterName("tenantId");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_EmptyFileName_ThrowsArgumentException(string fileName)
    {
        var act = () => new ImportJob(ValidTenantId, fileName, ValidBlobPath);

        act.Should().Throw<ArgumentException>().WithParameterName(nameof(fileName));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_EmptyBlobPath_ThrowsArgumentException(string blobPath)
    {
        var act = () => new ImportJob(ValidTenantId, ValidFileName, blobPath);

        act.Should().Throw<ArgumentException>().WithParameterName(nameof(blobPath));
    }

    // ── StartProcessing ───────────────────────────────────────────────────

    [Fact]
    public void StartProcessing_WhenUploaded_TransitionsToProcessing()
    {
        var job = new ImportJob(ValidTenantId, ValidFileName, ValidBlobPath);
        var mappings = ValidMappings();

        job.StartProcessing(mappings, DuplicateStrategy.Update);

        job.Status.Should().Be(ImportJobStatus.Processing);
        job.DuplicateStrategy.Should().Be(DuplicateStrategy.Update);
        job.ColumnMappings.Should().BeEquivalentTo(mappings);
        job.DomainEvents.Should().ContainSingle(e => e is ImportJobStartedDomainEvent);
    }

    [Fact]
    public void StartProcessing_WithSkipStrategy_SetsDuplicateStrategySkip()
    {
        var job = new ImportJob(ValidTenantId, ValidFileName, ValidBlobPath);

        job.StartProcessing(ValidMappings(), DuplicateStrategy.Skip);

        job.DuplicateStrategy.Should().Be(DuplicateStrategy.Skip);
    }

    [Fact]
    public void StartProcessing_WhenAlreadyProcessing_ThrowsInvalidOperationException()
    {
        var job = new ImportJob(ValidTenantId, ValidFileName, ValidBlobPath);
        job.StartProcessing(ValidMappings(), DuplicateStrategy.Update);

        var act = () => job.StartProcessing(ValidMappings(), DuplicateStrategy.Update);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void StartProcessing_WhenCompleted_ThrowsInvalidOperationException()
    {
        var job = new ImportJob(ValidTenantId, ValidFileName, ValidBlobPath);
        job.StartProcessing(ValidMappings(), DuplicateStrategy.Update);
        job.Complete(null);

        var act = () => job.StartProcessing(ValidMappings(), DuplicateStrategy.Update);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void StartProcessing_WhenFailed_ThrowsInvalidOperationException()
    {
        var job = new ImportJob(ValidTenantId, ValidFileName, ValidBlobPath);
        job.StartProcessing(ValidMappings(), DuplicateStrategy.Update);
        job.Fail();

        var act = () => job.StartProcessing(ValidMappings(), DuplicateStrategy.Update);

        act.Should().Throw<InvalidOperationException>();
    }

    // ── UpdateProgress ────────────────────────────────────────────────────

    [Fact]
    public void UpdateProgress_UpdatesAllCounters()
    {
        var job = new ImportJob(ValidTenantId, ValidFileName, ValidBlobPath);
        job.StartProcessing(ValidMappings(), DuplicateStrategy.Update);

        job.UpdateProgress(totalRows: 100, processedRows: 80, skippedRows: 10, errorCount: 10);

        job.TotalRows.Should().Be(100);
        job.ProcessedRows.Should().Be(80);
        job.SkippedRows.Should().Be(10);
        job.ErrorCount.Should().Be(10);
    }

    // ── Complete ──────────────────────────────────────────────────────────

    [Fact]
    public void Complete_WithoutErrors_SetsStatusCompletedAndNullErrorPath()
    {
        var job = new ImportJob(ValidTenantId, ValidFileName, ValidBlobPath);
        job.StartProcessing(ValidMappings(), DuplicateStrategy.Update);
        job.ClearDomainEvents();

        job.Complete(null);

        job.Status.Should().Be(ImportJobStatus.Completed);
        job.ErrorLogBlobPath.Should().BeNull();
        job.DomainEvents.Should().ContainSingle(e => e is ImportJobCompletedDomainEvent);
    }

    [Fact]
    public void Complete_WithErrorBlobPath_StoresPath()
    {
        var job = new ImportJob(ValidTenantId, ValidFileName, ValidBlobPath);
        job.StartProcessing(ValidMappings(), DuplicateStrategy.Update);
        job.ClearDomainEvents();
        const string errorPath = "tenant/errors/job-abc.csv";

        job.Complete(errorPath);

        job.Status.Should().Be(ImportJobStatus.Completed);
        job.ErrorLogBlobPath.Should().Be(errorPath);
        job.DomainEvents.OfType<ImportJobCompletedDomainEvent>().Should()
            .ContainSingle(e => e.ErrorLogBlobPath == errorPath);
    }

    // ── Fail ──────────────────────────────────────────────────────────────

    [Fact]
    public void Fail_SetsStatusFailed()
    {
        var job = new ImportJob(ValidTenantId, ValidFileName, ValidBlobPath);
        job.StartProcessing(ValidMappings(), DuplicateStrategy.Update);
        job.ClearDomainEvents();

        job.Fail();

        job.Status.Should().Be(ImportJobStatus.Failed);
        job.DomainEvents.Should().ContainSingle(e => e is ImportJobFailedDomainEvent);
    }

    // ── State transitions summary ─────────────────────────────────────────

    [Fact]
    public void FullHappyPath_Uploaded_Processing_Completed()
    {
        var job = new ImportJob(ValidTenantId, ValidFileName, ValidBlobPath);

        job.Status.Should().Be(ImportJobStatus.Uploaded);

        job.StartProcessing(ValidMappings(), DuplicateStrategy.Skip);
        job.Status.Should().Be(ImportJobStatus.Processing);

        job.UpdateProgress(50, 45, 4, 1);
        job.Complete("errors/job.csv");

        job.Status.Should().Be(ImportJobStatus.Completed);
        job.ProcessedRows.Should().Be(45);
        job.SkippedRows.Should().Be(4);
        job.ErrorCount.Should().Be(1);
    }
}
