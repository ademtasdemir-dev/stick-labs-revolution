using System.Diagnostics;
using System.Text.Json;

namespace StickLabs.Core.GameWatcher;

public sealed record GameProfileRule(
    string Id,
    string GameTitle,
    string ProcessName,
    string ProfileId,
    bool Enabled,
    double TotalPlaytimeMinutes,
    DateTimeOffset? LastDetectedUtc);

public sealed record GameWatcherStatus(
    bool IsEnabled,
    string? ActiveGameRuleId,
    string? ActiveGameTitle,
    string? ActiveProfileId,
    IReadOnlyList<GameProfileRule> Rules);

/// <summary>
/// Optional, lightweight game process watcher. Disabled by default (0.0% background CPU).
/// Uses standard Process.GetProcesses() without WMI or admin elevation.
/// </summary>
public sealed class GameWatcherService : IDisposable
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _rulesFile;
    private readonly object _lock = new();
    private List<GameProfileRule> _rules = [];
    private CancellationTokenSource? _cts;
    private Task? _pollTask;
    private volatile bool _isEnabled;
    private string? _activeRuleId;
    private DateTimeOffset _lastTickUtc;

    public event Action<GameProfileRule>? ActiveGameChanged;

    public GameWatcherService(string? customDirectory = null)
    {
        string dir = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "StickLabsRevolution");
        Directory.CreateDirectory(dir);
        _rulesFile = Path.Combine(dir, "game_rules.json");
        LoadOrSeedRules();
    }

    public bool IsEnabled => _isEnabled;

    public GameWatcherStatus GetStatus()
    {
        lock (_lock)
        {
            var active = _rules.FirstOrDefault(r => r.Id == _activeRuleId);
            return new GameWatcherStatus(
                _isEnabled,
                active?.Id,
                active?.GameTitle,
                active?.ProfileId,
                _rules.ToList());
        }
    }

    public GameWatcherStatus SetEnabled(bool enable)
    {
        if (enable && !_isEnabled)
        {
            _isEnabled = true;
            _lastTickUtc = DateTimeOffset.UtcNow;
            _cts = new CancellationTokenSource();
            _pollTask = Task.Run(() => WatchLoopAsync(_cts.Token));
        }
        else if (!enable && _isEnabled)
        {
            Stop();
        }
        return GetStatus();
    }

    public void Stop()
    {
        _isEnabled = false;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _activeRuleId = null;
    }

    public GameWatcherStatus SaveRule(GameProfileRule rule)
    {
        string normalizedProc = NormalizeProcessName(rule.ProcessName);
        if (string.IsNullOrWhiteSpace(normalizedProc))
            throw new InvalidOperationException("Prozessname darf nicht leer sein.");

        string id = string.IsNullOrWhiteSpace(rule.Id)
            ? $"rule_{Guid.NewGuid().ToString("N")[..10]}"
            : rule.Id;

        var clean = rule with
        {
            Id = id,
            GameTitle = string.IsNullOrWhiteSpace(rule.GameTitle) ? normalizedProc : rule.GameTitle.Trim(),
            ProcessName = normalizedProc
        };

        lock (_lock)
        {
            int idx = _rules.FindIndex(r => r.Id == id);
            if (idx >= 0) _rules[idx] = clean;
            else _rules.Add(clean);
            PersistRulesLocked();
        }
        return GetStatus();
    }

    public GameWatcherStatus DeleteRule(string id)
    {
        lock (_lock)
        {
            _rules.RemoveAll(r => r.Id == id);
            if (_activeRuleId == id) _activeRuleId = null;
            PersistRulesLocked();
        }
        return GetStatus();
    }

    public static IReadOnlyList<string> ScanRunningProcessNames()
    {
        try
        {
            return Process.GetProcesses()
                .Select(p =>
                {
                    try { return p.ProcessName; }
                    catch { return string.Empty; }
                    finally { p.Dispose(); }
                })
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    /// <summary>
    /// Evaluates a snapshot of running process names against configured rules (deterministic & unit-testable).
    /// </summary>
    public GameProfileRule? EvaluateRunningProcesses(IEnumerable<string> runningProcesses, double elapsedMinutes = 0)
    {
        var runningSet = new HashSet<string>(
            runningProcesses.Select(NormalizeProcessName),
            StringComparer.OrdinalIgnoreCase);

        GameProfileRule? matched = null;
        bool changed = false;

        lock (_lock)
        {
            for (int i = 0; i < _rules.Count; i++)
            {
                var r = _rules[i];
                if (!r.Enabled) continue;
                if (runningSet.Contains(NormalizeProcessName(r.ProcessName)))
                {
                    matched = r with
                    {
                        TotalPlaytimeMinutes = Math.Round(r.TotalPlaytimeMinutes + Math.Max(0, elapsedMinutes), 2),
                        LastDetectedUtc = DateTimeOffset.UtcNow
                    };
                    _rules[i] = matched;
                    break;
                }
            }

            string? nextId = matched?.Id;
            if (nextId != _activeRuleId)
            {
                _activeRuleId = nextId;
                changed = matched is not null;
            }

            if (matched is not null && elapsedMinutes > 0.01)
                PersistRulesLocked();
        }

        if (changed && matched is not null)
            ActiveGameChanged?.Invoke(matched);

        return matched;
    }

    private async Task WatchLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var now = DateTimeOffset.UtcNow;
                double deltaMin = Math.Clamp((now - _lastTickUtc).TotalMinutes, 0, 1.0);
                _lastTickUtc = now;

                var procs = ScanRunningProcessNames();
                EvaluateRunningProcesses(procs, deltaMin);
            }
            catch
            {
                // Keep watcher resilient
            }

            try
            {
                await Task.Delay(2500, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void LoadOrSeedRules()
    {
        lock (_lock)
        {
            if (File.Exists(_rulesFile))
            {
                try
                {
                    var loaded = JsonSerializer.Deserialize<List<GameProfileRule>>(File.ReadAllText(_rulesFile), JsonOpts);
                    if (loaded is not null)
                    {
                        _rules = loaded;
                        return;
                    }
                }
                catch { }
            }

            _rules =
            [
                new GameProfileRule("rule_cod", "Call of Duty / Warzone", "cod", "starter_warzone_8k", true, 0, null),
                new GameProfileRule("rule_apex", "Apex Legends", "r5apex", "starter_precision", true, 0, null),
                new GameProfileRule("rule_fortnite", "Fortnite", "FortniteClient-Win64-Shipping", "starter_warzone_8k", false, 0, null)
            ];
            PersistRulesLocked();
        }
    }

    private void PersistRulesLocked()
    {
        string tmp = _rulesFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_rules, JsonOpts));
        File.Move(tmp, _rulesFile, overwrite: true);
    }

    public static string NormalizeProcessName(string raw)
    {
        string trimmed = raw.Trim();
        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[..^4];
        return trimmed;
    }

    public void Dispose() => Stop();
}
