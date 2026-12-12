using System.Security.Cryptography;
using Madden08.API.IO;

namespace Madden08.Server.Services.ModKit;

/// <summary>
/// What a workspace started from, and what has changed since. The baseline is a SHA-256 per top-level file,
/// recorded in workspace.json when the workspace is created.
/// </summary>
public static class WorkspaceBaseline
{
    public const string ManifestFile = "workspace.json";
    /// <summary>Roster extracted from DB_TEMPLATES entry 5 when it's opened for editing (WorkspaceService).</summary>
    public static string ExtractedRosterPath(string workspaceDir) => Path.Combine(workspaceDir, "_extracted", "roster_entry5.ros");

    public static string Sha256(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    /// <summary>SHA-256 of every workspace file, recursively, keyed by relative path ('\\' separators);
    /// bookkeeping (workspace.json, folders starting with '_') is ignored.</summary>
    public static Dictionary<string, string> HashFolder(string dir) =>
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .Select(f => (full: f, rel: Path.GetRelativePath(dir, f).Replace('/', '\\')))
            .Where(x => !WorkspaceCopyRules.IsBookkeeping(x.rel))
            .ToDictionary(x => x.rel, x => Sha256(x.full), StringComparer.OrdinalIgnoreCase);

    /// <summary>Files (relative paths) whose content differs from the baseline (new files count as changed).</summary>
    public static List<string> ChangedFiles(string workspaceDir, WorkspaceManifest m) =>
        HashFolder(workspaceDir)
            .Where(kv => !m.SourceHashes.TryGetValue(kv.Key, out var h) || !h.Equals(kv.Value, StringComparison.OrdinalIgnoreCase))
            .Select(kv => kv.Key)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// True when the roster extracted from DB_TEMPLATES (entry 5) has edits not yet written back into the
    /// workspace's DB_TEMPLATES.dat (compared with its current entry 5).
    /// </summary>
    public static bool ExtractedRosterChanged(string workspaceDir, WorkspaceManifest m)
    {
        var ros = ExtractedRosterPath(workspaceDir);
        var dbt = Path.Combine(workspaceDir, "DB_TEMPLATES.dat");
        if (!File.Exists(ros) || !File.Exists(dbt)) return false;
        var current = TerfReader.ReadEntry(dbt, 5).Data;
        return !File.ReadAllBytes(ros).AsSpan().SequenceEqual(current);
    }
}
