using System.Diagnostics;
using System.Runtime.InteropServices;
using StickLabs.Core.Benchmarks;
using StickLabs.Core.Logging;
using StickLabs.Core.Models;
using StickLabs.Hardware.Native;

namespace StickLabs.Hardware;

/// <summary>
/// High-frequency native Windows controller telemetry engine.
/// Combines Win32 Raw Input (WM_INPUT) packet timing with zero-allocation XInput 1.4 state capture
/// using QueryPerformanceCounter for sub-microsecond 8000 Hz precision.
/// </summary>
public sealed class NativeInputEngine : IDisposable
{
    private readonly AppLogger _logger;
    private readonly PollingBenchmarkEngine _benchmark;
    private readonly CircularityAnalyzer _circularity;
    private readonly double _qpcFreq = Stopwatch.Frequency;

    // Fixed ring buffer for rolling live Hz calculation (no allocations in hot loop)
    private const int LiveWindowSize = 256;
    private readonly double[] _liveIntervalsMs = new double[LiveWindowSize];
    private int _liveWriteIdx;
    private int _liveCount;
    private long _lastRawInputQpc;
    private long _lastXInputPacketQpc;
    private uint _lastXInputPacketNumber;
    private bool _rawInputActive;
    private long _lastRawPacketReceivedQpc;

    private readonly object _stateLock = new();
    private ControllerStateFrame _latestFrame;
    private CancellationTokenSource? _cts;
    private Thread? _workerThread;
    private string _activeDeviceId = "none";
    private int _activeXInputSlot;

    public event Action<PollingBenchmarkResult>? BenchmarkCompleted;

    public NativeInputEngine(AppLogger logger, PollingBenchmarkEngine benchmark, CircularityAnalyzer circularity)
    {
        _logger = logger;
        _benchmark = benchmark;
        _circularity = circularity;
        _latestFrame = CreateIdleFrame();
    }

    public ControllerStateFrame LatestFrame
    {
        get { lock (_stateLock) return _latestFrame; }
    }

    public void SetActiveDevice(string deviceId, int xInputSlot)
    {
        _activeDeviceId = deviceId;
        _activeXInputSlot = Math.Clamp(xInputSlot, 0, 3);
    }

    public bool RegisterRawInputForWindow(IntPtr hwnd)
    {
        var devices = new[]
        {
            new Win32InputInterop.RAWINPUTDEVICE
            {
                usUsagePage = 0x01,
                usUsage = 0x05, // Gamepad
                dwFlags = Win32InputInterop.RIDEV_INPUTSINK,
                hwndTarget = hwnd
            },
            new Win32InputInterop.RAWINPUTDEVICE
            {
                usUsagePage = 0x01,
                usUsage = 0x04, // Joystick
                dwFlags = Win32InputInterop.RIDEV_INPUTSINK,
                hwndTarget = hwnd
            }
        };

        bool ok = Win32InputInterop.RegisterRawInputDevices(
            devices,
            (uint)devices.Length,
            (uint)Marshal.SizeOf<Win32InputInterop.RAWINPUTDEVICE>());

        _rawInputActive = ok;
        _logger.Info("Hardware", ok
            ? "Win32 Raw Input (Gamepad + Joystick, RIDEV_INPUTSINK) erfolgreich registriert."
            : $"Win32 Raw Input Registrierung fehlgeschlagen (Win32 Error {Marshal.GetLastWin32Error()}). Fallback auf XInput.");
        return ok;
    }

    /// <summary>
    /// Called directly from the WPF HwndSource WndProc on WM_INPUT for kernel-accurate packet timing.
    /// </summary>
    public void ProcessRawInputMessage(IntPtr lParam)
    {
        long now = Stopwatch.GetTimestamp();
        uint headerSize = (uint)Marshal.SizeOf<Win32InputInterop.RAWINPUTHEADER>();
        uint dataSize = 0;

        if (Win32InputInterop.GetRawInputData(lParam, Win32InputInterop.RID_INPUT, IntPtr.Zero, ref dataSize, headerSize) != 0 || dataSize == 0)
            return;

        // Check packet header to confirm HID source (zero heap allocation for standard HID reports <= 512 bytes)
        unsafe
        {
            if (dataSize <= 512)
            {
                byte* stackBuf = stackalloc byte[(int)dataSize];
                if (Win32InputInterop.GetRawInputData(lParam, Win32InputInterop.RID_INPUT, (IntPtr)stackBuf, ref dataSize, headerSize) == uint.MaxValue)
                    return;

                var header = *(Win32InputInterop.RAWINPUTHEADER*)stackBuf;
                if (header.dwType != Win32InputInterop.RIM_TYPEHID) return;
            }
            else
            {
                IntPtr ptr = Marshal.AllocHGlobal((int)dataSize);
                try
                {
                    if (Win32InputInterop.GetRawInputData(lParam, Win32InputInterop.RID_INPUT, ptr, ref dataSize, headerSize) == uint.MaxValue)
                        return;

                    var header = Marshal.PtrToStructure<Win32InputInterop.RAWINPUTHEADER>(ptr);
                    if (header.dwType != Win32InputInterop.RIM_TYPEHID) return;
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
        }

        _lastRawPacketReceivedQpc = now;
        RecordPacketTimestamp(now, ref _lastRawInputQpc);
    }

    public void Start()
    {
        if (_workerThread is not null) return;
        _cts = new CancellationTokenSource();
        _workerThread = new Thread(() => PollLoop(_cts.Token))
        {
            Name = "StickLabs.NativeInputWorker",
            IsBackground = true,
            Priority = ThreadPriority.Highest
        };
        _workerThread.Start();
        _logger.Info("Hardware", "Dedizierter High Priority Input Thread gestartet.");
    }

    public void Stop()
    {
        _cts?.Cancel();
        _workerThread?.Join(500);
        _workerThread = null;
        _cts?.Dispose();
        _cts = null;
    }

    private void PollLoop(CancellationToken ct)
    {
        var spin = new SpinWait();
        while (!ct.IsCancellationRequested)
        {
            uint slot = (uint)_activeXInputSlot;
            uint res = Win32InputInterop.XInputGetState(slot, out var state);
            if (res != 0)
            {
                // Auto-probe slots 0..3 if active slot disconnected
                bool found = false;
                for (uint s = 0; s < 4; s++)
                {
                    if (Win32InputInterop.XInputGetState(s, out state) == 0)
                    {
                        _activeXInputSlot = (int)s;
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    lock (_stateLock) _latestFrame = CreateIdleFrame();
                    Thread.Sleep(50);
                    continue;
                }
            }

            long now = Stopwatch.GetTimestamp();
            bool rawRecentlyActive = _rawInputActive && ((now - _lastRawPacketReceivedQpc) / _qpcFreq) < 0.35;

            if (state.dwPacketNumber != _lastXInputPacketNumber)
            {
                _lastXInputPacketNumber = state.dwPacketNumber;
                if (!rawRecentlyActive)
                {
                    RecordPacketTimestamp(now, ref _lastXInputPacketQpc);
                }
            }

            // Normalize sticks cleanly to [-1..+1]
            double lx = NormalizeAxis(state.Gamepad.sThumbLX);
            double ly = NormalizeAxis(state.Gamepad.sThumbLY);
            double rx = NormalizeAxis(state.Gamepad.sThumbRX);
            double ry = NormalizeAxis(state.Gamepad.sThumbRY);

            _circularity.Update(lx, ly, rx, ry);

            (double liveHz, double liveMs, double liveP99) = ComputeRollingMetrics(now);

            var frame = new ControllerStateFrame(
                now,
                _activeDeviceId,
                rawRecentlyActive ? "RawInput + XInput 1.4" : "XInput 1.4",
                BuildVector(lx, ly, state.Gamepad.sThumbLX, state.Gamepad.sThumbLY),
                BuildVector(rx, ry, state.Gamepad.sThumbRX, state.Gamepad.sThumbRY),
                Math.Round(state.Gamepad.bLeftTrigger / 255.0 * 100.0, 1),
                Math.Round(state.Gamepad.bRightTrigger / 255.0 * 100.0, 1),
                state.Gamepad.wButtons,
                DecodeButtons(state.Gamepad.wButtons),
                liveHz,
                liveMs,
                liveP99);

            lock (_stateLock) _latestFrame = frame;

            // High-speed polling while benchmarking; gentle yield when idle
            if (_benchmark.IsRunning)
            {
                if (_benchmark.GetElapsedSeconds(now, _qpcFreq) >= _benchmark.TargetDurationSeconds)
                {
                    _benchmark.Stop();
                    var result = _benchmark.BuildResult(_benchmark.GetElapsedSeconds(now, _qpcFreq));
                    BenchmarkCompleted?.Invoke(result);
                }
                spin.SpinOnce(-1);
            }
            else
            {
                Thread.Sleep(1);
            }
        }
    }

    private void RecordPacketTimestamp(long now, ref long lastQpc)
    {
        if (lastQpc > 0)
        {
            double ms = ((now - lastQpc) * 1000.0) / _qpcFreq;
            if (ms >= 0.05 && ms <= 250.0)
            {
                _liveIntervalsMs[_liveWriteIdx] = ms;
                _liveWriteIdx = (_liveWriteIdx + 1) % LiveWindowSize;
                if (_liveCount < LiveWindowSize) _liveCount++;
            }
        }
        lastQpc = now;

        if (_benchmark.IsRunning)
        {
            bool completed = _benchmark.RecordSample(now, _qpcFreq);
            if (completed)
            {
                double elapsed = _benchmark.GetElapsedSeconds(now, _qpcFreq);
                var result = _benchmark.BuildResult(elapsed);
                BenchmarkCompleted?.Invoke(result);
            }
        }
    }

    private (double Hz, double AvgMs, double P99Ms) ComputeRollingMetrics(long now)
    {
        long latestRef = Math.Max(_lastRawInputQpc, _lastXInputPacketQpc);
        if (_liveCount < 4 || ((now - latestRef) / _qpcFreq) > 1.0)
            return (0.0, 0.0, 0.0);

        int count = _liveCount;
        Span<double> buf = stackalloc double[count];
        double sum = 0;
        for (int i = 0; i < count; i++)
        {
            double v = _liveIntervalsMs[i];
            buf[i] = v;
            sum += v;
        }
        double avgMs = sum / count;
        double hz = avgMs > 0 ? 1000.0 / avgMs : 0;

        buf.Sort();
        int p99Idx = Math.Clamp((int)(0.99 * (count - 1)), 0, count - 1);
        return (Math.Round(hz, 1), Math.Round(avgMs, 3), Math.Round(buf[p99Idx], 3));
    }

    private static double NormalizeAxis(short raw) =>
        raw >= 0 ? raw / 32767.0 : raw / 32768.0;

    private static StickVector BuildVector(double x, double y, short rawX, short rawY)
    {
        double mag = Math.Sqrt(x * x + y * y);
        double deg = Math.Atan2(y, x) * (180.0 / Math.PI);
        if (deg < 0) deg += 360.0;
        return new StickVector(
            Math.Round(x, 4),
            Math.Round(y, 4),
            Math.Round(mag, 4),
            Math.Round(deg, 1),
            rawX,
            rawY);
    }

    private static IReadOnlyList<string> DecodeButtons(ushort mask)
    {
        if (mask == 0) return Array.Empty<string>();
        var list = new List<string>(8);
        if ((mask & 0x0001) != 0) list.Add("DPAD_UP");
        if ((mask & 0x0002) != 0) list.Add("DPAD_DOWN");
        if ((mask & 0x0004) != 0) list.Add("DPAD_LEFT");
        if ((mask & 0x0008) != 0) list.Add("DPAD_RIGHT");
        if ((mask & 0x0010) != 0) list.Add("START");
        if ((mask & 0x0020) != 0) list.Add("BACK");
        if ((mask & 0x0040) != 0) list.Add("LS");
        if ((mask & 0x0080) != 0) list.Add("RS");
        if ((mask & 0x0100) != 0) list.Add("LB");
        if ((mask & 0x0200) != 0) list.Add("RB");
        if ((mask & 0x1000) != 0) list.Add("A");
        if ((mask & 0x2000) != 0) list.Add("B");
        if ((mask & 0x4000) != 0) list.Add("X");
        if ((mask & 0x8000) != 0) list.Add("Y");
        return list;
    }

    private static ControllerStateFrame CreateIdleFrame() => new(
        Stopwatch.GetTimestamp(),
        "none",
        "Wartet auf Controller",
        new StickVector(0, 0, 0, 0, 0, 0),
        new StickVector(0, 0, 0, 0, 0, 0),
        0, 0, 0, Array.Empty<string>(), 0, 0, 0);

    public void Dispose() => Stop();
}
