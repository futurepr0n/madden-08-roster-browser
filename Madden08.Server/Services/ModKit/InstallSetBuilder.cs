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
    public static InstallSet Build(string workspaceDir, WorkspaceManifest m)
    {
        var warnings = new List<string>();
        if (m.BaselineComputedLate)
            warnings.Add("This workspace's baseline was recorded after it was created, so edits made before then aren't detected as changes.");

        // Fold pending roster edits (extracted from DB_TEMPLATES entry 5) back into the workspace's DB_TEMPLATES.
        var extracted = Path.Combine(workspaceDir, WorkspaceBaseline.ExtractedRoster);
        if (WorkspaceBaseline.ExtractedRosterChanged(workspaceDir, m))
        {
            var dbt = Path.Combine(workspaceDir, "DB_TEMPLATES.dat");
            TerfEntryWriter.ReplaceEntry(dbt, 5, File.ReadAllBytes(extracted), dbt);
        }

        var files = WorkspaceBaseline.ChangedFiles(workspaceDir, m);

        string? rosterSource = null;
        if (files.Contains("DB_TEMPLATES.dat", StringComparer.OrdinalIgnoreCase) && File.Exists(extracted))
            rosterSource = extracted;
        else
        {
            var ros = files.FirstOrDefault(f => f.EndsWith(".ros", StringComparison.OrdinalIgnoreCase));
            if (ros != null) rosterSource = Path.Combine(workspaceDir, ros);
            if (files.Count(f => f.EndsWith(".ros", StringComparison.OrdinalIgnoreCase)) > 1)
                warnings.Add($"Several roster files changed; '{ros}' is the one written into the game's roster file(s).");
        }

        return new InstallSet(files, rosterSource, warnings);
    }
}
