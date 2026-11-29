using System.Text.Json.Serialization;

namespace InboxHero.Shared.Exports;

/// <summary>
/// Lifecycle status of an asynchronous export job.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ExportJobStatus>))]
public enum ExportJobStatus
{
    Queued = 0,
    Processing = 1,
    Completed = 2,
    Failed = 3,
    Expired = 4
}
