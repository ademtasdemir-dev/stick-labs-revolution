using System.Text;

namespace StickLabs.Core.Logging;

public sealed class AppLogger
{
    private readonly string _logDir;
    private readonly object _lock = new();
    private const long MaxFileBytes = 5 * 1024 * 1024;
    private const int MaxFiles = 5;

    public AppLogger(string? customDirectory = null)
    {
        _logDir = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "StickLabsRevolution",
            "logs");
        Directory.CreateDirectory(_logDir);
    }

    public string LogDirectory => _logDir;

    public void Info(string category, string message) => Write("INFO", category, message);
    public void Warn(string category, string message) => Write("WARN", category, message);
    public void Error(string category, string message, Exception? ex = null) =>
        Write("ERROR", category, ex is null ? message : $"{message} | {ex.GetType().Name}: {ex.Message}");

    private void Write(string level, string category, string message)
    {
        try
        {
            lock (_lock)
            {
                string filePath = Path.Combine(_logDir, $"sticklabs_{DateTime.Now:yyyyMMdd}.log");
                if (File.Exists(filePath) && new FileInfo(filePath).Length >= MaxFileBytes)
                {
                    string rotated = Path.Combine(_logDir, $"sticklabs_{DateTime.Now:yyyyMMdd_HHmmss}.log");
                    File.Move(filePath, rotated, overwrite: true);
                    PruneOldLogs();
                }

                string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{level}] [{category}] {message}{Environment.NewLine}";
                File.AppendAllText(filePath, line, Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never destabilize runtime telemetry
        }
    }

    private void PruneOldLogs()
    {
        var files = Directory.EnumerateFiles(_logDir, "sticklabs_*.log")
            .Select(f => new FileInfo(f))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Skip(MaxFiles);

        foreach (var f in files)
        {
            try { f.Delete(); } catch { }
        }
    }
}
