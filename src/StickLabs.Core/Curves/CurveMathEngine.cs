using System.Globalization;
using System.Text;

namespace StickLabs.Core.Curves;

public sealed record CurvePoint(double X, double Y);

public sealed record StickCurveConfig(
    string Name,
    IReadOnlyList<CurvePoint> Points,
    double InnerDeadzone = 2.0,
    double OuterDeadzone = 99.0,
    double AntiDeadzone = 0.0,
    bool UseCubicSpline = true);

public static class CurveMathEngine
{
    public static IReadOnlyList<StickCurveConfig> GetBuiltInPresets() =>
    [
        new StickCurveConfig(
            "Linear Pro",
            [new(0, 0), new(25, 25), new(50, 50), new(75, 75), new(100, 100)],
            InnerDeadzone: 2.0, OuterDeadzone: 99.0, AntiDeadzone: 0.0, UseCubicSpline: false),
        new StickCurveConfig(
            "Dynamic S2",
            [new(0, 0), new(22, 14), new(50, 54), new(76, 84), new(100, 100)],
            InnerDeadzone: 2.5, OuterDeadzone: 98.5, AntiDeadzone: 0.0, UseCubicSpline: true),
        new StickCurveConfig(
            "Precision Micro",
            [new(0, 0), new(25, 12), new(50, 34), new(78, 72), new(100, 100)],
            InnerDeadzone: 2.0, OuterDeadzone: 99.0, AntiDeadzone: 0.0, UseCubicSpline: true),
        new StickCurveConfig(
            "Aggressive Snap",
            [new(0, 0), new(20, 28), new(48, 66), new(75, 90), new(100, 100)],
            InnerDeadzone: 2.0, OuterDeadzone: 98.0, AntiDeadzone: 0.0, UseCubicSpline: true),
        new StickCurveConfig(
            "Classic Exponential",
            [new(0, 0), new(25, 9), new(50, 28), new(75, 60), new(100, 100)],
            InnerDeadzone: 3.0, OuterDeadzone: 99.0, AntiDeadzone: 0.0, UseCubicSpline: true)
    ];

    public static IReadOnlyList<CurvePoint> NormalizePoints(IReadOnlyList<CurvePoint> rawPoints)
    {
        var sorted = rawPoints
            .Select(p => new CurvePoint(Math.Clamp(p.X, 0.0, 100.0), Math.Clamp(p.Y, 0.0, 100.0)))
            .OrderBy(p => p.X)
            .ToList();

        if (sorted.Count == 0)
            return [new(0, 0), new(100, 100)];

        if (sorted[0].X > 0.001)
            sorted.Insert(0, new CurvePoint(0, 0));
        else
            sorted[0] = new CurvePoint(0, 0);

        if (sorted[^1].X < 99.999)
            sorted.Add(new CurvePoint(100, 100));
        else
            sorted[^1] = new CurvePoint(100, 100);

        // Enforce strictly increasing X and monotonic non-decreasing Y for safe aim feel
        var cleaned = new List<CurvePoint>(sorted.Count) { sorted[0] };
        for (int i = 1; i < sorted.Count; i++)
        {
            var prev = cleaned[^1];
            var cur = sorted[i];
            if (cur.X - prev.X < 0.5 && i < sorted.Count - 1)
                continue;
            double safeY = Math.Max(prev.Y, cur.Y);
            cleaned.Add(new CurvePoint(cur.X, safeY));
        }

        cleaned[^1] = new CurvePoint(100, 100);
        return cleaned;
    }

    /// <summary>
    /// Evaluates normalized input magnitude [0..1] to output magnitude [0..1]
    /// using Fritsch-Carlson monotonic cubic Hermite interpolation (or piecewise linear).
    /// </summary>
    public static double EvaluateCurve(double input01, StickCurveConfig config)
    {
        double xNorm = Math.Clamp(input01, 0.0, 1.0);
        if (xNorm <= 0.0) return 0.0;
        if (xNorm >= 1.0) return 1.0;

        var pts = NormalizePoints(config.Points);
        double x = xNorm * 100.0;

        int seg = 0;
        for (int i = 0; i < pts.Count - 1; i++)
        {
            if (x >= pts[i].X && x <= pts[i + 1].X)
            {
                seg = i;
                break;
            }
        }

        var p0 = pts[seg];
        var p1 = pts[seg + 1];
        double h = p1.X - p0.X;
        if (h <= 1e-6) return Math.Clamp(p1.Y / 100.0, 0.0, 1.0);

        double t = (x - p0.X) / h;

        if (!config.UseCubicSpline || pts.Count < 3)
        {
            double yLin = p0.Y + (p1.Y - p0.Y) * t;
            return Math.Clamp(yLin / 100.0, 0.0, 1.0);
        }

        // Fritsch-Carlson monotonic tangents
        int n = pts.Count;
        var deltas = new double[n - 1];
        for (int i = 0; i < n - 1; i++)
        {
            double dx = pts[i + 1].X - pts[i].X;
            deltas[i] = dx > 1e-6 ? (pts[i + 1].Y - pts[i].Y) / dx : 0.0;
        }

        var m = new double[n];
        m[0] = deltas[0];
        m[n - 1] = deltas[n - 2];
        for (int i = 1; i < n - 1; i++)
        {
            if (deltas[i - 1] * deltas[i] <= 0.0)
                m[i] = 0.0;
            else
                m[i] = (deltas[i - 1] + deltas[i]) * 0.5;
        }

        for (int i = 0; i < n - 1; i++)
        {
            if (Math.Abs(deltas[i]) < 1e-9)
            {
                m[i] = 0.0;
                m[i + 1] = 0.0;
            }
            else
            {
                double a = m[i] / deltas[i];
                double b = m[i + 1] / deltas[i];
                double s = a * a + b * b;
                if (s > 9.0)
                {
                    double tau = 3.0 / Math.Sqrt(s);
                    m[i] = tau * a * deltas[i];
                    m[i + 1] = tau * b * deltas[i];
                }
            }
        }

        double t2 = t * t;
        double t3 = t2 * t;
        double h00 = 2 * t3 - 3 * t2 + 1;
        double h10 = t3 - 2 * t2 + t;
        double h01 = -2 * t3 + 3 * t2;
        double h11 = t3 - t2;

        double yVal = h00 * p0.Y + h10 * h * m[seg] + h01 * p1.Y + h11 * h * m[seg + 1];
        return Math.Clamp(yVal / 100.0, 0.0, 1.0);
    }

    public static (double OutX, double OutY, double OutMagnitude) TransformStick(
        double rawX, double rawY, StickCurveConfig config)
    {
        double mag = Math.Sqrt(rawX * rawX + rawY * rawY);
        double inner = Math.Clamp(config.InnerDeadzone, 0.0, 45.0) / 100.0;
        double outer = Math.Clamp(config.OuterDeadzone, 55.0, 100.0) / 100.0;
        double anti = Math.Clamp(config.AntiDeadzone, 0.0, 35.0) / 100.0;

        if (mag <= inner || outer <= inner)
            return (0.0, 0.0, 0.0);

        double normalized = Math.Clamp((mag - inner) / (outer - inner), 0.0, 1.0);
        double curved = EvaluateCurve(normalized, config);
        double outMag = anti + curved * (1.0 - anti);
        outMag = Math.Clamp(outMag, 0.0, 1.0);

        double scale = outMag / mag;
        return (Math.Clamp(rawX * scale, -1.0, 1.0), Math.Clamp(rawY * scale, -1.0, 1.0), outMag);
    }

    public static double[] SampleCurveLut(StickCurveConfig config, int steps = 101)
    {
        int count = Math.Max(2, steps);
        var lut = new double[count];
        for (int i = 0; i < count; i++)
        {
            double x = i / (double)(count - 1);
            lut[i] = Math.Round(EvaluateCurve(x, config) * 100.0, 2);
        }
        return lut;
    }
}

public static class CurveShareCodec
{
    private const string Prefix = "SLR1:";

    public static string Encode(StickCurveConfig config, char side = 'R')
    {
        var pts = CurveMathEngine.NormalizePoints(config.Points);
        var innerPts = pts.Where(p => p.X > 0.001 && p.X < 99.999)
            .Select(p => $"{Math.Round(p.X, 1).ToString("0.#", CultureInfo.InvariantCulture)}:{Math.Round(p.Y, 1).ToString("0.#", CultureInfo.InvariantCulture)}");

        string cleanName = new string(config.Name
            .Where(c => char.IsLetterOrDigit(c) || c == '_')
            .Take(12)
            .ToArray());
        if (string.IsNullOrEmpty(cleanName)) cleanName = "CUSTOM";

        string splineFlag = config.UseCubicSpline ? "C" : "L";
        string dzPart = string.Format(
            CultureInfo.InvariantCulture,
            "DZ{0:0.#}/{1:0.#}/{2:0.#}",
            config.InnerDeadzone,
            config.OuterDeadzone,
            config.AntiDeadzone);

        string payload = $"{char.ToUpperInvariant(side)}|{cleanName}|{splineFlag}|{dzPart}|{string.Join(",", innerPts)}";
        string checksum = ComputeCrc16Hex(payload);
        return $"{Prefix}{payload}#{checksum}";
    }

    public static bool TryDecode(string code, out StickCurveConfig? config, out string error)
    {
        config = null;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(code))
        {
            error = "Leerer Share Code.";
            return false;
        }

        string trimmed = code.Trim();
        if (!trimmed.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            error = "Ungültiges Präfix (erwartet SLR1:).";
            return false;
        }

        int hashIdx = trimmed.LastIndexOf('#');
        if (hashIdx <= Prefix.Length || hashIdx >= trimmed.Length - 1)
        {
            error = "Fehlende Prüfsumme im Share Code.";
            return false;
        }

        string payload = trimmed[Prefix.Length..hashIdx];
        string providedHash = trimmed[(hashIdx + 1)..].ToUpperInvariant();
        string expectedHash = ComputeCrc16Hex(payload);

        if (!string.Equals(providedHash, expectedHash, StringComparison.Ordinal))
        {
            error = $"Prüfsummenfehler (erwartet {expectedHash}, erhalten {providedHash}).";
            return false;
        }

        string[] parts = payload.Split('|');
        if (parts.Length != 5)
        {
            error = "Ungültiges Share Code Format.";
            return false;
        }

        string name = parts[1];
        bool useCubic = parts[2].Equals("C", StringComparison.OrdinalIgnoreCase);

        if (!parts[3].StartsWith("DZ", StringComparison.OrdinalIgnoreCase))
        {
            error = "Ungültiger Totzonen Block.";
            return false;
        }

        string[] dzVals = parts[3][2..].Split('/');
        if (dzVals.Length != 3 ||
            !double.TryParse(dzVals[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double innerDz) ||
            !double.TryParse(dzVals[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double outerDz) ||
            !double.TryParse(dzVals[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double antiDz))
        {
            error = "Totzonenwerte konnten nicht gelesen werden.";
            return false;
        }

        var points = new List<CurvePoint> { new(0, 0) };
        if (!string.IsNullOrWhiteSpace(parts[4]))
        {
            foreach (string pair in parts[4].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] xy = pair.Split(':');
                if (xy.Length != 2 ||
                    !double.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ||
                    !double.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y))
                {
                    error = $"Ungültiger Kurvenpunkt: {pair}";
                    return false;
                }
                points.Add(new CurvePoint(x, y));
            }
        }
        points.Add(new CurvePoint(100, 100));

        config = new StickCurveConfig(
            name,
            CurveMathEngine.NormalizePoints(points),
            Math.Clamp(innerDz, 0.0, 45.0),
            Math.Clamp(outerDz, 55.0, 100.0),
            Math.Clamp(antiDz, 0.0, 35.0),
            useCubic);
        return true;
    }

    private static string ComputeCrc16Hex(string text)
    {
        byte[] data = Encoding.UTF8.GetBytes(text);
        ushort crc = 0xFFFF;
        foreach (byte b in data)
        {
            crc ^= (ushort)(b << 8);
            for (int i = 0; i < 8; i++)
            {
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
            }
        }
        return crc.ToString("X4", CultureInfo.InvariantCulture);
    }
}
