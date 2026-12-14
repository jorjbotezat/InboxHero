using InboxHero.ContactManagementApi.Features.Contacts.Import.StreamProgress;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Tests.Features.Import;

public sealed class StreamCsvImportProgressEndpointTests
{
    [Theory]
    [InlineData(CsvImportJobStatus.Completed, true)]
    [InlineData(CsvImportJobStatus.Expired, true)]
    [InlineData(CsvImportJobStatus.Failed, true)]
    [InlineData("expired", true)]
    [InlineData(CsvImportJobStatus.Staged, false)]
    [InlineData(CsvImportJobStatus.Processing, false)]
    [InlineData(CsvImportJobStatus.AwaitingConflictResolution, false)]
    public void IsTerminalStatus_ReturnsExpectedResult(string status, bool expected)
    {
        StreamCsvImportProgressEndpoint.IsTerminalStatus(status).Should().Be(expected);
    }
}
