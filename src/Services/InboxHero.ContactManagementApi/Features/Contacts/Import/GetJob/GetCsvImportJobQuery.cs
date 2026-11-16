using Azure;
using Azure.Data.Tables;
using InboxHero.ContactManagementApi.Features.Contacts.Import.Stage;
using InboxHero.ContactManagementApi.Infrastructure.Import;
using InboxHero.ContactManagementApi.Infrastructure.Import.Entities;

namespace InboxHero.ContactManagementApi.Features.Contacts.Import.GetJob;

public sealed record GetCsvImportJobQuery(Guid TenantId, Guid JobId) : IRequest<CsvImportJobResponse>;

public sealed class GetCsvImportJobQueryHandler(TableServiceClient tableServiceClient)
    : IRequestHandler<GetCsvImportJobQuery, CsvImportJobResponse>
{
    public async Task<CsvImportJobResponse> Handle(GetCsvImportJobQuery request, CancellationToken cancellationToken)
    {
        var jobsTable = tableServiceClient.GetTableClient(ResourceNames.AzureTableNames.CsvImportJobs);

        try
        {
            var response = await jobsTable.GetEntityAsync<CsvImportJobEntity>(
                CsvImportEntityKeys.JobPartitionKey(request.TenantId),
                CsvImportEntityKeys.JobRowKey(request.JobId),
                cancellationToken: cancellationToken);

            return CsvContactFieldMerger.ToJobResponse(response.Value);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            throw new NotFoundException($"CSV import job {request.JobId} not found.");
        }
    }
}
