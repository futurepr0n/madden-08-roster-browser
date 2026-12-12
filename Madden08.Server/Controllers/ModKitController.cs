using Madden08.Server.Services;
using Madden08.Server.Services.ModKit;
using Madden08.Server.Services.ModKit.GamepadIcons;
using Madden08.Server.Services.Playbook;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

/// <summary>Installs the active workspace (the mod project) into the game, reversibly.</summary>
[ApiController]
[Route("api/modkit")]
public class ModKitController : ControllerBase
{
    private readonly WorkspaceService _workspaces;
    private readonly MaddenService _roster;

    public ModKitController(WorkspaceService workspaces, MaddenService roster, GameSettings settings)
    {
        _workspaces = workspaces;
        _roster = roster;
        _settings = settings;
    }

    private readonly GameSettings _settings;
    /// <summary>The game's data folder from Settings (Documents\Madden NFL 08 unless changed).</summary>
    string DefaultTargetDir => _settings.Load().DataDir ?? throw new InvalidOperationException("The game's data folder isn't set up.");

    static readonly object OpLock = new();   // one install/undo/restore at a time (they rewrite the same files)

    /// <summary>Active workspace and its manifest. Reads only; the baseline is computed in memory if missing.</summary>
    (string dir, WorkspaceManifest m)? Active()
    {
        if (!_workspaces.HasActiveWorkspace) return null;
        var dir = _workspaces.WorkspaceDirectory!;
        var m = WorkspaceService.ReadManifest(dir);
        if (m.SourceHashes.Count == 0) { m.SourceHashes = WorkspaceBaseline.HashFolder(dir); m.BaselineComputedLate = true; }
        return (dir, m);
    }

    [HttpGet("preview")]
    public IActionResult Preview([FromQuery] string? targetDir = null)
    {
        if (Active() is not var (dir, m)) return BadRequest(new { error = "No active workspace" });
        var target = DefaultTargetDir;
        var set = InstallSetBuilder.Plan(dir, m);
        var rostersDir = Path.Combine(target, "Rosters");
        return Ok(new
        {
            target,
            targetExists = Directory.Exists(target),
            files = set.Files,
            notInstalled = set.Files.Where(f => !System.IO.File.Exists(Path.Combine(target, f))).ToList(),
            rosterSource = set.RosterSource == null ? null : Path.GetFileName(set.RosterSource),
            rosterCandidates = Directory.Exists(rostersDir) ? Directory.GetFiles(rostersDir, "*.ros").Select(Path.GetFileName).OrderBy(n => n).ToList() : [],
            rosterTargets = m.RosterTargets,
            targetMismatch = Directory.Exists(target) ? ModInstaller.TargetMismatch(target, m) : [],
            warnings = _roster.IsDirty ? [.. set.Warnings, "The open roster has unsaved edits; they will be saved when you install."] : set.Warnings,
            rosterUnsaved = _roster.IsDirty,
            hasOriginals = Directory.Exists(Path.Combine(target, ModInstaller.OriginalsDir)),
            installCount = Directory.Exists(Path.Combine(target, ModInstaller.InstallsDir))
                ? Directory.GetDirectories(Path.Combine(target, ModInstaller.InstallsDir)).Length : 0
        });
    }

    public record ButtonLabelsRequest(string Style);

    /// <summary>Gamepad button label style of the workspace's DB_TEMPLATES (generic Game Pad set shown).</summary>
    [HttpGet("buttonlabels")]
    public IActionResult GetButtonLabels()
    {
        if (Active() is not var (dir, _)) return BadRequest(new { error = "No active workspace" });
        var dbt = Path.Combine(dir, "DB_TEMPLATES.dat");
        if (!System.IO.File.Exists(dbt)) return BadRequest(new { error = "The workspace has no DB_TEMPLATES.dat" });
        var all = ButtonLabels.Read(dbt);
        return Ok(new
        {
            style = ButtonLabels.Detect(all).ToString(),
            generic = all.Where(l => l.Type == ButtonLabels.GenericGamePad).OrderBy(l => l.Button).Select(l => l.Text).ToList()
        });
    }

    /// <summary>Relabels the numbered gamepad sets in the workspace. Reaches the game with Install to Game.</summary>
    [HttpPost("buttonlabels")]
    public IActionResult SetButtonLabels([FromBody] ButtonLabelsRequest req)
    {
        if (Active() is not var (dir, m)) return BadRequest(new { error = "No active workspace" });
        var dbt = Path.Combine(dir, "DB_TEMPLATES.dat");
        if (!System.IO.File.Exists(dbt)) return BadRequest(new { error = "The workspace has no DB_TEMPLATES.dat" });
        var source = string.IsNullOrEmpty(m.SourceDirectory) ? null : Path.Combine(m.SourceDirectory, "DB_TEMPLATES.dat");
        if (!Enum.TryParse<ButtonLabelStyle>(req.Style, true, out var style))
            return BadRequest(new { error = "Style must be Numbers, Xbox or PlayStation" });
        try { ButtonLabels.Apply(dbt, style, source); }
        catch (InvalidOperationException e) { return BadRequest(new { error = e.Message }); }
        return GetButtonLabels();
    }

    public record GamepadRequest(string Style);

    static readonly HashSet<string> CustomNames = [.. Enumerable.Range(1, 12).Select(i => i.ToString()), "controller"];

    /// <summary>Gamepad style place list (every place that shows buttons) and which custom PNGs exist.</summary>
    [HttpGet("gamepad")]
    public IActionResult GetGamepad()
    {
        if (Active() is not var (dir, m)) return BadRequest(new { error = "No active workspace" });
        var f = _settings.Load();
        var dbt = Path.Combine(dir, "DB_TEMPLATES.dat");
        var custom = Path.Combine(dir, GamepadStyleApplier.CustomDirName);
        return Ok(new
        {
            style = System.IO.File.Exists(dbt) ? ButtonLabels.Detect(ButtonLabels.Read(dbt)).ToString() : "Numbers",
            places = GamepadPlaces.All.Select(p => new
            {
                name = p.Name, file = p.File, kind = p.Kind,
                available = GamepadStyleApplier.Available(dir, f, m, p.File)
            }),
            custom = Directory.Exists(custom) ? Directory.GetFiles(custom, "*.png").Select(Path.GetFileNameWithoutExtension).ToList() : []
        });
    }

    /// <summary>Applies a gamepad style to every mapped place in the workspace. Reaches the game with Install to Game.</summary>
    [HttpPost("gamepad")]
    public IActionResult SetGamepad([FromBody] GamepadRequest req)
    {
        if (Active() is not var (dir, m)) return BadRequest(new { error = "No active workspace" });
        if (!Enum.TryParse<GamepadStyle>(req.Style, true, out var style) || !Enum.IsDefined(style))
            return BadRequest(new { error = "Style must be Numbers, Xbox, PlayStation or Custom" });
        lock (OpLock)
        {
            try
            {
                return Ok(GamepadStyleApplier.Apply(dir, m, style, Path.Combine(dir, GamepadStyleApplier.CustomDirName), _settings.Load(), () => _roster.IsDirty));
            }
            catch (Exception e) { return BadRequest(new { error = e.Message }); }   // Apply is all-or-nothing, so nothing was written
        }
    }

    /// <summary>PNG of one button's icon in a style (button 1-12, or "controller" for the pad picture).</summary>
    [HttpGet("gamepad/preview/{style}/{button}")]
    public IActionResult GamepadPreview(string style, string button)
    {
        if (Active() is not var (dir, m)) return BadRequest(new { error = "No active workspace" });
        if (!Enum.TryParse<GamepadStyle>(style, true, out var st) || !CustomNames.Contains(button)) return BadRequest(new { error = "Unknown style or button" });
        var customDir = Path.Combine(dir, GamepadStyleApplier.CustomDirName);
        var f = _settings.Load();
        // Xbox icons come from the controller icons file: the workspace's, else the install folder's
        var iconsDir = System.IO.File.Exists(Path.Combine(dir, IconSets.IconsFile)) ? dir
            : Path.GetDirectoryName(GamepadStyleApplier.InstallFile(f.InstallDir ?? m.GameInstallDir, IconSets.IconsFile)) ?? dir;
        SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>? img = null;
        try
        {
            if (button == "controller") img = IconSets.ControllerPicture(st, customDir);
            else
            {
                var set = IconSets.Load(st, iconsDir, customDir);
                var b = int.Parse(button);
                if (set.Remove(b, out var one)) { img = one; }
                foreach (var other in set.Values) other.Dispose();
            }
            if (img == null) return NotFound();
            using var ms = new MemoryStream();
            SixLabors.ImageSharp.ImageExtensions.SaveAsPng(img, ms);
            return File(ms.ToArray(), "image/png");
        }
        finally { img?.Dispose(); }
    }

    /// <summary>Saves the user's PNG for a button (1-12) or "controller" under the workspace's _gamepad_custom folder.</summary>
    [HttpPost("gamepad/custom/{button}")]
    [RequestSizeLimit(8_000_000)]
    public IActionResult UploadGamepadCustom(string button, IFormFile file)
    {
        if (Active() is not var (dir, _)) return BadRequest(new { error = "No active workspace" });
        if (!CustomNames.Contains(button)) return BadRequest(new { error = "Button must be 1-12 or controller" });
        if (file == null || file.Length == 0) return BadRequest(new { error = "No file" });
        try
        {
            using var stream = file.OpenReadStream();
            var refused = IconSets.CheckCustomPng(stream);
            if (refused != null) return BadRequest(new { error = refused });
            stream.Position = 0;
            using var img = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(stream);
            lock (OpLock)
            {
                var custom = Path.Combine(dir, GamepadStyleApplier.CustomDirName);
                Directory.CreateDirectory(custom);
                SixLabors.ImageSharp.ImageExtensions.SaveAsPng(img, Path.Combine(custom, $"{button}.png"));
            }
            return Ok(new { button, width = img.Width, height = img.Height });
        }
        catch (Exception e) when (e is SixLabors.ImageSharp.ImageFormatException or IOException) { return BadRequest(new { error = "That picture can't be read: " + e.Message }); }
    }

    [HttpDelete("gamepad/custom/{button}")]
    public IActionResult DeleteGamepadCustom(string button)
    {
        if (Active() is not var (dir, _)) return BadRequest(new { error = "No active workspace" });
        if (!CustomNames.Contains(button)) return BadRequest(new { error = "Button must be 1-12 or controller" });
        var f = Path.Combine(dir, GamepadStyleApplier.CustomDirName, $"{button}.png");
        lock (OpLock) { if (System.IO.File.Exists(f)) System.IO.File.Delete(f); }
        return Ok(new { button });
    }

    public record RosterTargetsRequest(List<string> Files);

    /// <summary>Which Rosters\*.ros files installs write roster changes into (remembered in the workspace).</summary>
    [HttpPost("roster-targets")]
    public IActionResult SetRosterTargets([FromBody] RosterTargetsRequest req)
    {
        if (!_workspaces.HasActiveWorkspace) return BadRequest(new { error = "No active workspace" });
        var dir = _workspaces.WorkspaceDirectory!;
        var m = WorkspaceService.ReadManifest(dir);
        m.RosterTargets = req.Files.Select(Path.GetFileName).Where(n => !string.IsNullOrEmpty(n)).Select(n => n!).Distinct().ToList();
        WorkspaceService.WriteManifest(dir, m);
        return Ok(new { rosterTargets = m.RosterTargets });
    }

    public record TargetRequest(string? TargetDir);

    [HttpPost("install")]
    public IActionResult Install([FromBody] TargetRequest? req = null)
    {
        if (!_workspaces.HasActiveWorkspace) return BadRequest(new { error = "No active workspace" });
        var target = DefaultTargetDir;   // only the game data folder from Settings (TargetDir is ignored)
        lock (OpLock)
        {
            if (PlaybookService.IsGameRunning()) return BadRequest(new { error = "Madden is running; close the game first." });
            _roster.SaveIfDirty();                                   // install what the user sees, nothing more
            var dir = _workspaces.WorkspaceDirectory!;
            var m = WorkspaceService.ReadManifest(dir);
            WorkspaceService.EnsureBaseline(dir, m);
            var set = InstallSetBuilder.Build(dir, m);
            var rosters = m.RosterTargets.Select(n => Path.Combine(target, "Rosters", n)).ToList();
            var r = ModInstaller.Install(dir, set, target, rosters, PlaybookService.IsGameRunning, m.Id);
            return r.Success ? Ok(r) : BadRequest(new { error = r.Error, report = r });
        }
    }

    public record UndoRequest(string? TargetDir, bool Force = false);

    List<LinkIssue> RunCheck()
    {
        var dir = _workspaces.HasActiveWorkspace ? _workspaces.WorkspaceDirectory! : null;
        var dbt = dir != null && System.IO.File.Exists(Path.Combine(dir, "DB_TEMPLATES.dat"))
            ? Path.Combine(dir, "DB_TEMPLATES.dat") : PlaybookService.DefaultDbTemplatesPath;
        var gamedata = dir != null && System.IO.File.Exists(Path.Combine(dir, "GAMEDATA.dat"))
            ? Path.Combine(dir, "GAMEDATA.dat") : PlaybookService.DefaultGameDataTarget;
        var catalog = PlaybookCatalog.LoadCached(dbt);
        ISet<int>? valid = null;
        string? entriesError = null;
        if (!System.IO.File.Exists(gamedata)) entriesError = $"not found: {gamedata}";
        else
            try { valid = LinkInputs.ValidGameDataEntriesCached(gamedata); }
            catch (Exception ex) { entriesError = ex.Message; }
        var (teams, coaches) = _roster.Execute(api => LinkInputs.FromRoster(api));
        return LinkChecker.Check(teams, coaches, catalog, valid, entriesError);
    }

    /// <summary>Consistency check of teams, head coaches and playbooks in the open roster.</summary>
    [HttpGet("check")]
    public IActionResult Check()
    {
        if (!_roster.IsOpen) return Conflict(new { error = "Open a roster first (the check reads its teams and coaches)." });
        var issues = RunCheck();
        return Ok(new { issues, errors = issues.Count(i => i.Severity == "error"), warnings = issues.Count(i => i.Severity == "warning") });
    }

    public record FixRequest(List<string> Ids);

    /// <summary>Applies the suggested fix of each chosen issue to the open roster (marks it edited), then re-checks.</summary>
    [HttpPost("check/fix")]
    public IActionResult Fix([FromBody] FixRequest req)
    {
        if (!_roster.IsOpen) return Conflict(new { error = "Open a roster first." });
        var fixes = RunCheck().Where(i => req.Ids.Contains(i.Id) && i.Fix != null).Select(i => i.Fix!).ToList();
        foreach (var f in fixes)
        {
            if (f.Target == "team")
            {
                _roster.Execute(api =>
                {
                    var rows = api.GetTableRecords("TEAM");
                    // Raw write: the Team domain record doesn't map TOPB/TDPB, so a later team save can't overwrite it.
                    int row = Enumerable.Range(0, rows.Count).FirstOrDefault(i => Convert.ToInt32(rows[i]["TGID"]) == f.CoachRecord, -1);
                    return row >= 0 && api.SetFieldValue("TEAM", f.Side == "offense" ? "TOPB" : "TDPB", row, f.Value);
                });
                _roster.MarkDirty();
            }
            else
            {
                // HeadCoach.Record and Coach.Record are both the COCH row index (neither filters deleted rows).
                var coach = _roster.Execute(api => api.Coaches.FirstOrDefault(c => c.Record == f.CoachRecord));
                if (coach == null) continue;
                var strategy = f.Side == "offense"
                    ? coach.Strategy with { OffensePlaybook = (Madden08.API.Domain.Coach.OffensivePlaybook)f.Value }
                    : coach.Strategy with { DefensePlaybook = (Madden08.API.Domain.Coach.DefensivePlaybook)f.Value };
                _roster.Update(coach.WithStrategy(strategy));
            }
        }
        var issues = RunCheck();
        return Ok(new { applied = fixes.Count, issues, errors = issues.Count(i => i.Severity == "error"), warnings = issues.Count(i => i.Severity == "warning") });
    }

    [HttpPost("undo")]
    public IActionResult Undo([FromBody] UndoRequest? req = null)
    {
        lock (OpLock)
        {
            var r = ModInstaller.UndoLast(DefaultTargetDir, PlaybookService.IsGameRunning, req?.Force ?? false);
            return r.Success ? Ok(r) : BadRequest(new { error = r.Error });
        }
    }

    [HttpPost("restore")]
    public IActionResult Restore([FromBody] TargetRequest? req = null)
    {
        lock (OpLock)
        {
            var r = ModInstaller.RestoreOriginals(DefaultTargetDir, PlaybookService.IsGameRunning);
            return r.Success ? Ok(r) : BadRequest(new { error = r.Error });
        }
    }

    // ---------------- Packs (Phase 3) ----------------
    public record ExportRequest(string Name, string? Author, string? Version, string? Description, bool WholeFiles);

    [HttpPost("pack/export")]
    public IActionResult ExportPack([FromBody] ExportRequest req)
    {
        if (!_workspaces.HasActiveWorkspace) return BadRequest(new { error = "No active workspace" });
        if (string.IsNullOrWhiteSpace(req.Name)) return BadRequest(new { error = "Give the pack a name." });
        lock (OpLock)
        {
            _roster.SaveIfDirty();
            var dir = _workspaces.WorkspaceDirectory!;
            var m = WorkspaceService.ReadManifest(dir);
            WorkspaceService.EnsureBaseline(dir, m);
            var packs = Path.Combine(AppContext.BaseDirectory, "playground", "packs");
            Directory.CreateDirectory(packs);
            var safe = string.Concat(req.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var outPath = Path.Combine(packs, $"{safe}_{DateTime.Now:yyyyMMdd_HHmmss}.m08pack");
            var r = PackExporter.Export(dir, m, new PackMeta(req.Name, req.Author ?? "", req.Version ?? "1.0", req.Description ?? ""), outPath, req.WholeFiles);
            if (!r.Success) return BadRequest(new { error = r.Error });
            Response.Headers["X-Pack-Summary"] = $"{r.RosterChanges} roster changes, {r.Entries} playbook entries, {r.Files} files";
            if (r.Warnings.Count > 0) Response.Headers["X-Pack-Warnings"] = Uri.EscapeDataString(string.Join(" | ", r.Warnings));
            return PhysicalFile(outPath, "application/octet-stream", Path.GetFileName(outPath));
        }
    }

    static async Task<(ModPack? Pack, string? Error)> ReadUpload(IFormFile? file)
    {
        if (file == null || file.Length == 0) return (null, "Choose a .m08pack file.");
        var tmp = Path.Combine(Path.GetTempPath(), $"upload_{Guid.NewGuid():N}.m08pack");
        try
        {
            await using (var s = System.IO.File.Create(tmp)) await file.CopyToAsync(s);
            return (ModPack.Read(tmp), null);
        }
        catch (InvalidDataException ex) { return (null, ex.Message); }
        finally { System.IO.File.Delete(tmp); }
    }

    static object Summary(ModPack p) => new { p.Meta, rosterChanges = p.RosterChanges.Count, entries = p.GamedataEntries.Keys.Order(), files = p.Files.Keys };

    /// <summary>Dry run against the active workspace: what would change, conflicts (indexed as in the pack), missing records.</summary>
    [HttpPost("pack/preview")]
    public async Task<IActionResult> PreviewPack(IFormFile? file)
    {
        if (!_workspaces.HasActiveWorkspace) return BadRequest(new { error = "No active workspace" });
        var (p, err) = await ReadUpload(file);
        if (p == null) return BadRequest(new { error = err });
        lock (OpLock)
        {
            _roster.SaveIfDirty();
            var r = PackApplier.ApplyToWorkspace(p, _workspaces.WorkspaceDirectory!, _ => false, dryRun: true);
            return r.Success ? Ok(new { pack = Summary(p), report = r, conflictIndexes = r.Conflicts.Select(c => p.RosterChanges.IndexOf(c)) })
                             : BadRequest(new { error = r.Error });
        }
    }

    /// <summary>Applies the pack to the active workspace. overwrite = indexes (in the pack's change list) of conflicts to overwrite.</summary>
    [HttpPost("pack/apply")]
    public async Task<IActionResult> ApplyPack(IFormFile? file, [FromForm] string? overwrite)
    {
        if (!_workspaces.HasActiveWorkspace) return BadRequest(new { error = "No active workspace" });
        var (p, err) = await ReadUpload(file);
        if (p == null) return BadRequest(new { error = err });
        var idx = (overwrite ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x, out var i) ? i : -1).ToList();
        if (idx.Any(i => i < 0 || i >= p.RosterChanges.Count)) return BadRequest(new { error = "Invalid conflict selection." });
        var chosen = idx.Select(i => p.RosterChanges[i]).ToHashSet();
        lock (OpLock)
        {
            _roster.SaveIfDirty();
            var reopen = _roster.IsOpen ? _roster.CurrentFile : null;
            if (reopen != null) _roster.Close();                      // the roster file may be rewritten
            PackApplyReport r;
            try { r = PackApplier.ApplyToWorkspace(p, _workspaces.WorkspaceDirectory!, chosen.Contains, dryRun: false); }
            finally { reopenError = TryReopen(reopen); }
            if (!r.Success) return BadRequest(new { error = r.Error });
            return Ok(new { pack = Summary(p), report = r, warning = reopenError == null ? null : $"The pack was applied, but the roster couldn't be reopened: {reopenError}. Open it again from the workspace." });
        }
    }

    string? reopenError;
    string? TryReopen(string? path)
    {
        if (path == null) return null;
        try { _roster.Open(path); return null; } catch (Exception ex) { return ex.Message; }
    }

    /// <summary>Franchise saves in the active workspace (a copy of the game's); Install to Game carries changes to the game.</summary>
    string SavedDir => _workspaces.HasActiveWorkspace ? Path.Combine(_workspaces.WorkspaceDirectory!, "Saved") : "";

    [HttpGet("pack/franchises")]
    public IActionResult Franchises() =>
        Ok(Directory.Exists(SavedDir) ? Directory.GetFiles(SavedDir, "*.fra").Select(Path.GetFileName).Order() : Enumerable.Empty<string?>());

    /// <summary>Optional: apply the pack's roster changes to existing franchise saves (each backed up first).</summary>
    [HttpPost("pack/franchise")]
    public async Task<IActionResult> ApplyToFranchises(IFormFile? file, [FromForm] string? names, [FromForm] string? overwriteAll)
    {
        var (p, err) = await ReadUpload(file);
        if (p == null) return BadRequest(new { error = err });
        if (PlaybookService.IsGameRunning()) return BadRequest(new { error = "Madden is running; close the game first." });
        bool all = overwriteAll == "true";
        var results = new Dictionary<string, PackApplyReport>();
        lock (OpLock)
            foreach (var n in (names ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                if (n != Path.GetFileName(n) || !n.EndsWith(".fra", StringComparison.OrdinalIgnoreCase)) { results[n] = new(false, "Not a franchise file name.", 0, 0, [], [], [], []); continue; }
                results[n] = PackApplier.ApplyToRoster(p, Path.Combine(SavedDir, n), _ => all, dryRun: false);
            }
        return Ok(results);
    }
}
