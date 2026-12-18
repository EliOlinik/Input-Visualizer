using System.Text.Json;
using System.Text.Json.Serialization;

namespace InputVisualizer.Core.Settings;

/// <summary>
/// Reads and writes <see cref="AppSettings"/> as a small JSON file. Preferences are not worth an error dialog:
/// a missing, damaged or oversized file loads as the defaults, and a failed save is reported to the caller to
/// log, never thrown.
/// </summary>
public sealed class SettingsStore(string path)
{
    // A settings file is a few dozen bytes; anything much larger is not ours.
    internal const int MaxFileBytes = 64 * 1024;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string Path { get; } = path;

    public AppSettings Load()
    {
        try
        {
            var info = new FileInfo(Path);
            if (!info.Exists || info.Length > MaxFileBytes)
                return AppSettings.Default;
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path), Options);
            if (settings is null || !Enum.IsDefined(settings.Theme))
                return AppSettings.Default;
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return AppSettings.Default;
        }
    }

    /// <summary>Saves atomically (temp file, then move). Returns the error instead of throwing.</summary>
    public Exception? Save(AppSettings settings)
    {
        string temp = Path + ".tmp";
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
            File.Move(temp, Path, overwrite: true);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            return ex;
        }
    }
}
