using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace InboxHero.ContactManagementApi.Infrastructure;

public sealed class ContactSeedMetrics : IDisposable
{
    public const string MeterName = "InboxHero.ContactManagement.Seeding";

    private readonly Meter _meter;
    private readonly Counter<long> _contactsCreated;
    private readonly Counter<long> _contactsSkipped;
    private readonly Counter<long> _batchesProcessed;
    private readonly Histogram<int> _batchSize;
    private readonly Histogram<double> _stageDuration;
    private readonly UpDownCounter<int> _inFlightBatches;
    private readonly ObservableGauge<double> _contactsPerSecond;

    private long _windowSeeded;
    private long _lastObservationTicks = Stopwatch.GetTimestamp();
    private double _lastRate;
    private readonly Lock _rateLock = new();

    public ContactSeedMetrics(IMeterFactory meterFactory)
    {
        _meter = meterFactory.Create(MeterName, "0.1.0");

        _contactsCreated = _meter.CreateCounter<long>(
            "inboxhero.contacts.seed.created",
            "{contact}",
            "Total number of contacts created during seeding");

        _contactsSkipped = _meter.CreateCounter<long>(
            "inboxhero.contacts.seed.skipped",
            "{contact}",
            "Total number of contacts skipped during seeding");

        _batchesProcessed = _meter.CreateCounter<long>(
            "inboxhero.contacts.seed.batch.count",
            "{batch}",
            "Total number of contact seed batches processed");

        _batchSize = _meter.CreateHistogram<int>(
            "inboxhero.contacts.seed.batch.size",
            "{contact}",
            "Number of contacts inserted per seed batch");

        _stageDuration = _meter.CreateHistogram<double>(
            "inboxhero.contacts.seed.duration",
            "ms",
            "Duration of contact seeding stages in milliseconds");

        _inFlightBatches = _meter.CreateUpDownCounter<int>(
            "inboxhero.contacts.seed.in_flight",
            "{batch}",
            "Number of contact seed batches currently in flight");

        _contactsPerSecond = _meter.CreateObservableGauge(
            "inboxhero.contacts.seed.per_second",
            ObserveThroughput,
            "{contact}/s",
            "Real-time contact seeding throughput per second");
    }

    public void BatchStarted() => _inFlightBatches.Add(1);

    public void BatchCompleted() => _inFlightBatches.Add(-1);

    public void ContactsSkipped(int emptyEmailCount, int duplicateEmailCount)
    {
        if (emptyEmailCount > 0)
        {
            _contactsSkipped.Add(emptyEmailCount, new KeyValuePair<string, object?>("reason", "empty_email"));
        }

        if (duplicateEmailCount > 0)
        {
            _contactsSkipped.Add(duplicateEmailCount, new KeyValuePair<string, object?>("reason", "duplicate_email"));
        }
    }

    public void BatchSucceeded(
        string mode,
        int createdCount,
        TimeSpan cosmosDuration,
        TimeSpan elasticsearchDuration,
        TimeSpan totalDuration)
    {
        var batchTags = new TagList
        {
            { "mode", mode },
            { "outcome", "success" }
        };

        _batchesProcessed.Add(1, batchTags);
        _contactsCreated.Add(createdCount, new KeyValuePair<string, object?>("mode", mode));
        _batchSize.Record(createdCount, new KeyValuePair<string, object?>("mode", mode));

        RecordStageDuration("cosmos", mode, "success", cosmosDuration);
        RecordStageDuration("elasticsearch", mode, "success", elasticsearchDuration);
        RecordStageDuration("total", mode, "success", totalDuration);

        Interlocked.Add(ref _windowSeeded, createdCount);
    }

    public void BatchFailed(string mode, string stage, TimeSpan duration)
    {
        var batchTags = new TagList
        {
            { "mode", mode },
            { "outcome", "failure" }
        };

        _batchesProcessed.Add(1, batchTags);
        RecordStageDuration(stage, mode, "failure", duration);
    }

    private void RecordStageDuration(string stage, string mode, string outcome, TimeSpan duration)
    {
        var tags = new TagList
        {
            { "stage", stage },
            { "mode", mode },
            { "outcome", outcome }
        };

        _stageDuration.Record(duration.TotalMilliseconds, tags);
    }

    private double ObserveThroughput()
    {
        var now = Stopwatch.GetTimestamp();
        var elapsedSeconds = Stopwatch.GetElapsedTime(_lastObservationTicks, now).TotalSeconds;

        if (elapsedSeconds >= 0.25)
        {
            lock (_rateLock)
            {
                now = Stopwatch.GetTimestamp();
                elapsedSeconds = Stopwatch.GetElapsedTime(_lastObservationTicks, now).TotalSeconds;

                if (elapsedSeconds >= 0.25)
                {
                    _lastObservationTicks = now;
                    var delta = Interlocked.Exchange(ref _windowSeeded, 0);
                    _lastRate = delta / elapsedSeconds;
                }
            }
        }

        return _lastRate;
    }

    public void Dispose() => _meter.Dispose();
}
