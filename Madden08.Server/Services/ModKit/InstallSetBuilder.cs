namespace Madden08.Server.Services.ModKit;

/// <summary>
/// What an install of a workspace writes.
/// Files: changed top-level workspace files (copied to the target folder).
/// RosterSource: the roster to write into the roster file(s) the game loads (Documents\Madden NFL 08\Rosters\*.ros);
/// verified 2026-12-11 that the game takes coaches/rosters from the loaded roster file, not DB_TEMPLATES.
/// </summary>
public record InstallSet(List<string> Files, string? RosterSource, List<string> Warnings);

public static class InstallSetBuilder
{
    /// <summary>
    /// What an install would write, without changing anything (for previews). Pending roster edits count
    /// DB_TEMPLATES.dat as changed even before they're written back.
    /// </summary>
    public static InstallSet Plan(string workspaceDir, WorkspaceManifest m)
    {
        var warnings = new List<string>();
        if (m.BaselineComputedLate)
            warnings.Add("This workspace's baseline was recorded after it was created, so edits made before then aren't detected as changes.");
        var extracted = WorkspaceBaseline.ExtractedRosterPath(workspaceDir);
        var files = WorkspaceBaseline.ChangedFiles(workspaceDir, m);
        if (WorkspaceBaseline.ExtractedRosterChanged(workspaceDir, m) && !files.Contains("DB_TEMPLATES.dat", StringComparer.OrdinalIgnoreCase))
            files = [.. files, "DB_TEMPLATES.dat"];

        string? rosterSource = null;
        if (files.Contains("DB_TEMPLATES.dat", StringComparer.OrdinalIgnoreCase) && File.Exists(extracted))
            rosterSource = extracted;
        else
        {
            // Older flat workspaces keep the edited roster at the top level; push it into the chosen roster files.
            // Rosters inside folders (Rosters\x.ros) mirror the game and install to their own path instead.
            var rosters = files.Where(f => f.EndsWith(".ros", StringComparison.OrdinalIgnoreCase) && !f.Contains('\\')).ToList();
            if (rosters.Count > 0) rosterSource = Path.Combine(workspaceDir, rosters[0]);
            if (rosters.Count > 1)
                warnings.Add($"Several roster files changed; '{rosters[0]}' is the one written into the game's roster file(s).");
        }
        return new InstallSet(files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList(), rosterSource, warnings);
    }

    /// <summary>Writes pending roster edits back into the workspace's DB_TEMPLATES, then returns the plan. Install only.</summary>
    public static InstallSet Build(string workspaceDir, WorkspaceManifest m)
    {
        var extracted = WorkspaceBaseline.ExtractedRosterPath(workspaceDir);
        if (WorkspaceBaseline.ExtractedRosterChanged(workspaceDir, m))
        {
            var dbt = Path.Combine(workspaceDir, "DB_TEMPLATES.dat");
            TerfEntryWriter.ReplaceEntry(dbt, 5, File.ReadAllBytes(extracted), dbt);
        }
        return Plan(workspaceDir, m);
    }
}
