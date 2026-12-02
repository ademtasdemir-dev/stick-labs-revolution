using System.Globalization;
using System.Text.Json;
using StickLabs.Core.Curves;

namespace StickLabs.Core.Profiles;

public sealed record ControllerProfile(
    int SchemaVersion,
    string Id,
    string Name,
    string DeviceHint,
    IReadOnlyList<string> Tags,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc,
    StickCurveConfig LeftCurve,
    StickCurveConfig RightCurve,
    double LeftTriggerThreshold,
    double RightTriggerThreshold,
    int TargetPollingHz,
    string Notes,
    bool IsAutoBackup = false);

public sealed record ProfileDiffItem(string Field, string ValueA, string ValueB);

public sealed class ProfileVaultService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _profilesDir;

    public ProfileVaultService(string? customDirectory = null)
    {
        _profilesDir = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "StickLabsRevolution",
            "profiles");
        Directory.CreateDirectory(_profilesDir);
        EnsureStarterProfiles();
    }

    public string ProfilesDirectory => _profilesDir;

    public IReadOnlyList<ControllerProfile> ListProfiles()
    {
        var list = new List<ControllerProfile>();
        if (!Directory.Exists(_profilesDir)) return list;

        foreach (string file in Directory.EnumerateFiles(_profilesDir, "*.json"))
        {
            try
            {
                string json = File.ReadAllText(file);
                var profile = JsonSerializer.Deserialize<ControllerProfile>(json, JsonOptions);
                if (profile is not null && profile.SchemaVersion >= 1)
                    list.Add(profile);
            }
            catch
            {
                // Corrupt files are skipped cleanly without crashing the vault
            }
        }

        return list.OrderByDescending(p => p.UpdatedUtc).ToList();
    }

    public ControllerProfile SaveProfile(ControllerProfile profile)
    {
        string safeId = SanitizeId(string.IsNullOrWhiteSpace(profile.Id) ? Guid.NewGuid().ToString("N")[..12] : profile.Id);
        var updated = profile with
        {
            SchemaVersion = 1,
            Id = safeId,
            UpdatedUtc = DateTimeOffset.UtcNow
        };

        string targetPath = Path.Combine(_profilesDir, $"{safeId}.json");
        string tempPath = targetPath + ".tmp";

        string json = JsonSerializer.Serialize(updated, JsonOptions);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, targetPath, overwrite: true);
        return updated;
    }

    public bool DeleteProfile(string id)
    {
        string path = Path.Combine(_profilesDir, $"{SanitizeId(id)}.json");
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    public ControllerProfile CreatePreWriteBackup(ControllerProfile activeProfile, string deviceName)
    {
        var backup = activeProfile with
        {
            Id = $"bak_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss}",
            Name = $"Backup {deviceName} ({DateTime.Now:dd.MM HH:mm})",
            IsAutoBackup = true,
            Tags = ["AutoBackup", deviceName],
            CreatedUtc = DateTimeOffset.UtcNow,
            UpdatedUtc = DateTimeOffset.UtcNow
        };
        return SaveProfile(backup);
    }

    public static IReadOnlyList<ProfileDiffItem> DiffProfiles(ControllerProfile a, ControllerProfile b)
    {
        var diffs = new List<ProfileDiffItem>();
        void Check(string label, string va, string vb)
        {
            if (!string.Equals(va, vb, StringComparison.Ordinal))
                diffs.Add(new ProfileDiffItem(label, va, vb));
        }

        Check("Linker Stick Kurve", a.LeftCurve.Name, b.LeftCurve.Name);
        Check("Linker Stick Innentotzone", FmtPct(a.LeftCurve.InnerDeadzone), FmtPct(b.LeftCurve.InnerDeadzone));
        Check("Linker Stick Außengrenze", FmtPct(a.LeftCurve.OuterDeadzone), FmtPct(b.LeftCurve.OuterDeadzone));
        Check("Rechter Stick Kurve", a.RightCurve.Name, b.RightCurve.Name);
        Check("Rechter Stick Innentotzone", FmtPct(a.RightCurve.InnerDeadzone), FmtPct(b.RightCurve.InnerDeadzone));
        Check("Rechter Stick Außengrenze", FmtPct(a.RightCurve.OuterDeadzone), FmtPct(b.RightCurve.OuterDeadzone));
        Check("Rechter Stick Share Code", CurveShareCodec.Encode(a.RightCurve, 'R'), CurveShareCodec.Encode(b.RightCurve, 'R'));
        Check("Linker Trigger Auslösepunkt", FmtPct(a.LeftTriggerThreshold), FmtPct(b.LeftTriggerThreshold));
        Check("Rechter Trigger Auslösepunkt", FmtPct(a.RightTriggerThreshold), FmtPct(b.RightTriggerThreshold));
        Check("Ziel Polling Rate", $"{a.TargetPollingHz} Hz", $"{b.TargetPollingHz} Hz");
        return diffs;
    }

    private void EnsureStarterProfiles()
    {
        if (Directory.EnumerateFiles(_profilesDir, "*.json").Any()) return;

        var presets = CurveMathEngine.GetBuiltInPresets();
        var linear = presets[0];
        var dynamicS2 = presets[1];
        var precision = presets[2];

        SaveProfile(new ControllerProfile(
            1, "starter_warzone_8k", "FPS Dynamic 8K (Referenz)", "GameSir G7 Pro 8K",
            ["FPS", "8000Hz", "Dynamic"], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            linear, dynamicS2, 12.0, 10.0, 8000,
            "Ausgewogenes Startprofil: linearer linker Stick für direktes Strafen, Dynamic S2 rechts für feines Micro Aim."));

        SaveProfile(new ControllerProfile(
            1, "starter_precision", "Präzision Linear", "Universal",
            ["Linear", "Turnier"], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            linear, precision, 15.0, 15.0, 1000,
            "Rohdaten orientiertes Profil mit sanfter Mikrobewegung nahe der Mitte."));
    }

    private static string FmtPct(double v) => v.ToString("0.0", CultureInfo.InvariantCulture) + " %";

    private static string SanitizeId(string raw) =>
        new(raw.Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').Take(48).ToArray());
}
