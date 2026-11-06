using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace InboxHero.EmailSendingService.Infrastructure;

public sealed class EmailSendingMetrics : IDisposable
{
    public const string MeterName = "InboxHero.EmailSending";

    private readonly Meter _meter;
    private readonly Counter<long> _emailsSent;
    private readonly Counter<long> _emailsFailed;
    private readonly Histogram<double> _sendDuration;
    private readonly UpDownCounter<int> _inFlightEmails;
    private readonly ObservableGauge<double> _emailsPerSecond;

    private long _smtpWindowSent;
    private long _simulatedWindowSent;
    private long _lastObservationTicks = Stopwatch.GetTimestamp();
    private double _lastSmtpRate;
    private double _lastSimulatedRate;
    private readonly object _rateLock = new();

    public EmailSendingMetrics(IMeterFactory meterFactory)
    {
        _meter = meterFactory.Create(MeterName);

        _emailsSent = _meter.CreateCounter<long>(
            "inboxhero.emails.sent",
            "{emails}",
            "Total number of emails sent");

        _emailsFailed = _meter.CreateCounter<long>(
            "inboxhero.emails.failed",
            "{emails}",
            "Total number of emails that failed to send");

        _sendDuration = _meter.CreateHistogram<double>(
            "inboxhero.emails.send.duration",
            "ms",
            "Duration of individual email render and send operations");

        _inFlightEmails = _meter.CreateUpDownCounter<int>(
            "inboxhero.campaigns.in_flight_emails",
            "{emails}",
            "Current number of in-flight emails across active campaign pools");

        _emailsPerSecond = _meter.CreateObservableGauge(
            "inboxhero.emails.per_second",
            ObserveRates,
            "{emails}/s",
            "Real-time email sending throughput per second");
    }

    public void RecordSent(string mode, double durationMs)
    {
        _emailsSent.Add(1, new KeyValuePair<string, object?>("delivery.mode", mode));
        _sendDuration.Record(durationMs, new KeyValuePair<string, object?>("delivery.mode", mode));

        if (mode == "smtp")
        {
            Interlocked.Increment(ref _smtpWindowSent);
        }
        else
        {
            Interlocked.Increment(ref _simulatedWindowSent);
        }
    }

    public void RecordFailed(string mode, double durationMs)
    {
        _emailsFailed.Add(1, new KeyValuePair<string, object?>("delivery.mode", mode));
        _sendDuration.Record(durationMs, new KeyValuePair<string, object?>("delivery.mode", mode));
    }

    public void RecordInFlight(int delta)
    {
        _inFlightEmails.Add(delta);
    }

    private IEnumerable<Measurement<double>> ObserveRates()
    {
        var now = Stopwatch.GetTimestamp();
        var elapsedTicks = now - _lastObservationTicks;
        var elapsedSeconds = (double)elapsedTicks / Stopwatch.Frequency;

        if (elapsedSeconds >= 0.25)
        {
            lock (_rateLock)
            {
                now = Stopwatch.GetTimestamp();
                elapsedTicks = now - _lastObservationTicks;
                elapsedSeconds = (double)elapsedTicks / Stopwatch.Frequency;

                if (elapsedSeconds >= 0.25)
                {
                    _lastObservationTicks = now;
                    var smtpDelta = Interlocked.Exchange(ref _smtpWindowSent, 0);
                    var simDelta = Interlocked.Exchange(ref _simulatedWindowSent, 0);

                    _lastSmtpRate = smtpDelta / elapsedSeconds;
                    _lastSimulatedRate = simDelta / elapsedSeconds;
                }
            }
        }

        var smtpRate = _lastSmtpRate;
        var simRate = _lastSimulatedRate;
        var totalRate = smtpRate + simRate;

        return
        [
            new Measurement<double>(smtpRate, new KeyValuePair<string, object?>("delivery.mode", "smtp")),
            new Measurement<double>(simRate, new KeyValuePair<string, object?>("delivery.mode", "simulated")),
            new Measurement<double>(totalRate, new KeyValuePair<string, object?>("delivery.mode", "total"))
        ];
    }

    public void Dispose() => _meter.Dispose();
}
