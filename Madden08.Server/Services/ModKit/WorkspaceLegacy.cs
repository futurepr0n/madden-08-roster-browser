namespace Madden08.Server.Services.ModKit;

/// <summary>
/// Workspaces made before full copies existed (flat partial copies in the server's playground folder). They keep
/// working; Upgrade moves one into the workspaces folder and fills in whatever it lacks from the game, never
/// overwriting files it already has.
/// </summary>
public static class WorkspaceLegacy
{
    public static bool IsLegacy(WorkspaceManifest m) => string.IsNullOrEmpty(m.Mode);

    public static string Upgrade(string legacyDir, GameFolders f)
    {
        if (string.IsNullOrWhiteSpace(f.DataDir) || !Directory.Exists(f.DataDir))
            throw new InvalidOperationException("The game's data folder isn't set up. Open Settings → Game folders.");
        var m = WorkspaceService.ReadManifest(legacyDir);
        var dest = Path.Combine(f.WorkspacesDir, Path.GetFileName(legacyDir.TrimEnd('\\', '/')));
        if (!Path.GetFullPath(dest).Equals(Path.GetFullPath(legacyDir), StringComparison.OrdinalIgnoreCase))
        {
            if (Directory.Exists(dest)) throw new IOException($"A workspace with this name already exists: {dest}");
            Directory.CreateDirectory(f.WorkspacesDir);
            try { Directory.Move(legacyDir, dest); }
            catch (IOException)   // different drive: copy then delete
            {
                foreach (var file in Directory.EnumerateFiles(legacyDir, "*", SearchOption.AllDirectories))
                {
                    var to = Path.Combine(dest, Path.GetRelativePath(legacyDir, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    File.Copy(file, to);
                }
                Directory.Delete(legacyDir, true);
            }
        }
        foreach (var rel in WorkspaceBaseline.HashFolder(dest).Keys)
            m.Origins.TryAdd(rel, "unknown");
        foreach (var e in WorkspaceCopyRules.Plan(f.DataDir).Files)
        {
            var to = Path.Combine(dest, e.RelPath);
            if (File.Exists(to)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(Path.Combine(f.DataDir, e.RelPath), to);
            m.Origins[e.RelPath] = "game";
            m.SourceHashes[e.RelPath] = WorkspaceBaseline.Sha256(to);
        }
        m.Mode = "legacy";
        m.GameDataDir = f.DataDir; m.GameInstallDir = f.InstallDir;
        WorkspaceService.WriteManifest(dest, m);
        return dest;
    }
}
