using System.Text.Json;

namespace Madden08.Server.Services.ModKit;

public record InstallReport(bool Success, string? Error, List<string> Installed, List<string> NotInstalled, string? InstallDir, List<string> Warnings)
{
    public static InstallReport Fail(string error) => new(false, error, [], [], null, []);
}

/// <summary>
/// Installs a workspace into the game's data folder (Documents\Madden NFL 08), reversibly:
/// - _modkit_originals\  : each file as it was before the first install by this tool (written once, never overwritten)
/// - _modkit_installs\&lt;time&gt;\ : the files each install replaced, plus install.json (workspace, names, hashes)
/// Only files that already exist in the target are written; roster changes go into the chosen Rosters\*.ros files
/// (the game takes coaches/rosters from the loaded roster file — verified 2026-12-11).
/// </summary>
public static class ModInstaller
{
    public const string OriginalsDir = "_modkit_originals";
    public const string InstallsDir = "_modkit_installs";
    /// <summary>Copies of what Restore/forced Undo replaced, so even those steps are reversible by hand.</summary>
    public const string RestoreBackupsDir = "_modkit_restore_backups";
    const string GameRunningError = "Madden is running; close the game first.";

    record Item(string Source, string RelPath);
    record FileRecord(string name, string oldSha256, string newSha256);
    record InstallLog(string workspaceId, DateTime time, List<FileRecord> files);

    public static InstallReport Install(string workspaceDir, InstallSet set, string targetDir, IReadOnlyList<string> rosterTargets,
                                        Func<bool> gameRunning, string workspaceId)
    {
        if (gameRunning()) return InstallReport.Fail(GameRunningError);
        if (!Directory.Exists(targetDir)) return InstallReport.Fail($"Folder not found: {targetDir}");

        var items = new List<Item>();
        var notInstalled = new List<string>();
        foreach (var f in set.Files)
        {
            if (File.Exists(Path.Combine(targetDir, f))) items.Add(new Item(Path.Combine(workspaceDir, f), f));
            else notInstalled.Add(f);
        }
        if (set.RosterSource != null)
            foreach (var r in rosterTargets)
            {
                var rel = Path.GetRelativePath(targetDir, r);
                if (rel.StartsWith("..") || !File.Exists(r)) { notInstalled.Add(r); continue; }
                items.Add(new Item(set.RosterSource, rel));
            }
        items = items.GroupBy(i => i.RelPath, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();   // write and back up each file once
        if (items.Count == 0)
            return new InstallReport(true, null, [], notInstalled, null, [.. set.Warnings, "Nothing to install."]);

        var installDir = UniqueDir(Path.Combine(targetDir, InstallsDir, DateTime.Now.ToString("yyyyMMdd_HHmmss")));
        var log = new List<FileRecord>();
        var installed = new List<string>();
        try
        {
            foreach (var it in items)
            {
                var dest = Path.Combine(targetDir, it.RelPath);
                var original = Path.Combine(targetDir, OriginalsDir, it.RelPath);
                if (!File.Exists(original)) CopyMakingDirs(dest, original);
                CopyMakingDirs(dest, Path.Combine(installDir, it.RelPath));
                var oldHash = WorkspaceBaseline.Sha256(dest);
                ReplaceAtomically(it.Source, dest);
                log.Add(new FileRecord(it.RelPath, oldHash, WorkspaceBaseline.Sha256(dest)));
                installed.Add(it.RelPath);
            }
        }
        catch (Exception ex)
        {
            return new InstallReport(false, $"Install stopped: {ex.Message}. Files installed so far can be undone.", installed, notInstalled, installDir, set.Warnings);
        }
        finally
        {
            WriteLog(installDir, new InstallLog(workspaceId, DateTime.Now, log));   // always, so Undo can see a partial install
        }
        return new InstallReport(true, null, installed, notInstalled, installDir, set.Warnings);
    }

    /// <summary>Puts back the files the most recent install replaced, then removes that install's record.</summary>
    /// <param name="force">Undo even when a file was changed after the install (the current file is backed up first).</param>
    public static InstallReport UndoLast(string targetDir, Func<bool> gameRunning, bool force = false)
    {
        if (gameRunning()) return InstallReport.Fail(GameRunningError);
        var root = Path.Combine(targetDir, InstallsDir);
        var last = Directory.Exists(root) ? Directory.GetDirectories(root).OrderBy(d => d, StringComparer.Ordinal).LastOrDefault() : null;
        if (last == null) return InstallReport.Fail("There is no install to undo.");
        InstallLog? log;
        try { log = JsonSerializer.Deserialize<InstallLog>(File.ReadAllText(Path.Combine(last, "install.json"))); }
        catch (Exception ex) when (ex is IOException or JsonException) { log = null; }
        if (log == null)
            return InstallReport.Fail($"The install record in {last} is missing or unreadable; undo it by hand from the files in that folder, or delete the folder to undo an earlier install.");

        var changedSince = log.files
            .Where(f => File.Exists(Path.Combine(targetDir, f.name)) &&
                        !WorkspaceBaseline.Sha256(Path.Combine(targetDir, f.name)).Equals(f.newSha256, StringComparison.OrdinalIgnoreCase))
            .Select(f => f.name).ToList();
        if (changedSince.Count > 0 && !force)
            return InstallReport.Fail($"These files changed after the install (by the game, another tool or you): {string.Join(", ", changedSince)}. Undo would overwrite those changes; choose Force to undo anyway (they'll be backed up).");

        var restored = new List<string>();
        try
        {
            if (changedSince.Count > 0) BackupCurrent(targetDir, changedSince, "undo");
            foreach (var f in log.files)
            {
                ReplaceAtomically(Path.Combine(last, f.name), Path.Combine(targetDir, f.name));
                restored.Add(f.name);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new InstallReport(false, $"Undo stopped after {restored.Count} file(s): {ex.Message}", restored, [], last, []);
        }
        Directory.Delete(last, true);
        return new InstallReport(true, null, restored, [], last, []);
    }

    static string BackupCurrent(string targetDir, IEnumerable<string> relPaths, string why)
    {
        var dir = UniqueDir(Path.Combine(targetDir, RestoreBackupsDir, $"{DateTime.Now:yyyyMMdd_HHmmss}_{why}"));
        foreach (var rel in relPaths)
        {
            var cur = Path.Combine(targetDir, rel);
            if (File.Exists(cur)) CopyMakingDirs(cur, Path.Combine(dir, rel));
        }
        return dir;
    }

    /// <summary>Puts back every file as it was before the first install by this tool. Keeps the originals.</summary>
    public static InstallReport RestoreOriginals(string targetDir, Func<bool> gameRunning)
    {
        if (gameRunning()) return InstallReport.Fail(GameRunningError);
        var root = Path.Combine(targetDir, OriginalsDir);
        if (!Directory.Exists(root)) return InstallReport.Fail("Nothing has been installed by this tool here.");
        var originals = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
        BackupCurrent(targetDir, originals.Select(f => Path.GetRelativePath(root, f)), "restore");
        var restored = new List<string>();
        foreach (var f in originals)
        {
            var rel = Path.GetRelativePath(root, f);
            ReplaceAtomically(f, Path.Combine(targetDir, rel));
            restored.Add(rel);
        }
        var installs = Path.Combine(targetDir, InstallsDir);
        if (Directory.Exists(installs)) Directory.Delete(installs, true);   // nothing left to undo
        return new InstallReport(true, null, restored, [], null, []);
    }

    /// <summary>Target files whose content differs from the workspace's baseline (the target isn't what the workspace started from).</summary>
    public static List<string> TargetMismatch(string targetDir, WorkspaceManifest m) =>
        m.SourceHashes
            .Where(kv => File.Exists(Path.Combine(targetDir, kv.Key)) &&
                         !WorkspaceBaseline.Sha256(Path.Combine(targetDir, kv.Key)).Equals(kv.Value, StringComparison.OrdinalIgnoreCase))
            .Select(kv => kv.Key).OrderBy(n => n).ToList();

    static void WriteLog(string dir, InstallLog log)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "install.json"), JsonSerializer.Serialize(log, new JsonSerializerOptions { WriteIndented = true }));
    }

    static string UniqueDir(string dir)
    {
        var d = dir;
        for (int n = 2; Directory.Exists(d); n++) d = $"{dir}_{n}";
        Directory.CreateDirectory(d);
        return d;
    }

    static void CopyMakingDirs(string src, string dest)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        File.Copy(src, dest, true);
    }

    /// <summary>Stage next to the destination, then swap in, so a failure never leaves a half-written game file.</summary>
    static void ReplaceAtomically(string src, string dest)
    {
        var tmp = dest + ".installing";
        File.Copy(src, tmp, true);
        try
        {
            if (File.Exists(dest)) File.Replace(tmp, dest, null);
            else File.Move(tmp, dest);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
}
