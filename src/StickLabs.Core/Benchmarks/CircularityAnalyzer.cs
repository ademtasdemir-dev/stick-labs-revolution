namespace StickLabs.Core.Benchmarks;

public sealed record CircularityAuditSnapshot(
    double LeftErrorPercent,
    double RightErrorPercent,
    int LeftSectorsCovered,
    int RightSectorsCovered,
    double LeftRestDriftPercent,
    double RightRestDriftPercent,
    double RecommendedLeftDeadzone,
    double RecommendedRightDeadzone,
    IReadOnlyList<double> LeftSectorMaxRadius,
    IReadOnlyList<double> RightSectorMaxRadius);

/// <summary>
/// Tracks 360-degree angular stick outer reach (72 x 5-degree bins) and rest drift vectors.
/// </summary>
public sealed class CircularityAnalyzer
{
    public const int SectorCount = 72;
    private readonly double[] _leftSectors = new double[SectorCount];
    private readonly double[] _rightSectors = new double[SectorCount];
    private double _leftMaxDrift;
    private double _rightMaxDrift;
    private readonly object _sync = new();

    public void Reset()
    {
        lock (_sync)
        {
            Array.Clear(_leftSectors);
            Array.Clear(_rightSectors);
            _leftMaxDrift = 0;
            _rightMaxDrift = 0;
        }
    }

    public void Update(double lx, double ly, double rx, double ry)
    {
        lock (_sync)
        {
            UpdateStick(lx, ly, _leftSectors, ref _leftMaxDrift);
            UpdateStick(rx, ry, _rightSectors, ref _rightMaxDrift);
        }
    }

    private static void UpdateStick(double x, double y, double[] sectors, ref double maxDrift)
    {
        double mag = Math.Sqrt(x * x + y * y);
        // Track idle drift while stick is near center (< 12%)
        if (mag < 0.12 && mag > maxDrift)
            maxDrift = mag;

        // Track outer circularity sweep when stick pushed near edge (> 65%)
        if (mag >= 0.65)
        {
            double angle = Math.Atan2(y, x) * (180.0 / Math.PI);
            if (angle < 0) angle += 360.0;
            int bin = (int)(angle / (360.0 / SectorCount)) % SectorCount;
            if (mag > sectors[bin])
                sectors[bin] = mag;
        }
    }

    public CircularityAuditSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            (double lErr, int lCov) = ComputeError(_leftSectors);
            (double rErr, int rCov) = ComputeError(_rightSectors);

            double lDriftPct = Math.Round(_leftMaxDrift * 100.0, 2);
            double rDriftPct = Math.Round(_rightMaxDrift * 100.0, 2);

            double recLeft = RecommendDeadzone(lDriftPct);
            double recRight = RecommendDeadzone(rDriftPct);

            return new CircularityAuditSnapshot(
                Math.Round(lErr, 2),
                Math.Round(rErr, 2),
                lCov,
                rCov,
                lDriftPct,
                rDriftPct,
                recLeft,
                recRight,
                _leftSectors.Select(v => Math.Round(v, 4)).ToArray(),
                _rightSectors.Select(v => Math.Round(v, 4)).ToArray());
        }
    }

    private static (double ErrorPct, int Covered) ComputeError(double[] sectors)
    {
        double sumErr = 0;
        int count = 0;
        foreach (double r in sectors)
        {
            if (r > 0.01)
            {
                sumErr += Math.Abs(r - 1.0);
                count++;
            }
        }
        return count == 0 ? (0.0, 0) : ((sumErr / count) * 100.0, count);
    }

    private static double RecommendDeadzone(double driftPct)
    {
        // Add safety margin +0.8%, round up to 0.5% increments, minimum 1.5%
        double raw = Math.Max(1.5, driftPct + 0.8);
        return Math.Clamp(Math.Ceiling(raw * 2.0) / 2.0, 1.5, 25.0);
    }
}
