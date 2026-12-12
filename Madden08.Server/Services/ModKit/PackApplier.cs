using Madden08.API;
using Madden08.API.IO;
using Madden08.Server.Services.Playbook;

namespace Madden08.Server.Services.ModKit;

public record PackApplyReport(bool Success, string? Error, int Applied, int AlreadyApplied, List<FieldChange> Conflicts,
                              List<FieldChange> Missing, List<string> EntriesReplaced, List<string> FilesReplaced);

/// <summary>Applies a pack to a workspace (keeps the player's own edits, reports conflicts) or to a roster/franchise file.</summary>
public static class PackApplier
{
    static PackApplyReport Fail(string e) => new(false, e, 0, 0, [], [], [], []);

    /// <summary>Applies roster changes to a temp copy of rosterPath; returns the result and the temp copy (caller keeps or deletes).</summary>
    static (ApplyResult Result, string Temp) ApplyChangesToCopy(string rosterPath, IEnumerable<FieldChange> changes, Func<FieldChange, bool> overwrite)
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"papply_{Guid.NewGuid():N}{Path.GetExtension(rosterPath)}");
        File.Copy(rosterPath, tmp);
        try
        {
            lock (TdbGate.Lock)
            {
                using var api = MaddenAPI.Open(tmp);
                var r = TdbDiff.Apply(api, changes, overwrite);
                if (r.Applied > 0) api.CompactAndSave();
                return (r, tmp);
            }
        }
        catch { File.Delete(tmp); throw; }
    }

    public static PackApplyReport ApplyToWorkspace(ModPack p, string workspaceDir, Func<FieldChange, bool> overwriteConflict, bool dryRun)
    {
        // ---- validate everything before writing anything ----
        foreach (var f in p.Files.Keys)
            if (f != Path.GetFileName(f) || f.StartsWith('.') || f.Equals("workspace.json", StringComparison.OrdinalIgnoreCase))
                return Fail($"The pack contains a file with an unsafe name: '{f}'.");
        if (p.Files.ContainsKey("GAMEDATA.dat") && p.GamedataEntries.Count > 0)
            return Fail("The pack contains both a whole GAMEDATA.dat and separate playbook entries; it's damaged or hand-made.");
        if (p.Files.ContainsKey("DB_TEMPLATES.dat") && p.RosterChanges.Count > 0 && p.RosterTarget is null or "DB_TEMPLATES.dat")
            return Fail("The pack contains both a whole DB_TEMPLATES.dat and roster changes for it; it's damaged or hand-made.");
        var gd = Path.Combine(workspaceDir, "GAMEDATA.dat");
        List<TerfReader.FileEntry>? gdEntries = null;
        if (p.GamedataEntries.Count > 0)
        {
            if (!File.Exists(gd)) return Fail("The pack changes playbooks but this workspace has no GAMEDATA.dat.");
            gdEntries = TerfReader.Read(gd);
            var bad = p.GamedataEntries.Keys.Where(i => i < 0 || i >= gdEntries.Count).ToList();
            if (bad.Count > 0) return Fail($"The pack replaces GAMEDATA entries this file doesn't have: {string.Join(", ", bad)} (it has {gdEntries.Count}).");
        }
        var dbt = Path.Combine(workspaceDir, "DB_TEMPLATES.dat");
        var extracted = WorkspaceBaseline.ExtractedRosterPath(workspaceDir);
        string? rosterPath = null; bool viaDbt = false;
        if (p.RosterChanges.Count > 0)
        {
            // The roster the changes came from (recorded at export); older packs: DB_TEMPLATES, else the first .ros.
            var named = p.RosterTarget != null && p.RosterTarget == Path.GetFileName(p.RosterTarget)
                        && p.RosterTarget.EndsWith(".ros", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(workspaceDir, p.RosterTarget))
                ? Path.Combine(workspaceDir, p.RosterTarget) : null;
            if (named != null) rosterPath = named;
            else if (File.Exists(dbt) && p.RosterTarget is null or "DB_TEMPLATES.dat") viaDbt = true;
            else rosterPath = Directory.GetFiles(workspaceDir, "*.ros").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            if (!viaDbt && rosterPath == null) return Fail("The pack has roster changes but this workspace has no roster (DB_TEMPLATES.dat or a .ros file).");
        }

        // ---- roster changes (computed on a copy; kept only when not a dry run) ----
        ApplyResult rr = new(0, 0, [], []);
        string? tmp = null, tmpBase = null;
        try
        {
            if (p.RosterChanges.Count > 0)
            {
                if (viaDbt)
                {
                    if (File.Exists(extracted)) rosterPath = extracted;
                    else { tmpBase = Path.Combine(Path.GetTempPath(), $"pdbt5_{Guid.NewGuid():N}.ros"); File.WriteAllBytes(tmpBase, TerfReader.ReadEntry(dbt, 5).Data); rosterPath = tmpBase; }
                }
                (rr, tmp) = ApplyChangesToCopy(rosterPath!, p.RosterChanges, overwriteConflict);
            }

            var entries = p.GamedataEntries.Where(kv => !gdEntries![kv.Key].Data.AsSpan().SequenceEqual(kv.Value))
                                           .Select(kv => kv.Key).Order().ToList();
            var files = p.Files.Where(kv => { var t = Path.Combine(workspaceDir, kv.Key); return !File.Exists(t) || !File.ReadAllBytes(t).AsSpan().SequenceEqual(kv.Value); })
                               .Select(kv => kv.Key).ToList();

            if (!dryRun)
            {
                // Stage every output next to its target, then move them all into place: a failure while staging
                // leaves the workspace untouched.
                var staged = new List<(string Tmp, string Target)>();
                string Stage(string target) { var t = target + ".packtmp"; staged.Add((t, target)); return t; }
                try
                {
                    foreach (var f in files) File.WriteAllBytes(Stage(Path.Combine(workspaceDir, f)), p.Files[f]);
                    if (entries.Count > 0)
                    {
                        var gdTmp = Stage(gd);
                        File.Copy(gd, gdTmp, true);
                        foreach (var i in entries) TerfEntryWriter.ReplaceEntry(gdTmp, i, p.GamedataEntries[i], gdTmp);
                    }
                    if (tmp != null && rr.Applied > 0)
                    {
                        if (viaDbt)
                        {
                            TerfEntryWriter.ReplaceEntry(dbt, 5, File.ReadAllBytes(tmp), Stage(dbt));
                            if (File.Exists(extracted)) File.Copy(tmp, Stage(extracted), true);
                        }
                        else File.Copy(tmp, Stage(rosterPath!), true);
                    }
                }
                catch { foreach (var (t, _) in staged) if (File.Exists(t)) File.Delete(t); throw; }
                foreach (var (t, target) in staged) File.Move(t, target, true);
            }
            return new(true, null, rr.Applied, rr.AlreadyApplied, rr.Conflicts, rr.Missing,
                       entries.Select(i => $"GAMEDATA entry {i}").ToList(), files);
        }
        finally
        {
            if (tmp != null) File.Delete(tmp);
            if (tmpBase != null) File.Delete(tmpBase);
        }
    }

    /// <summary>Applies the pack's roster changes to a roster or franchise file; backs it up first (.before_pack_&lt;time&gt;).</summary>
    /// <summary>Throws when rosterPath must not be written (game folders, or outside workspaces/scratch).</summary>
    public static void EnsureWritable(string rosterPath, GameWriteGuard guard) => guard.Ensure(rosterPath);

    public static PackApplyReport ApplyToRoster(ModPack p, string rosterPath, Func<FieldChange, bool> overwriteConflict, bool dryRun)
    {
        if (!File.Exists(rosterPath)) return Fail($"Not found: {rosterPath}");
        if (!dryRun)
            try { EnsureWritable(rosterPath, GameWriteGuard.Default); }
            catch (UnauthorizedAccessException e) { return Fail(e.Message); }
        var (rr, tmp) = ApplyChangesToCopy(rosterPath, p.RosterChanges, overwriteConflict);
        try
        {
            if (!dryRun && rr.Applied > 0)
            {
                File.Copy(rosterPath, $"{rosterPath}.before_pack_{DateTime.Now:yyyyMMdd_HHmmss_fff}", false);
                File.Copy(tmp, rosterPath, true);
            }
            return new(true, null, rr.Applied, rr.AlreadyApplied, rr.Conflicts, rr.Missing, [], []);
        }
        finally { File.Delete(tmp); }
    }
}
