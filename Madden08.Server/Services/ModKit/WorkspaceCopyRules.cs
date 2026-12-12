using System.Text.RegularExpressions;

namespace Madden08.Server.Services.ModKit;

public record CopyEntry(string RelPath, long Size);
public record CopyPlan(List<CopyEntry> Files, List<string> Skipped, long TotalBytes);

/// <summary>
/// Which files of a game data folder (Documents\Madden NFL 08) a workspace copies: everything, recursively,
/// except backups made by tools and names the workspace reserves for its own bookkeeping.
/// </summary>
public static class WorkspaceCopyRules
{
    static readonly Regex[] Backups =
    [
        new(@"\.before_[a-z]+_", RegexOptions.IgnoreCase),          // *.before_install_*, *.before_fbtest_*
        new(@"^GAMEDATA-backup-", RegexOptions.IgnoreCase),
        new(@"\.bak", RegexOptions.IgnoreCase),                      // *.bak, *.bak-2026..., *.bak1
        new(@"\.BKup", RegexOptions.IgnoreCase),
    ];

    /// <summary>True for workspace.json and anything under a top-level folder starting with '_'.</summary>
    public static bool IsBookkeeping(string relPath)
    {
        var first = relPath.Split('\\', '/')[0];
        return first.Equals(WorkspaceBaseline.ManifestFile, StringComparison.OrdinalIgnoreCase)
            || (first.StartsWith('_') && relPath.Contains('\\') | relPath.Contains('/'));
    }

    static string? SkipReason(string rel)
    {
        var parts = rel.Split('\\');
        if (parts[0].StartsWith("_modkit", StringComparison.OrdinalIgnoreCase)) return "installer backup folder";
        if (IsBookkeeping(rel)) return "name reserved for the workspace's own files";
        var name = parts[^1];
        if (Backups.Any(r => r.IsMatch(name))) return "backup made by a tool, not game data";
        return null;
    }

    public static CopyPlan Plan(string sourceDir)
    {
        var files = new List<CopyEntry>(); var skipped = new List<string>();
        foreach (var full in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceDir, full).Replace('/', '\\');
            var why = SkipReason(rel);
            if (why != null) skipped.Add($"{rel}: {why}");
            else files.Add(new CopyEntry(rel, new FileInfo(full).Length));
        }
        files.Sort((a, b) => string.Compare(a.RelPath, b.RelPath, StringComparison.OrdinalIgnoreCase));
        return new CopyPlan(files, skipped, files.Sum(f => f.Size));
    }
}
