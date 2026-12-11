using Madden08.Server.Services;
using Madden08.Server.Services.ModKit;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

/// <summary>Installs the active workspace (the mod project) into the game, reversibly.</summary>
[ApiController]
[Route("api/modkit")]
public class ModKitController : ControllerBase
{
    private readonly WorkspaceService _workspaces;
    private readonly MaddenService _roster;

    public ModKitController(WorkspaceService workspaces, MaddenService roster)
    {
        _workspaces = workspaces;
        _roster = roster;
    }

    public static string DefaultTargetDir => Path.GetDirectoryName(PlaybookService.DefaultGameDataTarget)!;

    (string dir, WorkspaceManifest m)? Active()
    {
        if (!_workspaces.HasActiveWorkspace) return null;
        if (_roster.IsOpen) _roster.Save();   // the extracted roster on disk must be current
        var dir = _workspaces.WorkspaceDirectory!;
        var m = WorkspaceService.ReadManifest(dir);
        WorkspaceService.EnsureBaseline(dir, m);
        return (dir, m);
    }

    [HttpGet("preview")]
    public IActionResult Preview([FromQuery] string? targetDir = null)
    {
        if (Active() is not var (dir, m)) return BadRequest(new { error = "No active workspace" });
        var target = string.IsNullOrWhiteSpace(targetDir) ? DefaultTargetDir : targetDir;
        var set = InstallSetBuilder.Build(dir, m);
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
            warnings = set.Warnings,
            hasOriginals = Directory.Exists(Path.Combine(target, ModInstaller.OriginalsDir)),
            installCount = Directory.Exists(Path.Combine(target, ModInstaller.InstallsDir))
                ? Directory.GetDirectories(Path.Combine(target, ModInstaller.InstallsDir)).Length : 0
        });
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
        if (Active() is not var (dir, m)) return BadRequest(new { error = "No active workspace" });
        var target = string.IsNullOrWhiteSpace(req?.TargetDir) ? DefaultTargetDir : req!.TargetDir!;
        var set = InstallSetBuilder.Build(dir, m);
        var rosters = m.RosterTargets.Select(n => Path.Combine(target, "Rosters", n)).ToList();
        var r = ModInstaller.Install(dir, set, target, rosters, PlaybookService.IsGameRunning, m.Id);
        return r.Success ? Ok(r) : BadRequest(new { error = r.Error, report = r });
    }

    [HttpPost("undo")]
    public IActionResult Undo([FromBody] TargetRequest? req = null)
    {
        var r = ModInstaller.UndoLast(string.IsNullOrWhiteSpace(req?.TargetDir) ? DefaultTargetDir : req!.TargetDir!, PlaybookService.IsGameRunning);
        return r.Success ? Ok(r) : BadRequest(new { error = r.Error });
    }

    [HttpPost("restore")]
    public IActionResult Restore([FromBody] TargetRequest? req = null)
    {
        var r = ModInstaller.RestoreOriginals(string.IsNullOrWhiteSpace(req?.TargetDir) ? DefaultTargetDir : req!.TargetDir!, PlaybookService.IsGameRunning);
        return r.Success ? Ok(r) : BadRequest(new { error = r.Error });
    }
}
