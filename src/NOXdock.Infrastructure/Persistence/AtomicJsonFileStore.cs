using System.Text.Json;

namespace NOXdock.Infrastructure.Persistence;

/// <summary>
/// Provides crash-safe atomic JSON file reads and writes using temp-file swap and corrupt backups.
/// </summary>
public static class AtomicJsonFileStore
{
    private static readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    public static string GetAppDataDirectory()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "NOXdock");
    }

    public static T? Load<T>(string path) where T : class
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(json, _jsonOptions);
        }
        catch (JsonException)
        {
            TryBackupCorruptFile(path);
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public static void SaveAtomic<T>(string path, T value)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        string json = JsonSerializer.Serialize(value, _jsonOptions);

        File.WriteAllText(tempPath, json);
        File.Move(tempPath, path, overwrite: true);
    }

    private static void TryBackupCorruptFile(string path)
    {
        try
        {
            string backupPath = $"{path}.corrupt";
            File.Move(path, backupPath, overwrite: true);
        }
        catch (Exception)
        {
        }
    }
}
