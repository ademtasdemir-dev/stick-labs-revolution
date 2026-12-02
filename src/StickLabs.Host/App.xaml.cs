using System.IO;
using System.Text.Json;
using System.Windows;
using StickLabs.Adapters;
using StickLabs.Core.Logging;
using StickLabs.Core.Profiles;

namespace StickLabs.Host;

public partial class App : Application
{
    public static AppLogger Logger { get; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Any(a => a.Equals("--diagnostics", StringComparison.OrdinalIgnoreCase)))
        {
            RunDiagnosticsAndExit(e.Args);
            return;
        }

        Logger.Info("Host", "STICK LABS REVOLUTION startet...");
        DispatcherUnhandledException += (_, args) =>
        {
            Logger.Error("Host", "Unbehandelter UI Fehler.", args.Exception);
            MessageBox.Show(
                $"Ein unerwarteter Fehler ist aufgetreten:\n{args.Exception.Message}\n\nProtokoll: {Logger.LogDirectory}",
                "STICK LABS REVOLUTION",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                Logger.Error("Host", "Kritischer Laufzeitfehler.", ex);
        };
        base.OnStartup(e);
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    private void RunDiagnosticsAndExit(string[] args)
    {
        try
        {
            string? outPath = null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i].Equals("--out", StringComparison.OrdinalIgnoreCase))
                    outPath = args[i + 1];
            }
            outPath ??= Path.Combine(Logger.LogDirectory, "diagnostics.json");

            var adapters = new AdapterRegistry();
            var devices = adapters.DiscoverControllers();
            var audits = devices
                .Select(d => adapters.RunAuditForDevice(d.VendorId, d.ProductId))
                .Where(a => a is not null)
                .ToList();

            object? onboardSlot1 = null;
            string onboardReadStatus = "nicht angefordert";
            if (args.Any(a => a.Equals("--probe-onboard", StringComparison.OrdinalIgnoreCase)) && devices.Count > 0)
            {
                var dev = devices[0];
                onboardSlot1 = adapters.ReadOnboardSlot(dev.VendorId, dev.ProductId, 1, out onboardReadStatus);
            }

            var payload = new
            {
                timestampUtc = DateTimeOffset.UtcNow,
                deviceCount = devices.Count,
                devices,
                audits,
                onboardReadStatus,
                onboardSlot1,
                wwwrootExists = File.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html"))
            };

            string json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });

            string? dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(outPath, json);
            Logger.Info("Diagnostics", $"Selbsttest erfolgreich geschrieben nach {outPath} ({devices.Count} Geräte).");
            Shutdown(0);
        }
        catch (Exception ex)
        {
            Logger.Error("Diagnostics", "Selbsttest fehlgeschlagen.", ex);
            Shutdown(1);
        }
    }
}
