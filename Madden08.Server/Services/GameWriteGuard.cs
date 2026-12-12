namespace Madden08.Server.Services;

/// <summary>
/// The editor never writes into the game's folders (data folder or install folder) except through Install to Game
/// (ModInstaller). Every other save path calls Ensure() on its target.
/// </summary>
public class GameWriteGuard(Func<GameFolders> folders)
{
    public static GameWriteGuard Default { get; set; } = new(() => GameSettings.ForCurrentUser().Load());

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

    public void Ensure(string? path)
    {
        if (path != null && IsProtected(path))
            throw new UnauthorizedAccessException(
                $"{path} is part of your game, so the editor won't change it directly. Work in a workspace and use Install to Game.");
    }
}
