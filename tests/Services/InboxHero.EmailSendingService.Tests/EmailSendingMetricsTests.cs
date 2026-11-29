using FluentAssertions;
using InboxHero.EmailSendingService.Infrastructure;
using System.Diagnostics.Metrics;
using Xunit;

namespace InboxHero.EmailSendingService.Tests;

public sealed class EmailSendingMetricsTests : IDisposable
{
    private sealed class StubMeterFactory : IMeterFactory
    {
        private readonly List<Meter> _meters = [];

        public Meter Create(MeterOptions options)
        {
            var meter = new Meter(options);
            _meters.Add(meter);
            return meter;
        }

        public void Dispose()
        {
            foreach (var meter in _meters)
            {
                meter.Dispose();
            }
            _meters.Clear();
        }
    }

    private readonly StubMeterFactory _meterFactory = new();

    public void Dispose()
    {
        _meterFactory.Dispose();
    }

    [Fact]
    public async Task Metrics_RecordSentAndFailed_EmitsCountersAndPerSecondRate()
    {
        // Arrange
        using var metrics = new EmailSendingMetrics(_meterFactory);

        var sentMeasurements = new List<long>();
        var failedMeasurements = new List<long>();
        var perSecondMeasurements = new List<double>();

        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == EmailSendingMetrics.MeterName)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };

        listener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
        {
            if (instrument.Name == "inboxhero.emails.sent")
            {
                sentMeasurements.Add(measurement);
            }
            else if (instrument.Name == "inboxhero.emails.failed")
            {
                failedMeasurements.Add(measurement);
            }
        });

        listener.SetMeasurementEventCallback<double>((instrument, measurement, tags, state) =>
        {
            if (instrument.Name == "inboxhero.emails.per_second")
            {
                perSecondMeasurements.Add(measurement);
            }
        });

        listener.Start();

        // Act - Record sent and failed
        metrics.RecordSent("simulated", 12.5);
        metrics.RecordFailed("simulated", 25.0);

        // Assert counters
        sentMeasurements.Should().Contain(1);
        failedMeasurements.Should().Contain(1);

        // Wait >= 0.25s for the gauge rate calculation window to pass
        await Task.Delay(300, TestContext.Current.CancellationToken);

        metrics.RecordSent("simulated", 10.0);
        listener.RecordObservableInstruments();

        // Assert per-second rate
        perSecondMeasurements.Should().NotBeEmpty();
        perSecondMeasurements.Should().Contain(rate => rate > 0);
    }
}
