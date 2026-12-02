using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using StickLabs.Adapters;
using StickLabs.Core.AimLab;
using StickLabs.Core.Benchmarks;
using StickLabs.Core.GameWatcher;
using StickLabs.Core.Profiles;
using StickLabs.Hardware;
using StickLabs.OverlayServer;

namespace StickLabs.Host;

public partial class MainWindow : Window
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int WM_INPUT = 0x00FF;
    private const int WM_DEVICECHANGE = 0x0219;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly PollingBenchmarkEngine _benchmark = new();
    private readonly CircularityAnalyzer _circularity = new();
    private readonly AdapterRegistry _adapters = new();
    private readonly ProfileVaultService _vault = new();
    private readonly AimLabService _aimLab = new();
    private readonly GameWatcherService _gameWatcher = new();
    private readonly NativeInputEngine _inputEngine;
    private readonly ObsOverlayServer _overlayServer;
    private readonly HostBridge _bridge;
    private readonly DispatcherTimer _uiTimer;
    private bool _webViewReady;
    private DateTime _lastDeviceChangeUtc = DateTime.MinValue;

    public MainWindow()
    {
        InitializeComponent();

        _inputEngine = new NativeInputEngine(App.Logger, _benchmark, _circularity);
        _overlayServer = new ObsOverlayServer(App.Logger, () => _inputEngine.LatestFrame);
        _bridge = new HostBridge(App.Logger, _adapters, _inputEngine, _benchmark, _circularity, _vault, _overlayServer, _aimLab, _gameWatcher);

        _gameWatcher.ActiveGameChanged += rule =>
        {
            App.Logger.Info("GameWatcher", $"Spiel erkannt: {rule.GameTitle} ({rule.ProcessName}) -> Profil {rule.ProfileId}");
            Dispatcher.BeginInvoke(() => PostEvent("activeGameChanged", new
            {
                rule,
                status = _gameWatcher.GetStatus()
            }));
        };

        _inputEngine.BenchmarkCompleted += result =>
        {
            _bridge.SetLastBenchmarkResult(result);
            Dispatcher.BeginInvoke(() => PostEvent("benchmarkCompleted", result));
        };

        _uiTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _uiTimer.Tick += (_, _) => PushTelemetryTick();

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var helper = new WindowInteropHelper(this);
        IntPtr hwnd = helper.Handle;

        int useDark = 1;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));

        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);

        _inputEngine.RegisterRawInputForWindow(hwnd);
        _inputEngine.Start();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_INPUT)
        {
            _inputEngine.ProcessRawInputMessage(lParam);
        }
        else if (msg == WM_DEVICECHANGE && (DateTime.UtcNow - _lastDeviceChangeUtc).TotalMilliseconds > 800)
        {
            _lastDeviceChangeUtc = DateTime.UtcNow;
            Dispatcher.BeginInvoke(() =>
            {
                var devices = _bridge.RefreshDevicesInternal();
                PostEvent("devicesChanged", new { devices });
            });
        }
        return IntPtr.Zero;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            string userDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "StickLabsRevolution",
                "WebView2");
            Directory.CreateDirectory(userDataDir);

            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: userDataDir);
            await WebView.EnsureCoreWebView2Async(env);

            var core = WebView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreDevToolsEnabled = Debugger.IsAttached;

            core.WebMessageReceived += (_, args) =>
            {
                string response = _bridge.HandleMessage(args.WebMessageAsJson);
                core.PostWebMessageAsJson(response);
            };

            string wwwroot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
            if (Directory.Exists(wwwroot) && File.Exists(Path.Combine(wwwroot, "index.html")))
            {
                core.SetVirtualHostNameToFolderMapping(
                    "app.sticklabs.local",
                    wwwroot,
                    CoreWebView2HostResourceAccessKind.Allow);
                core.Navigate("https://app.sticklabs.local/index.html");
            }
            else
            {
                core.NavigateToString("""
                    <html><body style="background:#0C0E12;color:#F3F5F8;font-family:Segoe UI;padding:40px">
                    <h2>UI Build fehlt</h2>
                    <p>Bitte zuerst <code>npm run build</code> in <code>src/StickLabs.UI</code> ausführen.</p>
                    </body></html>
                    """);
            }

            _webViewReady = true;
            _uiTimer.Start();
            App.Logger.Info("Host", "WebView2 Host erfolgreich initialisiert.");
        }
        catch (Exception ex)
        {
            App.Logger.Error("Host", "WebView2 Initialisierung fehlgeschlagen.", ex);
            MessageBox.Show(
                $"WebView2 konnte nicht gestartet werden:\n{ex.Message}",
                "STICK LABS REVOLUTION",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void PushTelemetryTick()
    {
        if (!_webViewReady || WebView.CoreWebView2 is null) return;

        var frame = _inputEngine.LatestFrame;
        var circ = _circularity.GetSnapshot();
        var benchState = _benchmark.IsRunning
            ? new
            {
                running = true,
                samples = _benchmark.RecordedSamples,
                elapsedSeconds = Math.Round(_benchmark.GetElapsedSeconds(Stopwatch.GetTimestamp(), Stopwatch.Frequency), 2),
                targetSeconds = _benchmark.TargetDurationSeconds
            }
            : null;

        PostEvent("telemetryTick", new { frame, circularity = circ, benchmarkProgress = benchState });
    }

    private void PostEvent(string eventName, object payload)
    {
        if (!_webViewReady || WebView.CoreWebView2 is null) return;
        try
        {
            string json = JsonSerializer.Serialize(new { @event = eventName, data = payload }, JsonOpts);
            WebView.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch
        {
            // Ignore transient shutdown messages
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _uiTimer.Stop();
        _gameWatcher.Dispose();
        _overlayServer.Dispose();
        _inputEngine.Dispose();
        App.Logger.Info("Host", "STICK LABS REVOLUTION sauber beendet (0 % Hintergrundlast).");
    }
}
