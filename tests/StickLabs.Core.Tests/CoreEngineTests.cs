using StickLabs.Adapters;
using StickLabs.Core.AimLab;
using StickLabs.Core.Benchmarks;
using StickLabs.Core.Curves;
using StickLabs.Core.GameWatcher;
using StickLabs.Core.Profiles;
using Xunit;

namespace StickLabs.Core.Tests;

public sealed class CoreEngineTests
{
    [Fact]
    public void CurveEvaluation_IsMonotonicAndRespectsBoundaries()
    {
        foreach (var preset in CurveMathEngine.GetBuiltInPresets())
        {
            Assert.Equal(0.0, CurveMathEngine.EvaluateCurve(0.0, preset), 6);
            Assert.Equal(1.0, CurveMathEngine.EvaluateCurve(1.0, preset), 6);

            double prev = 0.0;
            for (int i = 1; i <= 100; i++)
            {
                double cur = CurveMathEngine.EvaluateCurve(i / 100.0, preset);
                Assert.True(cur >= prev - 1e-6, $"Curve {preset.Name} dropped at {i}%: {prev} -> {cur}");
                prev = cur;
            }
        }
    }

    [Fact]
    public void TransformStick_AppliesInnerAndOuterDeadzone()
    {
        var cfg = new StickCurveConfig(
            "Linear",
            [new(0, 0), new(100, 100)],
            InnerDeadzone: 10.0,
            OuterDeadzone: 90.0,
            AntiDeadzone: 0.0,
            UseCubicSpline: false);

        var inside = CurveMathEngine.TransformStick(0.05, 0.05, cfg);
        Assert.Equal(0.0, inside.OutMagnitude, 6);

        var mid = CurveMathEngine.TransformStick(0.50, 0.0, cfg);
        Assert.InRange(mid.OutMagnitude, 0.49, 0.51);

        var outer = CurveMathEngine.TransformStick(0.95, 0.0, cfg);
        Assert.Equal(1.0, outer.OutMagnitude, 6);
    }

    [Fact]
    public void ShareCode_RoundTripAndCrcValidation()
    {
        var original = CurveMathEngine.GetBuiltInPresets()[1]; // Dynamic S2
        string code = CurveShareCodec.Encode(original, 'R');

        Assert.StartsWith("SLR1:R|", code);
        Assert.True(CurveShareCodec.TryDecode(code, out var decoded, out string err), err);
        Assert.NotNull(decoded);
        Assert.Equal(original.InnerDeadzone, decoded!.InnerDeadzone, 1);
        Assert.Equal(original.OuterDeadzone, decoded.OuterDeadzone, 1);
        Assert.Equal(original.Points.Count, decoded.Points.Count);

        // Tamper one character -> must fail CRC16 check
        string tampered = code[..^1] + (code[^1] == 'A' ? 'B' : 'A');
        Assert.False(CurveShareCodec.TryDecode(tampered, out _, out string crcErr));
        Assert.Contains("Prüfsummenfehler", crcErr);
    }

    [Fact]
    public void PollingBenchmarkEngine_Handles8000HzWithAccuratePercentiles()
    {
        const double qpcFreq = 10_000_000.0; // 10 MHz typical Windows QPC
        const long stepTicks8k = 1250; // 0.125 ms = 8000 Hz
        var engine = new PollingBenchmarkEngine(maxCapacity: 50_000);

        long t = 1_000_000;
        engine.Start(5.0, "GameSir G7 Pro 8K", "0x3537:0x10B7", t);

        // Simulate ~40,000 packets (~5s at 8000 Hz) with 2% spikes at 0.25 ms
        // -> P95 must remain 0.125 ms while P99 must detect the 0.25 ms spikes
        for (int i = 1; i <= 40_000; i++)
        {
            long delta = (i % 50 == 0) ? 2500 : stepTicks8k;
            t += delta;
            if (engine.RecordSample(t, qpcFreq)) break;
        }

        var result = engine.BuildResult(5.0);
        Assert.True(result.SampleCount >= 38_000);
        Assert.InRange(result.AverageHz, 7700.0, 8050.0);
        Assert.InRange(result.AverageIntervalMs, 0.124, 0.132);
        Assert.InRange(result.P95IntervalMs, 0.124, 0.126);
        Assert.InRange(result.P99IntervalMs, 0.24, 0.26);
        Assert.True(result.StabilityScorePercent >= 97.0);

        string csv = PollingBenchmarkEngine.ExportCsv(result);
        Assert.Contains("AverageHz,", csv);
        string json = PollingBenchmarkEngine.ExportJson(result);
        Assert.Contains("\"AverageHz\":", json);
    }

    [Fact]
    public void CircularityAnalyzer_ComputesErrorAndDeadzoneRecommendation()
    {
        var analyzer = new CircularityAnalyzer();
        // Rest drift of 2.1%
        analyzer.Update(0.021, 0.0, 0.015, 0.0);

        // Sweep perfect unit circle across all 72 sectors
        for (int deg = 0; deg < 360; deg += 2)
        {
            double rad = deg * Math.PI / 180.0;
            analyzer.Update(Math.Cos(rad), Math.Sin(rad), Math.Cos(rad) * 1.05, Math.Sin(rad) * 1.05);
        }

        var snap = analyzer.GetSnapshot();
        Assert.Equal(72, snap.LeftSectorsCovered);
        Assert.InRange(snap.LeftErrorPercent, 0.0, 0.1);
        Assert.InRange(snap.RightErrorPercent, 4.5, 5.5);
        Assert.Equal(2.1, snap.LeftRestDriftPercent, 1);
        Assert.Equal(3.0, snap.RecommendedLeftDeadzone, 1); // 2.1 + 0.8 = 2.9 -> ceil to 3.0%
    }

    [Fact]
    public void ProfileVault_AtomicSaveBackupDiffAndDelete()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "StickLabsTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var vault = new ProfileVaultService(tempDir);
            var initial = vault.ListProfiles();
            Assert.True(initial.Count >= 2);

            var custom = initial[0] with
            {
                Id = "test_custom_1",
                Name = "Test Custom",
                RightTriggerThreshold = 7.0
            };
            var saved = vault.SaveProfile(custom);
            Assert.Equal("test_custom_1", saved.Id);

            var backup = vault.CreatePreWriteBackup(saved, "GameSir G7 Pro 8K");
            Assert.True(backup.IsAutoBackup);

            var diffs = ProfileVaultService.DiffProfiles(initial[0], saved);
            Assert.Contains(diffs, d => d.Field.Contains("Rechter Trigger"));

            Assert.True(vault.DeleteProfile("test_custom_1"));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void AimLabService_RecordsComparesAndExportsSessions()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "StickLabsAimTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var svc = new AimLabService(tempDir);
            svc.RecordSession(new AimSessionRecord(
                "", DateTimeOffset.UtcNow, "SmoothTrack", 20, "Linear Pro", "SLR1:A", 4.5,
                68.5, 19.2, 3.1, 14.0, 6, 1200));
            svc.RecordSession(new AimSessionRecord(
                "", DateTimeOffset.UtcNow, "SmoothTrack", 20, "Dynamic S2", "SLR1:B", 4.5,
                77.0, 14.4, 4.8, 9.0, 3, 1200));

            var sessions = svc.ListSessions();
            Assert.Equal(2, sessions.Count);

            var cmp = AimLabService.CompareCurves(sessions, "Linear Pro", "Dynamic S2");
            Assert.NotNull(cmp);
            Assert.Equal(8.5, cmp!.DeltaTimeOnTargetPercent, 1);
            Assert.Equal(-4.8, cmp.DeltaErrorPx, 1);
            Assert.Contains("Dynamic S2 liegt vorn", cmp.WinnerSummary);

            string csv = AimLabService.ExportCsv(sessions);
            Assert.Contains("TimeOnTargetPercent", csv);
            Assert.Contains("Dynamic S2", csv);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void GameWatcherService_DefaultsOffDetectsProcessesAndTracksPlaytime()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "StickLabsWatcherTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            using var watcher = new GameWatcherService(tempDir);
            Assert.False(watcher.IsEnabled);
            Assert.True(watcher.GetStatus().Rules.Count >= 2);

            GameProfileRule? detectedEvent = null;
            watcher.ActiveGameChanged += r => detectedEvent = r;

            var match = watcher.EvaluateRunningProcesses(["explorer.exe", "cod.exe"], elapsedMinutes: 1.5);
            Assert.NotNull(match);
            Assert.Equal("rule_cod", match!.Id);
            Assert.Equal(1.5, match.TotalPlaytimeMinutes, 2);
            Assert.NotNull(detectedEvent);

            var afterAdd = watcher.SaveRule(new GameProfileRule("", "Warzone Custom", "mw3.exe", "starter_precision", true, 0, null));
            Assert.Contains(afterAdd.Rules, r => r.ProcessName == "mw3");

            string newId = afterAdd.Rules.First(r => r.ProcessName == "mw3").Id;
            var afterDel = watcher.DeleteRule(newId);
            Assert.DoesNotContain(afterDel.Rules, r => r.Id == newId);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void GameSir8KProtocol_EncodesDecodesPacketsDeadzonesAnd5PtCurves()
    {
        // Read & Write 64-byte framing
        byte[] readPkt = GameSirG7Pro8KProtocol.BuildReadPacket(1, GameSirG7Pro8KProtocol.RegPollRate, 1);
        Assert.Equal(64, readPkt.Length);
        Assert.Equal(0x0F, readPkt[0]);
        Assert.Equal(0x04, readPkt[1]);
        Assert.Equal(0x01, readPkt[2]);
        Assert.Equal(0x00, readPkt[3]);
        Assert.Equal(0x2E, readPkt[4]);
        Assert.Equal(0x01, readPkt[5]);

        byte[] replyPkt = (byte[])readPkt.Clone();
        replyPkt[6] = 0x05; // 8000 Hz
        Assert.True(GameSirG7Pro8KProtocol.TryParseReadReply(replyPkt, 1, 0x002E, 1, out byte[] pollData));
        Assert.Equal(8000, GameSirG7Pro8KProtocol.DecodePollingRate(pollData[0]));
        Assert.Equal(5, GameSirG7Pro8KProtocol.EncodePollingRate(8000));

        // 16-bit Big Endian percent*10 deadzone roundtrip
        byte[] dz = GameSirG7Pro8KProtocol.EncodeDeadzoneWide(2.5);
        Assert.Equal(new byte[] { 0x00, 0x19 }, dz); // 25 = 0x0019
        Assert.Equal(2.5, GameSirG7Pro8KProtocol.DecodeDeadzoneWide(dz[0], dz[1]), 1);

        byte[] dzMax = GameSirG7Pro8KProtocol.EncodeDeadzoneWide(98.5);
        Assert.Equal(98.5, GameSirG7Pro8KProtocol.DecodeDeadzoneWide(dzMax[0], dzMax[1]), 1);

        // 14-byte 5-point stick curve roundtrip
        var dynS2 = CurveMathEngine.GetBuiltInPresets()[1];
        byte[] curveBytes = GameSirG7Pro8KProtocol.EncodeStickCurve5Pt(dynS2);
        Assert.Equal(14, curveBytes.Length);
        Assert.Equal(0x03, curveBytes[0]);
        Assert.Equal(0x64, curveBytes[1]);

        var decoded = GameSirG7Pro8KProtocol.DecodeStickCurve5Pt(curveBytes, 2.5, 98.5, 0.0, "Decoded");
        Assert.Equal(7, decoded.Points.Count); // 0 + 5 interior + 100
        Assert.Equal(2.5, decoded.InnerDeadzone, 1);
    }
}
