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
        lock (TdbGate.Lock)
        {
            using var api = MaddenAPI.Open(tmp);
            var r = TdbDiff.Apply(api, changes, overwrite);
            if (r.Applied > 0) api.CompactAndSave();
            return (r, tmp);
        }
    }

    public static PackApplyReport ApplyToWorkspace(ModPack p, string workspaceDir, Func<FieldChange, bool> overwriteConflict, bool dryRun)
    {
        // ---- validate everything before writing anything ----
        foreach (var f in p.Files.Keys)
            if (f != Path.GetFileName(f) || f.StartsWith('.') || f.Equals("workspace.json", StringComparison.OrdinalIgnoreCase))
                return Fail($"The pack contains a file with an unsafe name: '{f}'.");
        var gd = Path.Combine(workspaceDir, "GAMEDATA.dat");
        List<TerfReader.FileEntry>? gdEntries = null;
        if (p.GamedataEntries.Count > 0)
        {
            if (!File.Exists(gd) && !p.Files.ContainsKey("GAMEDATA.dat")) return Fail("The pack changes playbooks but this workspace has no GAMEDATA.dat.");
            gdEntries = TerfReader.Read(File.Exists(gd) ? gd : throw new InvalidOperationException());
            var bad = p.GamedataEntries.Keys.Where(i => i < 0 || i >= gdEntries.Count).ToList();
            if (bad.Count > 0) return Fail($"The pack replaces GAMEDATA entries this file doesn't have: {string.Join(", ", bad)} (it has {gdEntries.Count}).");
        }
        var dbt = Path.Combine(workspaceDir, "DB_TEMPLATES.dat");
        var extracted = WorkspaceBaseline.ExtractedRosterPath(workspaceDir);
        string? rosterPath = null; bool viaDbt = false;
        if (p.RosterChanges.Count > 0)
        {
            if (File.Exists(dbt)) viaDbt = true;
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
                foreach (var f in files) File.WriteAllBytes(Path.Combine(workspaceDir, f), p.Files[f]);
                foreach (var i in entries) TerfEntryWriter.ReplaceEntry(gd, i, p.GamedataEntries[i], gd);
                if (tmp != null && rr.Applied > 0)
                {
                    if (viaDbt)
                    {
                        TerfEntryWriter.ReplaceEntry(dbt, 5, File.ReadAllBytes(tmp), dbt);
                        if (File.Exists(extracted)) File.Copy(tmp, extracted, true);
                    }
                    else File.Copy(tmp, rosterPath!, true);
                }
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
    public static PackApplyReport ApplyToRoster(ModPack p, string rosterPath, Func<FieldChange, bool> overwriteConflict, bool dryRun)
    {
        if (!File.Exists(rosterPath)) return Fail($"Not found: {rosterPath}");
        var (rr, tmp) = ApplyChangesToCopy(rosterPath, p.RosterChanges, overwriteConflict);
        try
        {
            if (!dryRun && rr.Applied > 0)
            {
                File.Copy(rosterPath, $"{rosterPath}.before_pack_{DateTime.Now:yyyyMMdd_HHmmss}", false);
                File.Copy(tmp, rosterPath, true);
            }
            return new(true, null, rr.Applied, rr.AlreadyApplied, rr.Conflicts, rr.Missing, [], []);
        }
        finally { File.Delete(tmp); }
    }
}
