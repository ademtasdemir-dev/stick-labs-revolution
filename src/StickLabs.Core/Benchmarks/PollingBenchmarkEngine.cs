using System.Globalization;
using System.Text;
using System.Text.Json;

namespace StickLabs.Core.Benchmarks;

public sealed record HistogramBucket(string Label, double MinMs, double MaxMs, int Count);

public sealed record PollingBenchmarkResult(
    DateTimeOffset CompletedUtc,
    string DeviceName,
    string VidPid,
    int SampleCount,
    double DurationSeconds,
    double AverageHz,
    double MinHz,
    double MaxHz,
    double AverageIntervalMs,
    double MinIntervalMs,
    double MaxIntervalMs,
    double P95IntervalMs,
    double P99IntervalMs,
    double JitterStdDevMs,
    double StabilityScorePercent,
    IReadOnlyList<double> TimelineSamplesMs,
    IReadOnlyList<HistogramBucket> Histogram);

/// <summary>
/// Allocation-free high-frequency polling interval recorder supporting up to 8000+ Hz captures.
/// </summary>
public sealed class PollingBenchmarkEngine
{
    private readonly double[] _intervalsMs;
    private int _count;
    private long _startQpc;
    private long _lastQpc;
    private volatile bool _isRunning;
    private double _targetDurationSeconds;
    private string _deviceName = "Unbekanntes Gerät";
    private string _vidPid = "0000:0000";

    public PollingBenchmarkEngine(int maxCapacity = 300_000)
    {
        _intervalsMs = new double[maxCapacity];
    }

    public bool IsRunning => _isRunning;
    public int RecordedSamples => Volatile.Read(ref _count);
    public double TargetDurationSeconds => _targetDurationSeconds;

    public void Start(double durationSeconds, string deviceName, string vidPid, long currentQpcTicks)
    {
        _deviceName = deviceName;
        _vidPid = vidPid;
        _targetDurationSeconds = Math.Clamp(durationSeconds, 1.0, 60.0);
        Volatile.Write(ref _count, 0);
        _startQpc = currentQpcTicks;
        _lastQpc = currentQpcTicks;
        _isRunning = true;
    }

    /// <summary>
    /// Hot-path method called from the dedicated native input thread. Zero heap allocations.
    /// Returns true when the target duration has completed.
    /// </summary>
    public bool RecordSample(long qpcTicks, double qpcFrequency)
    {
        if (!_isRunning) return false;

        long delta = qpcTicks - _lastQpc;
        _lastQpc = qpcTicks;

        if (delta > 0)
        {
            double ms = (delta * 1000.0) / qpcFrequency;
            // Filter implausible glitches (< 0.05 ms = >20 kHz, or > 250 ms idle gap)
            if (ms >= 0.05 && ms <= 250.0)
            {
                int idx = _count;
                if (idx < _intervalsMs.Length)
                {
                    _intervalsMs[idx] = ms;
                    Volatile.Write(ref _count, idx + 1);
                }
            }
        }

        double elapsedSec = (qpcTicks - _startQpc) / qpcFrequency;
        if (elapsedSec >= _targetDurationSeconds || _count >= _intervalsMs.Length)
        {
            _isRunning = false;
            return true;
        }
        return false;
    }

    public void Stop() => _isRunning = false;

    public double GetElapsedSeconds(long currentQpcTicks, double qpcFrequency)
    {
        if (_startQpc <= 0) return 0.0;
        return Math.Max(0.0, (currentQpcTicks - _startQpc) / qpcFrequency);
    }

    public PollingBenchmarkResult BuildResult(double actualDurationSeconds)
    {
        int n = Volatile.Read(ref _count);
        if (n == 0)
        {
            return new PollingBenchmarkResult(
                DateTimeOffset.UtcNow, _deviceName, _vidPid, 0, actualDurationSeconds,
                0, 0, 0, 0, 0, 0, 0, 0, 0, 0, [], []);
        }

        var copy = new double[n];
        Array.Copy(_intervalsMs, copy, n);

        // Build downsampled timeline (max 240 points) in capture order BEFORE sorting
        int timelinePoints = Math.Min(240, n);
        var timeline = new double[timelinePoints];
        double step = n / (double)timelinePoints;
        for (int i = 0; i < timelinePoints; i++)
        {
            int start = (int)(i * step);
            int end = Math.Min(n, Math.Max(start + 1, (int)((i + 1) * step)));
            double sum = 0;
            for (int j = start; j < end; j++) sum += copy[j];
            timeline[i] = Math.Round(sum / (end - start), 4);
        }

        double totalMs = 0;
        for (int i = 0; i < n; i++) totalMs += copy[i];
        double avgMs = totalMs / n;
        double avgHz = avgMs > 0 ? 1000.0 / avgMs : 0;

        double sumSq = 0;
        for (int i = 0; i < n; i++)
        {
            double diff = copy[i] - avgMs;
            sumSq += diff * diff;
        }
        double stdDevMs = Math.Sqrt(sumSq / n);

        Array.Sort(copy);
        double minMs = copy[0];
        double maxMs = copy[n - 1];
        double p95Ms = Percentile(copy, 0.95);
        double p99Ms = Percentile(copy, 0.99);

        double maxHz = minMs > 0 ? 1000.0 / minMs : 0;
        double minHz = maxMs > 0 ? 1000.0 / maxMs : 0;

        // Stability: percentage of packets within +/- 20% of average interval
        double lower = avgMs * 0.80;
        double upper = avgMs * 1.20;
        int stableCount = 0;
        for (int i = 0; i < n; i++)
        {
            if (copy[i] >= lower && copy[i] <= upper) stableCount++;
        }
        double stabilityPct = (stableCount * 100.0) / n;

        // Build 6 adaptive histogram buckets centered around avgMs
        var buckets = BuildHistogram(copy, avgMs);

        return new PollingBenchmarkResult(
            DateTimeOffset.UtcNow,
            _deviceName,
            _vidPid,
            n,
            Math.Round(Math.Max(actualDurationSeconds, totalMs / 1000.0), 3),
            Math.Round(avgHz, 1),
            Math.Round(minHz, 1),
            Math.Round(maxHz, 1),
            Math.Round(avgMs, 4),
            Math.Round(minMs, 4),
            Math.Round(maxMs, 4),
            Math.Round(p95Ms, 4),
            Math.Round(p99Ms, 4),
            Math.Round(stdDevMs, 4),
            Math.Round(stabilityPct, 2),
            timeline,
            buckets);
    }

    public static string ExportCsv(PollingBenchmarkResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Metric,Value");
        sb.AppendLine($"Device,\"{result.DeviceName}\"");
        sb.AppendLine($"VidPid,{result.VidPid}");
        sb.AppendLine($"CompletedUtc,{result.CompletedUtc:O}");
        sb.AppendLine(FormattableString.Invariant($"SampleCount,{result.SampleCount}"));
        sb.AppendLine(FormattableString.Invariant($"DurationSeconds,{result.DurationSeconds}"));
        sb.AppendLine(FormattableString.Invariant($"AverageHz,{result.AverageHz}"));
        sb.AppendLine(FormattableString.Invariant($"MinHz,{result.MinHz}"));
        sb.AppendLine(FormattableString.Invariant($"MaxHz,{result.MaxHz}"));
        sb.AppendLine(FormattableString.Invariant($"AverageIntervalMs,{result.AverageIntervalMs}"));
        sb.AppendLine(FormattableString.Invariant($"P95IntervalMs,{result.P95IntervalMs}"));
        sb.AppendLine(FormattableString.Invariant($"P99IntervalMs,{result.P99IntervalMs}"));
        sb.AppendLine(FormattableString.Invariant($"JitterStdDevMs,{result.JitterStdDevMs}"));
        sb.AppendLine(FormattableString.Invariant($"StabilityScorePercent,{result.StabilityScorePercent}"));
        sb.AppendLine();
        sb.AppendLine("SampleIndex,IntervalMs");
        for (int i = 0; i < result.TimelineSamplesMs.Count; i++)
        {
            sb.AppendLine(FormattableString.Invariant($"{i},{result.TimelineSamplesMs[i]}"));
        }
        return sb.ToString();
    }

    public static string ExportJson(PollingBenchmarkResult result) =>
        JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });

    private static double Percentile(double[] sorted, double p)
    {
        if (sorted.Length == 0) return 0;
        double idx = p * (sorted.Length - 1);
        int lo = (int)Math.Floor(idx);
        int hi = Math.Min(sorted.Length - 1, lo + 1);
        double frac = idx - lo;
        return sorted[lo] + (sorted[hi] - sorted[lo]) * frac;
    }

    private static IReadOnlyList<HistogramBucket> BuildHistogram(double[] sorted, double avgMs)
    {
        double span = Math.Max(avgMs * 0.5, 0.05);
        double minBound = Math.Max(0.0, avgMs - span);
        double maxBound = avgMs + span * 2.0;
        const int bucketCount = 6;
        double width = (maxBound - minBound) / bucketCount;
        var counts = new int[bucketCount];

        foreach (double val in sorted)
        {
            int idx = (int)Math.Floor((val - minBound) / width);
            idx = Math.Clamp(idx, 0, bucketCount - 1);
            counts[idx]++;
        }

        var result = new List<HistogramBucket>(bucketCount);
        for (int i = 0; i < bucketCount; i++)
        {
            double lo = minBound + i * width;
            double hi = lo + width;
            string label = $"{lo.ToString("0.00", CultureInfo.InvariantCulture)}..{hi.ToString("0.00", CultureInfo.InvariantCulture)} ms";
            result.Add(new HistogramBucket(label, Math.Round(lo, 4), Math.Round(hi, 4), counts[i]));
        }
        return result;
    }
}
