using System.Text.Json;
using Timer = System.Threading.Timer;

namespace RadialConvert.Core.Settings;

/// <summary>
/// Manages atomic loading, saving, and hot-reload watching of <see cref="AppSettings"/>.
/// </summary>
public sealed class SettingsService : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly object _gate = new();
    private readonly string _settingsPath;
    private FileSystemWatcher? _watcher;
    private Timer? _debounceTimer;
    private DateTime _lastSelfWriteUtc = DateTime.MinValue;
    private bool _disposed;

    public event EventHandler<AppSettings>? SettingsChanged;

    public AppSettings Current { get; private set; }

    public string SettingsFilePath => _settingsPath;

    public static string DefaultSettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RadialConvert",
        "settings.json");

    public SettingsService(string? settingsPath = null, bool enableWatcher = true)
    {
        _settingsPath = string.IsNullOrWhiteSpace(settingsPath) ? DefaultSettingsPath : settingsPath;
        Current = LoadFromDisk();

        if (enableWatcher)
        {
            StartWatcher();
        }
    }

    public AppSettings LoadFromDisk()
    {
        lock (_gate)
        {
            try
            {
                if (!File.Exists(_settingsPath))
                {
                    var defaults = new AppSettings();
                    SaveInternal(defaults);
                    Current = defaults;
                    return defaults.Clone();
                }

                var json = File.ReadAllText(_settingsPath);
                var parsed = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                Normalize(parsed);
                Current = parsed;
                return parsed.Clone();
            }
            catch
            {
                var fallback = new AppSettings();
                Current = fallback;
                return fallback.Clone();
            }
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var copy = settings.Clone();
        Normalize(copy);

        lock (_gate)
        {
            SaveInternal(copy);
            Current = copy;
        }

        SettingsChanged?.Invoke(this, copy.Clone());
    }

    private void SaveInternal(AppSettings settings)
    {
        var dir = Path.GetDirectoryName(_settingsPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var tempPath = _settingsPath + $".tmp_{Guid.NewGuid():N}";
        File.WriteAllText(tempPath, json);
        _lastSelfWriteUtc = DateTime.UtcNow;
        File.Move(tempPath, _settingsPath, overwrite: true);
        _lastSelfWriteUtc = DateTime.UtcNow;
    }

    private void StartWatcher()
    {
        var dir = Path.GetDirectoryName(_settingsPath);
        var file = Path.GetFileName(_settingsPath);
        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(file))
        {
            return;
        }

        Directory.CreateDirectory(dir);
        _watcher = new FileSystemWatcher(dir, file)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.CreationTime,
            EnableRaisingEvents = true
        };

        _watcher.Changed += OnFileEvent;
        _watcher.Created += OnFileEvent;
        _watcher.Renamed += OnFileEvent;
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        if ((DateTime.UtcNow - _lastSelfWriteUtc).TotalMilliseconds < 250)
        {
            return;
        }

        _debounceTimer?.Dispose();
        _debounceTimer = new Timer(_ =>
        {
            if (_disposed)
            {
                return;
            }

            // Retry briefly in case the writer still holds the file handle.
            for (var attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    var reloaded = LoadFromDisk();
                    SettingsChanged?.Invoke(this, reloaded);
                    return;
                }
                catch
                {
                    Thread.Sleep(40);
                }
            }
        }, null, 120, Timeout.Infinite);
    }

    private static void Normalize(AppSettings s)
    {
        s.InnerRadius = Math.Clamp(s.InnerRadius, 36, 90);
        s.RingThickness = Math.Clamp(s.RingThickness, 48, 110);
        s.FanThickness = Math.Clamp(s.FanThickness, 48, 110);
        s.FontSize = Math.Clamp(s.FontSize, 10, 18);
        s.BackgroundOpacity = Math.Clamp(s.BackgroundOpacity, 0.4, 1.0);
        s.HoverDelayMs = Math.Clamp(s.HoverDelayMs, 0, 400);
        s.ToastDurationSeconds = Math.Clamp(s.ToastDurationSeconds, 1.5, 15.0);
        s.JpegQuality = Math.Clamp(s.JpegQuality, 30, 100);
        s.WebpQuality = Math.Clamp(s.WebpQuality, 30, 100);
        s.PdfRenderDpi = Math.Clamp(s.PdfRenderDpi, 72, 600);
        s.DisabledActionIds ??= [];
        if (string.IsNullOrWhiteSpace(s.AccentColor) || !s.AccentColor.StartsWith('#'))
        {
            s.AccentColor = "#4F8CFF";
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _debounceTimer?.Dispose();
        _watcher?.Dispose();
    }
}
