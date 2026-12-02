using System.Globalization;
using System.Text;
using System.Text.Json;

namespace StickLabs.Core.AimLab;

public sealed record AimSessionRecord(
    string Id,
    DateTimeOffset CompletedUtc,
    string DrillMode,
    double DurationSeconds,
    string CurveName,
    string CurveShareCode,
    double Sensitivity,
    double TimeOnTargetPercent,
    double AverageErrorPx,
    double LongestHoldSeconds,
    double SlipsPerMinute,
    int OvershootCount,
    int SampleCount);

public sealed record AimCurveSummary(
    string CurveName,
    int SessionCount,
    double AvgTimeOnTargetPercent,
    double AvgErrorPx,
    double AvgLongestHoldSeconds,
    double AvgSlipsPerMinute);

public sealed record AimAbComparison(
    AimCurveSummary CurveA,
    AimCurveSummary CurveB,
    double DeltaTimeOnTargetPercent,
    double DeltaErrorPx,
    double DeltaSlipsPerMinute,
    string WinnerSummary);

public sealed class AimLabService
{
    private const int MaxStoredSessions = 200;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _sessionsFile;
    private readonly object _lock = new();

    public AimLabService(string? customDirectory = null)
    {
        string dir = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "StickLabsRevolution",
            "aimlab");
        Directory.CreateDirectory(dir);
        _sessionsFile = Path.Combine(dir, "sessions.json");
    }

    public IReadOnlyList<AimSessionRecord> ListSessions()
    {
        lock (_lock)
        {
            if (!File.Exists(_sessionsFile)) return [];
            try
            {
                string json = File.ReadAllText(_sessionsFile);
                var items = JsonSerializer.Deserialize<List<AimSessionRecord>>(json, JsonOpts);
                return items?.OrderByDescending(s => s.CompletedUtc).ToList() ?? [];
            }
            catch
            {
                return [];
            }
        }
    }

    public AimSessionRecord RecordSession(AimSessionRecord session)
    {
        var normalized = session with
        {
            Id = string.IsNullOrWhiteSpace(session.Id) ? $"aim_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmssfff}" : session.Id,
            CompletedUtc = session.CompletedUtc == default ? DateTimeOffset.UtcNow : session.CompletedUtc,
            TimeOnTargetPercent = Math.Round(Math.Clamp(session.TimeOnTargetPercent, 0, 100), 2),
            AverageErrorPx = Math.Round(Math.Max(0, session.AverageErrorPx), 2),
            LongestHoldSeconds = Math.Round(Math.Max(0, session.LongestHoldSeconds), 2),
            SlipsPerMinute = Math.Round(Math.Max(0, session.SlipsPerMinute), 1)
        };

        lock (_lock)
        {
            var list = ListSessions().ToList();
            list.Insert(0, normalized);
            if (list.Count > MaxStoredSessions)
                list = list.Take(MaxStoredSessions).ToList();

            string tmp = _sessionsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(list, JsonOpts));
            File.Move(tmp, _sessionsFile, overwrite: true);
        }

        return normalized;
    }

    public void ClearSessions()
    {
        lock (_lock)
        {
            if (File.Exists(_sessionsFile))
                File.Delete(_sessionsFile);
        }
    }

    public static AimAbComparison? CompareCurves(IReadOnlyList<AimSessionRecord> sessions, string curveA, string curveB)
    {
        var listA = sessions.Where(s => s.CurveName.Equals(curveA, StringComparison.OrdinalIgnoreCase)).ToList();
        var listB = sessions.Where(s => s.CurveName.Equals(curveB, StringComparison.OrdinalIgnoreCase)).ToList();
        if (listA.Count == 0 || listB.Count == 0) return null;

        static AimCurveSummary Summarize(string name, List<AimSessionRecord> items) => new(
            name,
            items.Count,
            Math.Round(items.Average(x => x.TimeOnTargetPercent), 2),
            Math.Round(items.Average(x => x.AverageErrorPx), 2),
            Math.Round(items.Average(x => x.LongestHoldSeconds), 2),
            Math.Round(items.Average(x => x.SlipsPerMinute), 1));

        var sumA = Summarize(curveA, listA);
        var sumB = Summarize(curveB, listB);

        double deltaTot = Math.Round(sumB.AvgTimeOnTargetPercent - sumA.AvgTimeOnTargetPercent, 2);
        double deltaErr = Math.Round(sumB.AvgErrorPx - sumA.AvgErrorPx, 2);
        double deltaSlips = Math.Round(sumB.AvgSlipsPerMinute - sumA.AvgSlipsPerMinute, 1);

        string winner;
        if (Math.Abs(deltaTot) < 0.75 && Math.Abs(deltaErr) < 1.5)
            winner = "Statistischer Gleichstand zwischen beiden Kurven.";
        else if (deltaTot > 0 && deltaErr <= 0)
            winner = $"{curveB} liegt vorn (+{deltaTot.ToString("0.0", CultureInfo.InvariantCulture)}% Time on Target, {deltaErr.ToString("0.0", CultureInfo.InvariantCulture)} px Fehler).";
        else if (deltaTot < 0 && deltaErr >= 0)
            winner = $"{curveA} liegt vorn (+{Math.Abs(deltaTot).ToString("0.0", CultureInfo.InvariantCulture)}% Time on Target, -{Math.Abs(deltaErr).ToString("0.0", CultureInfo.InvariantCulture)} px Fehler).";
        else
            winner = deltaTot >= 0
                ? $"{curveB} trifft häufiger (+{deltaTot.ToString("0.0", CultureInfo.InvariantCulture)}%), {curveA} hat geringere Abweichung."
                : $"{curveA} trifft häufiger (+{Math.Abs(deltaTot).ToString("0.0", CultureInfo.InvariantCulture)}%), {curveB} hat geringere Abweichung.";

        return new AimAbComparison(sumA, sumB, deltaTot, deltaErr, deltaSlips, winner);
    }

    public static string ExportCsv(IReadOnlyList<AimSessionRecord> sessions)
    {
        var sb = new StringBuilder();
        sb.AppendLine("CompletedUtc,DrillMode,DurationSeconds,CurveName,Sensitivity,TimeOnTargetPercent,AverageErrorPx,LongestHoldSeconds,SlipsPerMinute,OvershootCount");
        foreach (var s in sessions)
        {
            sb.AppendLine(FormattableString.Invariant(
                $"{s.CompletedUtc:O},{s.DrillMode},{s.DurationSeconds},\"{s.CurveName}\",{s.Sensitivity},{s.TimeOnTargetPercent},{s.AverageErrorPx},{s.LongestHoldSeconds},{s.SlipsPerMinute},{s.OvershootCount}"));
        }
        return sb.ToString();
    }
}
