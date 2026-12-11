using Madden08.API.IO;

namespace Madden08.Server.Services.ModKit;

public record ExportResult(bool Success, string? Error, string? PackPath, List<string> Warnings, int RosterChanges, int Entries, int Files);

/// <summary>
/// Builds a pack from a workspace: the roster as field changes (against the workspace's source), changed
/// GAMEDATA playbook entries as whole entries, other changed files whole. wholeFiles = every changed file whole.
/// </summary>
public static class PackExporter
{
    public static ExportResult Export(string workspaceDir, WorkspaceManifest m, PackMeta meta, string outPath, bool wholeFiles)
    {
        var warnings = new List<string>();
        var set = InstallSetBuilder.Build(workspaceDir, m);   // writes pending roster edits back first
        warnings.AddRange(set.Warnings);
        var pack = new ModPack { Meta = meta };
        string Src(string f) => Path.Combine(m.SourceDirectory, f);
        bool SourceIntact(string f) => File.Exists(Src(f)) && m.SourceHashes.TryGetValue(f, out var h) && WorkspaceBaseline.Sha256(Src(f)) == h;

        foreach (var f in set.Files)
        {
            if (m.SourceHashes.TryGetValue(f, out var h)) pack.Base[f] = h;
            var path = Path.Combine(workspaceDir, f);
            bool rosterFromDbt = set.RosterSource != null
                && Path.GetFullPath(set.RosterSource) == Path.GetFullPath(WorkspaceBaseline.ExtractedRosterPath(workspaceDir));
            bool isRoster = set.RosterSource != null && (Path.GetFullPath(set.RosterSource) == Path.GetFullPath(path)
                            || (rosterFromDbt && f.Equals("DB_TEMPLATES.dat", StringComparison.OrdinalIgnoreCase)));
            bool isGamedata = f.Equals("GAMEDATA.dat", StringComparison.OrdinalIgnoreCase);
            if (wholeFiles || (!isRoster && !isGamedata)) { pack.Files[f] = File.ReadAllBytes(path); continue; }

            if (!SourceIntact(f))
                return new(false, $"'{f}' in the workspace's source folder has changed since the workspace was created, so its changes can't be worked out field by field. Export with whole files instead.", null, warnings, 0, 0, 0);

            if (isGamedata)
            {
                var a = TerfReader.Read(Src(f)); var b = TerfReader.Read(path);
                if (a.Count != b.Count) { pack.Files[f] = File.ReadAllBytes(path); warnings.Add($"{f}: entry count changed; included as a whole file."); continue; }
                for (int i = 0; i < b.Count; i++)
                    if (!a[i].Data.AsSpan().SequenceEqual(b[i].Data)) pack.GamedataEntries[i] = b[i].Data;
                continue;
            }

            // Roster: a .ros directly, or DB_TEMPLATES entry 5 (other DB_TEMPLATES entries changed → whole file).
            string baseRos, editedRos; string? tmp = null;
            if (f.Equals("DB_TEMPLATES.dat", StringComparison.OrdinalIgnoreCase))
            {
                var a = TerfReader.Read(Src(f)); var b = TerfReader.Read(path);
                if (a.Count != b.Count || Enumerable.Range(0, b.Count).Any(i => i != 5 && !a[i].Data.AsSpan().SequenceEqual(b[i].Data)))
                { pack.Files[f] = File.ReadAllBytes(path); warnings.Add($"{f}: more than the roster changed; included as a whole file."); continue; }
                tmp = Path.Combine(Path.GetTempPath(), $"pexbase_{Guid.NewGuid():N}.ros");
                File.WriteAllBytes(tmp, a[5].Data);
                baseRos = tmp; editedRos = set.RosterSource!;
            }
            else { baseRos = Src(f); editedRos = path; }
            try
            {
                var d = TdbDiff.Diff(baseRos, editedRos);
                pack.RosterChanges.AddRange(d.Changes);
                pack.RosterTarget = f;
                warnings.AddRange(d.Warnings);
            }
            finally { if (tmp != null) File.Delete(tmp); }
        }

        if (pack.RosterChanges.Count == 0 && pack.GamedataEntries.Count == 0 && pack.Files.Count == 0)
            warnings.Add("The workspace has no changes since it was created; the pack is empty.");
        ModPack.Write(pack, outPath);
        return new(true, null, outPath, warnings, pack.RosterChanges.Count, pack.GamedataEntries.Count, pack.Files.Count);
    }
}
