namespace Madden08.Server.Services.ModKit;

public record WorkspaceFileRow(string RelPath, long Size, string Origin, bool Edited, bool CanUndoSwap);
public record ResetResult(bool Done, bool SourceChanged);

/// <summary>
/// File-level operations inside a workspace: list with origins, swap in another file (keeping the previous copy
/// under _swaps so it can be undone), and reset a file from where it came from. Only workspace files are written.
/// </summary>
public static class WorkspaceFiles
{
    public const string SwapsDir = "_swaps";

    static string Full(string ws, string rel)
    {
        if (string.IsNullOrWhiteSpace(rel) || Path.IsPathRooted(rel) || rel.Split('\\', '/').Contains("..")
            || WorkspaceCopyRules.IsBookkeeping(rel))
            throw new ArgumentException($"Not a workspace file: {rel}");
        return Path.Combine(ws, rel);
    }

    static string Key(string rel) => rel.Replace('/', '\\');

    public static List<WorkspaceFileRow> List(string ws, WorkspaceManifest m)
    {
        var now = WorkspaceBaseline.HashFolder(ws);
        return now.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).Select(rel => new WorkspaceFileRow(
            rel, new FileInfo(Path.Combine(ws, rel)).Length,
            m.Origins.TryGetValue(rel, out var o) ? o : "unknown",
            !m.SourceHashes.TryGetValue(rel, out var h) || !h.Equals(now[rel], StringComparison.OrdinalIgnoreCase),
            LatestSwap(ws, rel) != null)).ToList();
    }

    static string? LatestSwap(string ws, string rel)
    {
        var root = Path.Combine(ws, SwapsDir);
        if (!Directory.Exists(root)) return null;
        return Directory.GetDirectories(root).OrderByDescending(d => d, StringComparer.Ordinal)
            .Select(d => Path.Combine(d, rel)).FirstOrDefault(p => File.Exists(p + ".origin"));
    }

    public static void Replace(string ws, WorkspaceManifest m, string relPath, string newFile)
    {
        var rel = Key(relPath); var dest = Full(ws, rel);
        if (!File.Exists(newFile)) throw new FileNotFoundException("File not found.", newFile);
        if (Path.GetFullPath(newFile).Equals(Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("That is already this workspace's file.");
        if (File.Exists(dest))
        {
            var keep = Path.Combine(ws, SwapsDir, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"), rel);
            Directory.CreateDirectory(Path.GetDirectoryName(keep)!);
            File.Move(dest, keep);
            File.WriteAllText(keep + ".origin", m.Origins.TryGetValue(rel, out var o) ? o : "unknown");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        File.Copy(newFile, dest);
        m.Origins[rel] = $"swapped:{newFile}";
        WorkspaceService.WriteManifest(ws, m);
    }

    public static void UndoSwap(string ws, WorkspaceManifest m, string relPath)
    {
        var rel = Key(relPath); var dest = Full(ws, rel);
        var kept = LatestSwap(ws, rel) ?? throw new InvalidOperationException($"No earlier copy of {rel} to go back to.");
        var origin = File.ReadAllText(kept + ".origin");
        File.Delete(dest);
        File.Move(kept, dest);
        File.Delete(kept + ".origin");
        m.Origins[rel] = origin;
        WorkspaceService.WriteManifest(ws, m);
    }

    /// <summary>The install folder's copy of a file: data0 first (the game's main folder), then data1 (STADATA, controller icons live there). Null when neither has it.</summary>
    public static string? InstallFile(string? installDir, string rel) =>
        installDir == null ? null : new[] { "data0", "data1" }.Select(d => Path.Combine(installDir, d, rel)).FirstOrDefault(File.Exists);

    /// <summary>Where a file was copied from, or null when that can't be re-read (unknown / legacy).</summary>
    internal static string? SourceOf(WorkspaceManifest m, string rel, string origin)
    {
        if (origin == "game") return m.GameDataDir == null ? null : Path.Combine(m.GameDataDir, rel);
        if (origin == "install")
        {
            if (m.GameInstallDir == null) return null;
            return InstallFile(m.GameInstallDir, rel) ?? Path.Combine(m.GameInstallDir, "data0", rel);
        }
        if (origin.StartsWith("folder:")) return Path.Combine(origin["folder:".Length..], rel);
        if (origin.StartsWith("file:")) return origin["file:".Length..];
        if (origin.StartsWith("swapped:")) return origin["swapped:".Length..];
        return null;
    }

    /// <summary>
    /// Re-copies a file from its origin. If the origin no longer matches what was copied at creation
    /// (e.g. the game was changed by an install since), nothing is written unless useCurrentSource.
    /// Swapped files reset to the swapped-in file (their baseline is that file's content when swapped).
    /// </summary>
    public static ResetResult Reset(string ws, WorkspaceManifest m, string relPath, bool useCurrentSource)
    {
        var rel = Key(relPath); var dest = Full(ws, rel);
        var origin = m.Origins.TryGetValue(rel, out var o) ? o : "unknown";
        var src = SourceOf(m, rel, origin);
        if (src == null || !File.Exists(src))
            throw new InvalidOperationException($"Can't reset {rel}: where it came from ({origin}) isn't available.");
        var baseline = m.SourceHashes.TryGetValue(rel, out var h) ? h : null;
        var changed = !origin.StartsWith("swapped:") && (baseline == null || !WorkspaceBaseline.Sha256(src).Equals(baseline, StringComparison.OrdinalIgnoreCase));
        if (changed && !useCurrentSource) return new ResetResult(false, true);
        File.Copy(src, dest, overwrite: true);
        return new ResetResult(true, changed);
    }
}
