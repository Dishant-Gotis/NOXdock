using System.Text.Json;
using System.Text.Json.Nodes;

namespace NOXdock.Infrastructure.Developers;

/// <summary>
/// Installs, inspects, and removes NOXdock's <c>--hook</c> entry in <c>~/.claude/settings.json</c>
/// without overwriting unrelated user settings.
/// </summary>
public static class AgentHookInstaller
{
    private static readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    public static string GetClaudeSettingsPath(string? userProfileOverride = null)
    {
        string home = userProfileOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".claude", "settings.json");
    }

    public static bool IsClaudeHookInstalled(string? userProfileOverride = null)
    {
        string path = GetClaudeSettingsPath(userProfileOverride);
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            string json = File.ReadAllText(path);
            return json.Contains("--hook", StringComparison.OrdinalIgnoreCase)
                && json.Contains("NOXdock", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool InstallClaudeHook(string? exePath = null, string? userProfileOverride = null)
    {
        try
        {
            string resolvedExe = ResolveAppExePath(exePath);
            string hookCommand = $"\"{resolvedExe}\" --hook";
            string path = GetClaudeSettingsPath(userProfileOverride);
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var root = LoadOrCreateRoot(path);
            var hooks = root["hooks"] as JsonObject ?? [];
            root["hooks"] = hooks;

            EnsureHookEvent(hooks, "PreToolUse", hookCommand);
            EnsureHookEvent(hooks, "PostToolUse", hookCommand);
            EnsureHookEvent(hooks, "UserPromptSubmit", hookCommand);
            EnsureHookEvent(hooks, "Notification", hookCommand);
            EnsureHookEvent(hooks, "Stop", hookCommand);

            string tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tempPath, root.ToJsonString(_jsonOptions));
            File.Move(tempPath, path, overwrite: true);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static void RemoveClaudeHook(string? userProfileOverride = null)
    {
        string path = GetClaudeSettingsPath(userProfileOverride);
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            var root = LoadOrCreateRoot(path);
            if (root["hooks"] is not JsonObject hooks)
            {
                return;
            }

            foreach (string eventName in new[] { "PreToolUse", "PostToolUse", "UserPromptSubmit", "Notification", "Stop" })
            {
                if (hooks[eventName] is not JsonArray arr)
                {
                    continue;
                }

                for (int i = arr.Count - 1; i >= 0; i--)
                {
                    string raw = arr[i]?.ToJsonString() ?? string.Empty;
                    if (raw.Contains("NOXdock", StringComparison.OrdinalIgnoreCase) && raw.Contains("--hook", StringComparison.OrdinalIgnoreCase))
                    {
                        arr.RemoveAt(i);
                    }
                }

                if (arr.Count == 0)
                {
                    hooks.Remove(eventName);
                }
            }

            string tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tempPath, root.ToJsonString(_jsonOptions));
            File.Move(tempPath, path, overwrite: true);
        }
        catch (Exception)
        {
        }
    }

    private static void EnsureHookEvent(JsonObject hooks, string eventName, string hookCommand)
    {
        var list = hooks[eventName] as JsonArray ?? [];
        hooks[eventName] = list;

        for (int i = list.Count - 1; i >= 0; i--)
        {
            string raw = list[i]?.ToJsonString() ?? string.Empty;
            if (raw.Contains("NOXdock", StringComparison.OrdinalIgnoreCase) && raw.Contains("--hook", StringComparison.OrdinalIgnoreCase))
            {
                list.RemoveAt(i);
            }
        }

        list.Add(new JsonObject
        {
            ["matcher"] = "*",
            ["hooks"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "command",
                    ["command"] = hookCommand,
                    ["timeout"] = 25
                }
            }
        });
    }

    private static JsonObject LoadOrCreateRoot(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        try
        {
            return JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? [];
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static string ResolveAppExePath(string? exePath)
    {
        if (!string.IsNullOrWhiteSpace(exePath))
        {
            return exePath;
        }

        string? current = Environment.ProcessPath;
        return !string.IsNullOrWhiteSpace(current) && current.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? current
            : Path.Combine(AppContext.BaseDirectory, "NOXdock.App.exe");
    }
}
