using System.Diagnostics;
using System.IO;
using System.Text.Json;
using StickLabs.Adapters;
using StickLabs.Core.AimLab;
using StickLabs.Core.Benchmarks;
using StickLabs.Core.Curves;
using StickLabs.Core.GameWatcher;
using StickLabs.Core.Logging;
using StickLabs.Core.Models;
using StickLabs.Core.Profiles;
using StickLabs.Hardware;
using StickLabs.OverlayServer;

namespace StickLabs.Host;

internal sealed record IpcRequest(string Id, string Command, JsonElement? Payload);
internal sealed record IpcResponse(string Id, bool Ok, object? Data, string? Error);

internal sealed class HostBridge
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly AppLogger _logger;
    private readonly AdapterRegistry _adapters;
    private readonly NativeInputEngine _input;
    private readonly PollingBenchmarkEngine _benchmark;
    private readonly CircularityAnalyzer _circularity;
    private readonly ProfileVaultService _vault;
    private readonly ObsOverlayServer _overlay;
    private readonly AimLabService _aimLab;
    private readonly GameWatcherService _gameWatcher;
    private readonly string _reportsDir;

    private IReadOnlyList<ControllerDeviceInfo> _devices = [];
    private ControllerDeviceInfo? _selectedDevice;
    private PollingBenchmarkResult? _lastBenchmark;

    public HostBridge(
        AppLogger logger,
        AdapterRegistry adapters,
        NativeInputEngine input,
        PollingBenchmarkEngine benchmark,
        CircularityAnalyzer circularity,
        ProfileVaultService vault,
        ObsOverlayServer overlay,
        AimLabService aimLab,
        GameWatcherService gameWatcher)
    {
        _logger = logger;
        _adapters = adapters;
        _input = input;
        _benchmark = benchmark;
        _circularity = circularity;
        _vault = vault;
        _overlay = overlay;
        _aimLab = aimLab;
        _gameWatcher = gameWatcher;

        _reportsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "StickLabsRevolution",
            "Reports");
        Directory.CreateDirectory(_reportsDir);

        RefreshDevicesInternal();
    }

    public IReadOnlyList<ControllerDeviceInfo> RefreshDevicesInternal()
    {
        _devices = _adapters.DiscoverControllers();
        if (_selectedDevice is null || !_devices.Any(d => d.Id == _selectedDevice.Id))
        {
            // Prefer GameSir / Vendor-capable devices first
            _selectedDevice = _devices.FirstOrDefault(d => d.Capabilities.HasVendorHidChannel)
                ?? _devices.FirstOrDefault();
        }
        if (_selectedDevice is not null)
            _input.SetActiveDevice(_selectedDevice.Id, _selectedDevice.XInputSlot ?? 0);

        _logger.Info("Hardware", $"Geräte Scan abgeschlossen: {_devices.Count} Controller erkannt.");
        return _devices;
    }

    public void SetLastBenchmarkResult(PollingBenchmarkResult result) => _lastBenchmark = result;

    public string HandleMessage(string rawJson)
    {
        string reqId = string.Empty;
        try
        {
            var req = JsonSerializer.Deserialize<IpcRequest>(rawJson, JsonOpts);
            if (req is null || string.IsNullOrWhiteSpace(req.Command))
                return Serialize(new IpcResponse("", false, null, "Ungültige IPC Anfrage."));

            reqId = req.Id;
            object? data = req.Command switch
            {
                "getBootstrap" => BuildBootstrap(),
                "refreshDevices" => new { devices = RefreshDevicesInternal(), selectedDeviceId = _selectedDevice?.Id },
                "selectDevice" => SelectDevice(req.Payload),
                "runHardwareAudit" => RunHardwareAudit(),
                "startBenchmark" => StartBenchmark(req.Payload),
                "stopBenchmark" => StopBenchmark(),
                "exportBenchmark" => ExportBenchmark(req.Payload),
                "resetCircularity" => ResetCircularity(),
                "encodeShareCode" => EncodeShareCode(req.Payload),
                "decodeShareCode" => DecodeShareCode(req.Payload),
                "saveProfile" => SaveProfile(req.Payload),
                "deleteProfile" => DeleteProfile(req.Payload),
                "diffProfiles" => DiffProfiles(req.Payload),
                "toggleOverlayServer" => ToggleOverlay(req.Payload),
                "openFolder" => OpenFolder(req.Payload),
                "recordAimSession" => RecordAimSession(req.Payload),
                "clearAimSessions" => ClearAimSessions(),
                "compareAimCurves" => CompareAimCurves(req.Payload),
                "exportAimSessions" => ExportAimSessions(),
                "toggleGameWatcher" => ToggleGameWatcher(req.Payload),
                "saveGameRule" => SaveGameRule(req.Payload),
                "deleteGameRule" => DeleteGameRule(req.Payload),
                "scanRunningProcesses" => new { processes = GameWatcherService.ScanRunningProcessNames() },
                _ => throw new InvalidOperationException($"Unbekannter Befehl: {req.Command}")
            };

            return Serialize(new IpcResponse(reqId, true, data, null));
        }
        catch (Exception ex)
        {
            _logger.Warn("IPC", $"Fehler bei Befehl ({reqId}): {ex.Message}");
            return Serialize(new IpcResponse(reqId, false, null, ex.Message));
        }
    }

    private object BuildBootstrap() => new
    {
        appVersion = "0.2.0",
        devices = _devices,
        selectedDeviceId = _selectedDevice?.Id,
        presets = CurveMathEngine.GetBuiltInPresets(),
        profiles = _vault.ListProfiles(),
        circularity = _circularity.GetSnapshot(),
        lastBenchmark = _lastBenchmark,
        aimSessions = _aimLab.ListSessions(),
        gameWatcher = _gameWatcher.GetStatus(),
        overlay = new { isRunning = _overlay.IsRunning, url = _overlay.OverlayUrl },
        paths = new { profiles = _vault.ProfilesDirectory, reports = _reportsDir, logs = _logger.LogDirectory }
    };

    private object SelectDevice(JsonElement? payload)
    {
        string? id = payload?.TryGetProperty("deviceId", out var p) == true ? p.GetString() : null;
        var found = _devices.FirstOrDefault(d => d.Id == id)
            ?? throw new InvalidOperationException("Gerät nicht gefunden.");
        _selectedDevice = found;
        _input.SetActiveDevice(found.Id, found.XInputSlot ?? 0);
        return new { selectedDevice = found };
    }

    private object RunHardwareAudit()
    {
        if (_selectedDevice is null)
            throw new InvalidOperationException("Kein Controller verbunden.");
        var report = _adapters.RunAuditForDevice(_selectedDevice.VendorId, _selectedDevice.ProductId)
            ?? throw new InvalidOperationException("HID Schnittstelle für Audit nicht erreichbar.");
        _logger.Info("Adapter", $"Read Only Audit ausgeführt für {report.DeviceName} ({report.VidPid}).");
        return report;
    }

    private object StartBenchmark(JsonElement? payload)
    {
        double duration = payload?.TryGetProperty("durationSeconds", out var d) == true ? d.GetDouble() : 10.0;
        string name = _selectedDevice?.Name ?? "Universal Controller";
        string vidPid = _selectedDevice is not null ? $"{_selectedDevice.VidHex}:{_selectedDevice.PidHex}" : "XINPUT";
        _benchmark.Start(duration, name, vidPid, Stopwatch.GetTimestamp());
        _logger.Info("Benchmark", $"Polling Benchmark gestartet ({duration}s) für {name}.");
        return new { running = true, durationSeconds = duration };
    }

    private object StopBenchmark()
    {
        double elapsed = _benchmark.GetElapsedSeconds(Stopwatch.GetTimestamp(), Stopwatch.Frequency);
        _benchmark.Stop();
        var result = _benchmark.BuildResult(elapsed);
        _lastBenchmark = result;
        return result;
    }

    private object ExportBenchmark(JsonElement? payload)
    {
        if (_lastBenchmark is null)
            throw new InvalidOperationException("Noch kein Benchmark Ergebnis vorhanden.");

        string format = payload?.TryGetProperty("format", out var f) == true ? (f.GetString() ?? "csv") : "csv";
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string ext = format.Equals("json", StringComparison.OrdinalIgnoreCase) ? "json" : "csv";
        string path = Path.Combine(_reportsDir, $"PollingBenchmark_{stamp}.{ext}");
        string content = ext == "json"
            ? PollingBenchmarkEngine.ExportJson(_lastBenchmark)
            : PollingBenchmarkEngine.ExportCsv(_lastBenchmark);

        File.WriteAllText(path, content);
        _logger.Info("Benchmark", $"Messbericht exportiert: {path}");
        return new { path };
    }

    private object ResetCircularity()
    {
        _circularity.Reset();
        return _circularity.GetSnapshot();
    }

    private static object EncodeShareCode(JsonElement? payload)
    {
        if (payload is null) throw new InvalidOperationException("Kurvendaten fehlen.");
        var curve = payload.Value.GetProperty("curve").Deserialize<StickCurveConfig>(JsonOpts)
            ?? throw new InvalidOperationException("Ungültige Kurve.");
        string sideStr = payload.Value.TryGetProperty("side", out var s) ? (s.GetString() ?? "R") : "R";
        char side = string.IsNullOrEmpty(sideStr) ? 'R' : sideStr[0];
        return new { code = CurveShareCodec.Encode(curve, side) };
    }

    private static object DecodeShareCode(JsonElement? payload)
    {
        string code = payload?.TryGetProperty("code", out var c) == true ? (c.GetString() ?? "") : "";
        if (!CurveShareCodec.TryDecode(code, out var curve, out string error) || curve is null)
            throw new InvalidOperationException(error);
        return new { curve };
    }

    private object SaveProfile(JsonElement? payload)
    {
        if (payload is null) throw new InvalidOperationException("Profildaten fehlen.");
        var profile = payload.Value.Deserialize<ControllerProfile>(JsonOpts)
            ?? throw new InvalidOperationException("Ungültiges Profilformat.");
        var saved = _vault.SaveProfile(profile);
        return new { saved, profiles = _vault.ListProfiles() };
    }

    private object DeleteProfile(JsonElement? payload)
    {
        string id = payload?.TryGetProperty("id", out var p) == true ? (p.GetString() ?? "") : "";
        bool deleted = _vault.DeleteProfile(id);
        return new { deleted, profiles = _vault.ListProfiles() };
    }

    private object DiffProfiles(JsonElement? payload)
    {
        string idA = payload?.TryGetProperty("idA", out var a) == true ? (a.GetString() ?? "") : "";
        string idB = payload?.TryGetProperty("idB", out var b) == true ? (b.GetString() ?? "") : "";
        var all = _vault.ListProfiles();
        var profA = all.FirstOrDefault(p => p.Id == idA) ?? throw new InvalidOperationException("Profil A nicht gefunden.");
        var profB = all.FirstOrDefault(p => p.Id == idB) ?? throw new InvalidOperationException("Profil B nicht gefunden.");
        return new { diffs = ProfileVaultService.DiffProfiles(profA, profB) };
    }

    private object ToggleOverlay(JsonElement? payload)
    {
        bool enable = payload?.TryGetProperty("enable", out var e) == true && e.GetBoolean();
        if (enable) _overlay.Start(); else _overlay.Stop();
        return new { isRunning = _overlay.IsRunning, url = _overlay.OverlayUrl };
    }

    private object OpenFolder(JsonElement? payload)
    {
        string kind = payload?.TryGetProperty("kind", out var k) == true ? (k.GetString() ?? "reports") : "reports";
        string dir = kind switch
        {
            "profiles" => _vault.ProfilesDirectory,
            "logs" => _logger.LogDirectory,
            _ => _reportsDir
        };
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
        return new { opened = dir };
    }

    private object RecordAimSession(JsonElement? payload)
    {
        if (payload is null) throw new InvalidOperationException("Sitzungsdaten fehlen.");
        var rec = payload.Value.Deserialize<AimSessionRecord>(JsonOpts)
            ?? throw new InvalidOperationException("Ungültige Aim Sitzung.");
        var saved = _aimLab.RecordSession(rec);
        _logger.Info("AimLab", $"Drill gespeichert: {saved.DrillMode} ({saved.CurveName}) -> {saved.TimeOnTargetPercent}% ToT.");
        return new { saved, sessions = _aimLab.ListSessions() };
    }

    private object ClearAimSessions()
    {
        _aimLab.ClearSessions();
        return new { sessions = Array.Empty<AimSessionRecord>() };
    }

    private object CompareAimCurves(JsonElement? payload)
    {
        string curveA = payload?.TryGetProperty("curveA", out var a) == true ? (a.GetString() ?? "") : "";
        string curveB = payload?.TryGetProperty("curveB", out var b) == true ? (b.GetString() ?? "") : "";
        var comparison = AimLabService.CompareCurves(_aimLab.ListSessions(), curveA, curveB);
        return new { comparison };
    }

    private object ExportAimSessions()
    {
        var sessions = _aimLab.ListSessions();
        if (sessions.Count == 0)
            throw new InvalidOperationException("Keine Aim Labor Sitzungen zum Export vorhanden.");

        string path = Path.Combine(_reportsDir, $"AimLabReport_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
        File.WriteAllText(path, AimLabService.ExportCsv(sessions));
        _logger.Info("AimLab", $"Aim Labor CSV exportiert: {path}");
        return new { path };
    }

    private object ToggleGameWatcher(JsonElement? payload)
    {
        bool enable = payload?.TryGetProperty("enable", out var e) == true && e.GetBoolean();
        var status = _gameWatcher.SetEnabled(enable);
        _logger.Info("GameWatcher", enable ? "Spiel Profil Wächter aktiviert." : "Spiel Profil Wächter deaktiviert (0 % Last).");
        return status;
    }

    private object SaveGameRule(JsonElement? payload)
    {
        if (payload is null) throw new InvalidOperationException("Regeldaten fehlen.");
        var rule = payload.Value.Deserialize<GameProfileRule>(JsonOpts)
            ?? throw new InvalidOperationException("Ungültige Spielregel.");
        return _gameWatcher.SaveRule(rule);
    }

    private object DeleteGameRule(JsonElement? payload)
    {
        string id = payload?.TryGetProperty("id", out var p) == true ? (p.GetString() ?? "") : "";
        return _gameWatcher.DeleteRule(id);
    }

    private static string Serialize(object obj) => JsonSerializer.Serialize(obj, JsonOpts);
}
