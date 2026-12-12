using System.Text.Json;
using Microsoft.Win32;

namespace Madden08.Server.Services;

public record GameFolders(string? InstallDir, string? DataDir, string WorkspacesDir);
public record FolderCheck(bool Ok, string Path, string? Reason);
public record SettingsStatus(GameFolders Folders, FolderCheck Install, FolderCheck Data, FolderCheck Workspaces, long WorkspacesFreeBytes);

/// <summary>
/// Where the game lives: install folder (validation / first-import fallback only), the Documents data folder the
/// game loads and the editor installs to, and where workspaces are kept. Detected, then remembered in settings.json.
/// </summary>
public class GameSettings
{
    readonly string _path;
    readonly Func<string?> _registryInstallDir;
    readonly string _documentsDir;
    readonly string _defaultWorkspacesDir;

    public GameSettings(string settingsPath, Func<string?> registryInstallDir, string documentsDir, string defaultWorkspacesDir)
    {
        _path = settingsPath; _registryInstallDir = registryInstallDir;
        _documentsDir = documentsDir; _defaultWorkspacesDir = defaultWorkspacesDir;
    }

    public static GameSettings ForCurrentUser()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Madden08Editor");
        return new GameSettings(Path.Combine(root, "settings.json"), ReadRegistryInstallDir,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Madden NFL 08"),
            Path.Combine(root, "workspaces"));
    }

    /// <summary>The game's data folder from the current user's settings (for code without DI).</summary>
    public static string CurrentDataDir() => ForCurrentUser().Load().DataDir ?? "";

    static string? ReadRegistryInstallDir()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\EA SPORTS\Madden NFL 08")
                       ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\EA SPORTS\Madden NFL 08");
            return (k?.GetValue("Install Dir") as string)?.TrimEnd('\\', '/');
        }
        catch { return null; }
    }

    public GameFolders Detect() => new(_registryInstallDir(), _documentsDir, _defaultWorkspacesDir);

    public GameFolders Load()
    {
        if (File.Exists(_path))
        {
            try
            {
                var f = JsonSerializer.Deserialize<GameFolders>(File.ReadAllText(_path));
                if (f != null) return f with { WorkspacesDir = string.IsNullOrWhiteSpace(f.WorkspacesDir) ? _defaultWorkspacesDir : f.WorkspacesDir };
            }
            catch (JsonException) { }
        }
        return Detect();
    }

    public void Save(GameFolders f)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(f, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static FolderCheck CheckInstall(string? p) =>
        string.IsNullOrWhiteSpace(p) ? new(false, "", "Game install folder not found (looked in the registry).")
        : !Directory.Exists(p) ? new(false, p, "Folder does not exist.")
        : !File.Exists(Path.Combine(p, "mainapp.exe")) ? new(false, p, "mainapp.exe is not in this folder.")
        : new(true, p, null);

    public static FolderCheck CheckData(string? p)
    {
        if (string.IsNullOrWhiteSpace(p)) return new(false, "", "Game data folder not set.");
        if (!Directory.Exists(p)) return new(false, p, "Folder does not exist (expected Documents\\Madden NFL 08 with GAMEDATA.dat and DB_TEMPLATES.dat).");
        var missing = new[] { "GAMEDATA.dat", "DB_TEMPLATES.dat" }.Where(n => !File.Exists(Path.Combine(p, n))).ToList();
        return missing.Count == 0 ? new(true, p, null) : new(false, p, $"Missing {string.Join(" and ", missing)}.");
    }

    public static FolderCheck CheckWorkspaces(string? p)
    {
        if (string.IsNullOrWhiteSpace(p)) return new(false, "", "Workspaces folder not set.");
        try { Directory.CreateDirectory(p); return new(true, p, null); }
        catch (Exception e) { return new(false, p, $"Can't create this folder: {e.Message}"); }
    }

    public SettingsStatus Status() => StatusOf(Load());

    static bool Inside(string? child, string? root) =>
        !string.IsNullOrWhiteSpace(child) && !string.IsNullOrWhiteSpace(root) &&
        (Path.GetFullPath(child).TrimEnd('\\', '/') + "\\").StartsWith(Path.GetFullPath(root).TrimEnd('\\', '/') + "\\", StringComparison.OrdinalIgnoreCase);

    public static SettingsStatus StatusOf(GameFolders f)
    {
        var ws = Inside(f.WorkspacesDir, f.DataDir) || Inside(f.WorkspacesDir, f.InstallDir)
            ? new FolderCheck(false, f.WorkspacesDir, "The workspaces folder can't be inside the game's folders (workspaces are copies of the game).")
            : CheckWorkspaces(f.WorkspacesDir);
        long free = 0;
        if (ws.Ok) try { free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(f.WorkspacesDir))!).AvailableFreeSpace; } catch { }
        return new(f, CheckInstall(f.InstallDir), CheckData(f.DataDir), ws, free);
    }
}
