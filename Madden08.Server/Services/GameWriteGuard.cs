namespace Madden08.Server.Services;

/// <summary>
/// The editor never writes into the game's folders (data folder or install folder) except through Install to Game
/// (ModInstaller). Every other save path calls Ensure() on its target.
/// </summary>
public class GameWriteGuard(Func<GameFolders> folders, Func<IEnumerable<string>>? alsoAllowed = null)
{
    /// <summary>Program.cs replaces this with one that also allows the server's scratch folders.</summary>
    public static GameWriteGuard Default { get; set; } = new(() => GameSettings.ForCurrentUser().Load(), () => [Path.GetTempPath()]);

    static bool Under(string path, string? root)
    {
        if (string.IsNullOrWhiteSpace(root)) return false;
        var r = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(r, StringComparison.OrdinalIgnoreCase);
    }

    public bool IsProtected(string path)
    {
        var f = folders();
        return Under(path, f.DataDir) || Under(path, f.InstallDir);
    }

    /// <summary>
    /// Allowed: inside the workspaces folder or an extra scratch folder (server playground/uploads, temp).
    /// Refused: the game's folders, and anything else (e.g. a file the user picked to load — it is copied, never written).
    /// </summary>
    public void Ensure(string? path)
    {
        if (path == null) return;
        if (IsProtected(path))
            throw new UnauthorizedAccessException(
                $"{path} is part of your game, so the editor won't change it directly. Work in a workspace and use Install to Game.");
        var f = folders();
        if (Under(path, f.WorkspacesDir) || (alsoAllowed?.Invoke() ?? []).Any(r => Under(path, r))) return;
        throw new UnauthorizedAccessException(
            $"{path} is outside your workspace, so the editor won't change it (originals are never written). Start a workspace from it instead.");
    }
}
