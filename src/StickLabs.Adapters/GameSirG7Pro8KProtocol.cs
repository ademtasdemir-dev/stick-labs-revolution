using StickLabs.Core.Curves;

namespace StickLabs.Adapters;

/// <summary>
/// Clean-room binary protocol codec for GameSir G7 Pro 8K PC (USB VID 0x3537, PIDs 0x10B7/10B9/10C7/etc.).
/// Based on publicly documented open-source 64-byte HID register map (UsagePage 0xFFF0, Report ID 0x0F).
/// </summary>
public static class GameSirG7Pro8KProtocol
{
    public const byte ReportIdCommand = 0x0F;
    public const byte CmdWriteReg = 0x03;
    public const byte CmdReadReg = 0x04;
    public const byte CmdHeartbeat = 0xF2;
    public const int PacketSize = 64;
    public const int MaxChunkData = 48;

    // Verified G7 Pro 8K PC Register Addresses (within Profile Bank 1..4)
    public const ushort RegPollRate = 0x002E;      // 1 byte: 0=250, 1=500, 2=1000, 3=2000, 4=4000, 5=8000 Hz
    public const ushort RegLtDzMin = 0x0357;       // 2 bytes BE (percent * 10, 0..1000)
    public const ushort RegLtDzMax = 0x0359;       // 2 bytes BE
    public const ushort RegRtDzMin = 0x0377;       // 2 bytes BE (LT + 0x20)
    public const ushort RegRtDzMax = 0x0379;       // 2 bytes BE

    public const ushort RegLsTraj = 0x0395;        // 1 byte: 0=Circle, 1=Raw
    public const ushort RegLsDzMin = 0x0397;       // 2 bytes BE (percent * 10)
    public const ushort RegLsDzMax = 0x0399;       // 2 bytes BE
    public const ushort RegLsAdzMin = 0x039B;      // 2 bytes BE
    public const ushort RegLsAdzMax = 0x039D;      // 2 bytes BE
    public const ushort RegLsCurve = 0x03A0;       // 14 bytes: [type, 0x64, 0x00, 0x00, 5 * (x,y in 0..255)]

    public const ushort RegRsTraj = 0x03B9;        // LS + 0x24
    public const ushort RegRsDzMin = 0x03BB;
    public const ushort RegRsDzMax = 0x03BD;
    public const ushort RegRsAdzMin = 0x03BF;
    public const ushort RegRsAdzMax = 0x03C1;
    public const ushort RegRsCurve = 0x03C4;       // 14 bytes

    public static readonly int[] SupportedPollingRates = [250, 500, 1000, 2000, 4000, 8000];

    public static byte[] BuildHeartbeatPacket()
    {
        var pkt = new byte[PacketSize];
        pkt[0] = ReportIdCommand;
        pkt[1] = CmdHeartbeat;
        return pkt;
    }

    public static byte[] BuildReadPacket(byte bank, ushort addr, byte length)
    {
        if (bank < 1 || bank > 4) throw new ArgumentOutOfRangeException(nameof(bank), "Bank muss 1..4 sein.");
        if (length == 0 || length > MaxChunkData) throw new ArgumentOutOfRangeException(nameof(length), "Länge muss 1..48 Bytes sein.");

        var pkt = new byte[PacketSize];
        pkt[0] = ReportIdCommand;
        pkt[1] = CmdReadReg;
        pkt[2] = bank;
        pkt[3] = (byte)((addr >> 8) & 0xFF);
        pkt[4] = (byte)(addr & 0xFF);
        pkt[5] = length;
        return pkt;
    }

    public static byte[] BuildWritePacket(byte bank, ushort addr, ReadOnlySpan<byte> data)
    {
        if (bank < 1 || bank > 4) throw new ArgumentOutOfRangeException(nameof(bank), "Bank muss 1..4 sein.");
        if (data.Length == 0 || data.Length > MaxChunkData) throw new ArgumentOutOfRangeException(nameof(data), "Chunk muss 1..48 Bytes sein.");

        var pkt = new byte[PacketSize];
        pkt[0] = ReportIdCommand;
        pkt[1] = CmdWriteReg;
        pkt[2] = bank;
        pkt[3] = (byte)((addr >> 8) & 0xFF);
        pkt[4] = (byte)(addr & 0xFF);
        pkt[5] = (byte)data.Length;
        data.CopyTo(pkt.AsSpan(6));
        return pkt;
    }

    public static bool TryParseReadReply(ReadOnlySpan<byte> pkt, byte expectedBank, ushort expectedAddr, byte expectedLen, out byte[] data)
    {
        data = [];
        if (pkt.Length < 6 + expectedLen) return false;
        if (pkt[0] != ReportIdCommand) return false;
        if (pkt[1] != CmdReadReg) return false;
        if (pkt[2] != expectedBank) return false;
        ushort addr = (ushort)((pkt[3] << 8) | pkt[4]);
        if (addr != expectedAddr) return false;
        if (pkt[5] < expectedLen) return false;

        data = pkt.Slice(6, expectedLen).ToArray();
        return true;
    }

    public static byte[] EncodeDeadzoneWide(double percent)
    {
        int scaled = (int)Math.Round(Math.Clamp(percent, 0.0, 100.0) * 10.0);
        return [(byte)((scaled >> 8) & 0xFF), (byte)(scaled & 0xFF)];
    }

    public static double DecodeDeadzoneWide(byte hi, byte lo)
    {
        int scaled = (hi << 8) | lo;
        return Math.Round(Math.Clamp(scaled / 10.0, 0.0, 100.0), 1);
    }

    public static byte EncodePollingRate(int hz)
    {
        return hz switch
        {
            <= 250 => 0,
            <= 500 => 1,
            <= 1000 => 2,
            <= 2000 => 3,
            <= 4000 => 4,
            _ => 5
        };
    }

    public static int DecodePollingRate(byte code) =>
        code < SupportedPollingRates.Length ? SupportedPollingRates[code] : 1000;

    /// <summary>
    /// Encodes a StickCurveConfig into the 14-byte G7 Pro 8K 5-point custom curve block:
    /// [0x03 (Custom), 0x64 (100% intensity), 0x00, 0x00, x0,y0, x1,y1, x2,y2, x3,y3, x4,y4] (each 0..255).
    /// </summary>
    public static byte[] EncodeStickCurve5Pt(StickCurveConfig curve)
    {
        var block = new byte[14];
        block[0] = 0x03; // Custom curve
        block[1] = 0x64; // Intensity 100
        block[2] = 0x00;
        block[3] = 0x00;

        // Sample 5 evenly spaced interior anchors from the smooth monotonic curve
        double[] anchorsPct = [17.0, 34.0, 50.0, 67.0, 84.0];
        for (int i = 0; i < 5; i++)
        {
            double x01 = anchorsPct[i] / 100.0;
            double y01 = CurveMathEngine.EvaluateCurve(x01, curve);
            block[4 + i * 2] = (byte)Math.Clamp((int)Math.Round(x01 * 255.0), 1, 254);
            block[5 + i * 2] = (byte)Math.Clamp((int)Math.Round(y01 * 255.0), 0, 255);
        }
        return block;
    }

    public static StickCurveConfig DecodeStickCurve5Pt(ReadOnlySpan<byte> block, double innerDz, double outerDz, double antiDz, string name)
    {
        if (block.Length < 14)
        {
            return new StickCurveConfig(name, [new(0, 0), new(25, 25), new(50, 50), new(75, 75), new(100, 100)], innerDz, outerDz, antiDz, true);
        }

        byte curveType = block[0];
        var pts = new List<CurvePoint> { new(0, 0) };
        bool anyNonZero = false;
        for (int i = 0; i < 5; i++)
        {
            byte bx = block[4 + i * 2];
            byte by = block[5 + i * 2];
            if (bx > 0 || by > 0) anyNonZero = true;
            if (bx > 0 && bx < 255)
            {
                pts.Add(new CurvePoint(
                    Math.Round(bx / 255.0 * 100.0, 1),
                    Math.Round(by / 255.0 * 100.0, 1)));
            }
        }
        pts.Add(new CurvePoint(100, 100));

        string resolvedName = curveType switch
        {
            0x00 => "Onboard Linear",
            0x01 => "Onboard Concave",
            0x02 => "Onboard S Curve",
            0x03 => "Onboard Custom",
            _ => name
        };

        if (!anyNonZero || pts.Count < 3)
            pts = [new(0, 0), new(25, 25), new(50, 50), new(75, 75), new(100, 100)];

        return new StickCurveConfig(resolvedName, CurveMathEngine.NormalizePoints(pts), innerDz, outerDz, antiDz, curveType != 0x00);
    }
}
