namespace SoundDeck.Services;

public static class AppLogger
{
    private static readonly object Gate = new();
    private static readonly string LogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SoundDeck",
        "Logs");

    public static void Info(string message) => Write("INFO", message, null);
    public static void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private static void Write(string level, string message, Exception? exception)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            var line = $"{DateTimeOffset.Now:O} [{level}] {message}";
            if (exception is not null)
                line += $"{Environment.NewLine}{exception}";

            lock (Gate)
                File.AppendAllText(Path.Combine(LogDirectory, $"sounddeck-{DateTime.Now:yyyy-MM-dd}.log"), line + Environment.NewLine);
        }
        catch
        {
            // Logging must never crash audio playback or the UI.
        }
    }
}
