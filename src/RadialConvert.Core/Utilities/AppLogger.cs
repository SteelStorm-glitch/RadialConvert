namespace RadialConvert.Core.Utilities;

public static class AppLogger
{
    private static readonly object Gate = new();

    public static string LogDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RadialConvert",
        "logs");

    public static void Info(string message) => Write("INFO", message, null);

    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(LogDirectory);
                var file = Path.Combine(LogDirectory, $"radialconvert-{DateTime.Now:yyyy-MM-dd}.log");
                var line = $"[{DateTime.Now:HH:mm:ss.fff}] [{level}] {message}";
                if (ex is not null)
                {
                    line += Environment.NewLine + ex;
                }
                File.AppendAllText(file, line + Environment.NewLine);
            }
        }
        catch
        {
            // Never throw from logging.
        }
    }
}
