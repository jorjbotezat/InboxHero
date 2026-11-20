using System.Diagnostics.Metrics;
using FluentAssertions;
using InboxHero.ContactManagementApi.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InboxHero.ContactManagementApi.Tests.Infrastructure;

public sealed class ContactSeedMetricsTests : IDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly ContactSeedMetrics _sut;
    private readonly MeterListener _listener;

    private readonly List<(string Instrument, long Value, Dictionary<string, object?> Tags)> _longMeasurements = [];
    private readonly List<(string Instrument, int Value, Dictionary<string, object?> Tags)> _intMeasurements = [];
    private readonly List<(string Instrument, double Value, Dictionary<string, object?> Tags)> _doubleMeasurements = [];

    public ContactSeedMetricsTests()
    {
        var services = new ServiceCollection();
        services.AddMetrics();
        services.AddSingleton<ContactSeedMetrics>();
        _serviceProvider = services.BuildServiceProvider();
        _sut = _serviceProvider.GetRequiredService<ContactSeedMetrics>();

        _listener = new MeterListener
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == ContactSeedMetrics.MeterName)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            }
        };

        _listener.SetMeasurementEventCallback<long>((instrument, measurement, tags, _) =>
            _longMeasurements.Add((instrument.Name, measurement, ToDictionary(tags))));
        _listener.SetMeasurementEventCallback<int>((instrument, measurement, tags, _) =>
            _intMeasurements.Add((instrument.Name, measurement, ToDictionary(tags))));
        _listener.SetMeasurementEventCallback<double>((instrument, measurement, tags, _) =>
            _doubleMeasurements.Add((instrument.Name, measurement, ToDictionary(tags))));

        _listener.Start();
    }

    [Fact]
    public void BatchSucceeded_RecordsCreatedBatchSizeAndStageDurations()
    {
        _sut.BatchStarted();
        _sut.BatchSucceeded(
            mode: "cosmos_bulk",
            createdCount: 1000,
            cosmosDuration: TimeSpan.FromMilliseconds(250),
            elasticsearchDuration: TimeSpan.FromMilliseconds(120),
            totalDuration: TimeSpan.FromMilliseconds(400));
        _sut.BatchCompleted();

        _longMeasurements.Should().ContainSingle(m =>
            m.Instrument == "inboxhero.contacts.seed.created" &&
            m.Value == 1000 &&
            (string?)m.Tags["mode"] == "cosmos_bulk");

        _longMeasurements.Should().ContainSingle(m =>
            m.Instrument == "inboxhero.contacts.seed.batch.count" &&
            m.Value == 1 &&
            (string?)m.Tags["mode"] == "cosmos_bulk" &&
            (string?)m.Tags["outcome"] == "success");

        _intMeasurements.Should().ContainSingle(m =>
            m.Instrument == "inboxhero.contacts.seed.batch.size" &&
            m.Value == 1000);

        _intMeasurements.Where(m => m.Instrument == "inboxhero.contacts.seed.in_flight")
            .Select(m => m.Value)
            .Should().Equal(1, -1);

        _doubleMeasurements.Should().ContainSingle(m =>
            m.Instrument == "inboxhero.contacts.seed.duration" &&
            (string?)m.Tags["stage"] == "cosmos" &&
            Math.Abs(m.Value - 250) < 0.01);

        _doubleMeasurements.Should().ContainSingle(m =>
            m.Instrument == "inboxhero.contacts.seed.duration" &&
            (string?)m.Tags["stage"] == "elasticsearch" &&
            Math.Abs(m.Value - 120) < 0.01);

        _doubleMeasurements.Should().ContainSingle(m =>
            m.Instrument == "inboxhero.contacts.seed.duration" &&
            (string?)m.Tags["stage"] == "total" &&
            Math.Abs(m.Value - 400) < 0.01);
    }

    [Fact]
    public void ContactsSkipped_RecordsReasonsSeparately()
    {
        _sut.ContactsSkipped(emptyEmailCount: 3, duplicateEmailCount: 7);

        _longMeasurements.Should().ContainSingle(m =>
            m.Instrument == "inboxhero.contacts.seed.skipped" &&
            m.Value == 3 &&
            (string?)m.Tags["reason"] == "empty_email");

        _longMeasurements.Should().ContainSingle(m =>
            m.Instrument == "inboxhero.contacts.seed.skipped" &&
            m.Value == 7 &&
            (string?)m.Tags["reason"] == "duplicate_email");
    }

    [Fact]
    public void BatchFailed_RecordsFailureCountAndStageDuration()
    {
        _sut.BatchFailed("cosmos_bulk", "elasticsearch", TimeSpan.FromMilliseconds(515));

        _longMeasurements.Should().ContainSingle(m =>
            m.Instrument == "inboxhero.contacts.seed.batch.count" &&
            m.Value == 1 &&
            (string?)m.Tags["outcome"] == "failure");

        _doubleMeasurements.Should().ContainSingle(m =>
            m.Instrument == "inboxhero.contacts.seed.duration" &&
            (string?)m.Tags["stage"] == "elasticsearch" &&
            (string?)m.Tags["outcome"] == "failure" &&
            Math.Abs(m.Value - 515) < 0.01);
    }

    private static Dictionary<string, object?> ToDictionary(ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        var dict = new Dictionary<string, object?>(tags.Length, StringComparer.Ordinal);
        foreach (var tag in tags)
        {
            dict[tag.Key] = tag.Value;
        }
        return dict;
    }

    public void Dispose()
    {
        _listener.Dispose();
        _serviceProvider.Dispose();
    }
}
