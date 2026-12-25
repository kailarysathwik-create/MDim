using System.IO;

namespace MDim.App.Services;

/// <summary>
/// Lightweight rotating file logger under %LocalAppData%\MDim\mdim.log (max 1 MB).
/// Never logs audio samples or user credentials.
/// </summary>
public static class AppLogger
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly Lock Gate = new();

    public static string LogPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MDim",
        "mdim.log");

    public static void Info(string message) => Write("INFO", message, null);

    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        try
        {
            lock (Gate)
            {
                string? dir = Path.GetDirectoryName(LogPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > MaxBytes)
                {
                    string prev = LogPath + ".old";
                    File.Move(LogPath, prev, overwrite: true);
                }

                string line = ex is null
                    ? $"{DateTimeOffset.Now:O} [{level}] {message}{Environment.NewLine}"
                    : $"{DateTimeOffset.Now:O} [{level}] {message} :: {ex}{Environment.NewLine}";
                File.AppendAllText(LogPath, line);
            }
        }
        catch
        {
            // Logging must never crash the app.
        }
    }
}
