using System.Threading.Channels;

using InboxHero.ContactManagementApi.Infrastructure.Export;
using InboxHero.Shared.Exports;

namespace InboxHero.ContactManagementApi.Features.Contacts.Export.Start;

public sealed record StartContactsExportCommand(Guid TenantId) : IRequest<StartContactsExportResponse>;

public sealed class StartContactsExportCommandHandler(
    IExportJobCoordinator coordinator,
    ChannelWriter<ContactsExportWorkItem> channelWriter)
    : IRequestHandler<StartContactsExportCommand, StartContactsExportResponse>
{
    public async Task<StartContactsExportResponse> Handle(
        StartContactsExportCommand request,
        CancellationToken cancellationToken)
    {
        var snapshot = coordinator.CreateJob(request.TenantId);
        await channelWriter.WriteAsync(new ContactsExportWorkItem(request.TenantId, snapshot.JobId), cancellationToken);
        return new StartContactsExportResponse(snapshot.JobId);
    }
}
