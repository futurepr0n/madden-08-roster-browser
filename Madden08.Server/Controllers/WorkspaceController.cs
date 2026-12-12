using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class WorkspaceController : ControllerBase
{
    private readonly WorkspaceService _workspaceService;

    public WorkspaceController(WorkspaceService workspaceService)
    {
        _workspaceService = workspaceService;
    }

    IActionResult WithActive(Func<string, WorkspaceManifest, IActionResult> f)
    {
        if (!_workspaceService.HasActiveWorkspace) return BadRequest(new { error = "No active workspace." });
        var dir = _workspaceService.WorkspaceDirectory!;
        try { return f(dir, WorkspaceService.ReadManifest(dir)); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException)
        { return BadRequest(new { error = ex.Message }); }
    }

    /// <summary>Every file in the active workspace with where it came from and whether it was edited.</summary>
    [HttpGet("files2")]
    public IActionResult Files2() => WithActive((d, m) => Ok(Services.ModKit.WorkspaceFiles.List(d, m)));

    [HttpPost("replace")]
    public IActionResult Replace([FromBody] WorkspaceFileRequest r) =>
        WithActive((d, m) => { Services.ModKit.WorkspaceFiles.Replace(d, m, r.RelPath, r.NewFile ?? ""); return Ok(); });

    [HttpPost("undo-swap")]
    public IActionResult UndoSwap([FromBody] WorkspaceFileRequest r) =>
        WithActive((d, m) => { Services.ModKit.WorkspaceFiles.UndoSwap(d, m, r.RelPath); return Ok(); });

    [HttpPost("reset")]
    public IActionResult Reset([FromBody] WorkspaceFileRequest r) =>
        WithActive((d, m) => Ok(Services.ModKit.WorkspaceFiles.Reset(d, m, r.RelPath, r.UseCurrentSource)));

    /// <summary>
    /// Get available source directories (modded, original).
    /// </summary>
    [HttpGet("sources")]
    public IActionResult GetSources()
    {
        var sources = _workspaceService.GetAvailableSources();
        return Ok(sources);
    }

    /// <summary>
    /// Create a new workspace from a source directory.
    /// Starts async copy of ALL files. Poll /create-progress/{id} for status.
    /// </summary>
    [HttpPost("create")]
    public IActionResult CreateWorkspace([FromBody] CreateWorkspaceRequest request)
    {
        try
        {
            var workspace = string.IsNullOrEmpty(request.Mode)
                ? _workspaceService.CreateWorkspace(request.Source)
                : _workspaceService.Create(request.Mode, request.Path, request.Slot);
            return Ok(workspace);
        }
        catch (DirectoryNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (IOException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>Size, file count, free space, skipped files, install-folder fallbacks and slot choices for a new workspace.</summary>
    [HttpGet("create-preview")]
    public IActionResult CreatePreview([FromQuery] string mode, [FromQuery] string? path)
    {
        try { return Ok(_workspaceService.PreviewCreate(mode, path)); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException)
        { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("upgrade/{id}")]
    public IActionResult Upgrade(string id)
    {
        try { return Ok(_workspaceService.UpgradeLegacy(id)); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException)
        { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("create-cancel/{id}")]
    public IActionResult CancelCreate(string id) { _workspaceService.CancelCreate(id); return Ok(); }

    /// <summary>
    /// Poll copy progress for a workspace being created.
    /// </summary>
    [HttpGet("create-progress/{id}")]
    public IActionResult GetCreateProgress(string id)
    {
        var progress = _workspaceService.GetCopyProgress(id);
        if (progress == null)
            return NotFound(new { error = $"No copy in progress for: {id}" });

        return Ok(progress);
    }

    /// <summary>
    /// List all existing workspaces.
    /// </summary>
    [HttpGet("list")]
    public IActionResult ListWorkspaces()
    {
        var workspaces = _workspaceService.ListWorkspaces();
        return Ok(workspaces);
    }

    /// <summary>
    /// Activate a workspace. Does NOT auto-load any files.
    /// </summary>
    [HttpPost("activate/{id}")]
    public IActionResult ActivateWorkspace(string id)
    {
        try
        {
            var workspace = _workspaceService.ActivateWorkspace(id);
            return Ok(workspace);
        }
        catch (FileNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Get the currently active workspace.
    /// </summary>
    [HttpGet("active")]
    public IActionResult GetActiveWorkspace()
    {
        var workspace = _workspaceService.GetActiveWorkspace();
        if (workspace == null)
            return Ok(new { active = false });

        return Ok(new { active = true, workspace });
    }

    /// <summary>
    /// Get files in the active workspace, optionally filtered by type.
    /// </summary>
    [HttpGet("files")]
    public IActionResult GetWorkspaceFiles([FromQuery] string? filter = null)
    {
        if (!_workspaceService.HasActiveWorkspace)
            return BadRequest(new { error = "No active workspace" });

        var files = _workspaceService.GetPlaygroundFiles(filter);
        return Ok(files);
    }

    /// <summary>
    /// Open a specific file in the appropriate backend service.
    /// </summary>
    [HttpPost("open-file")]
    public IActionResult OpenFile([FromBody] WorkspaceOpenFileRequest request)
    {
        try
        {
            var result = _workspaceService.OpenFile(request.FileName, request.Action);
            return Ok(result);
        }
        catch (FileNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Deactivate the current workspace. Closes all open files and clears session state.
    /// </summary>
    [HttpPost("deactivate")]
    public IActionResult DeactivateWorkspace()
    {
        try
        {
            _workspaceService.DeactivateWorkspace();
            return Ok(new { success = true });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Delete a workspace.
    /// </summary>
    [HttpDelete("{id}")]
    public IActionResult DeleteWorkspace(string id)
    {
        try
        {
            _workspaceService.DeleteWorkspace(id);
            return Ok(new { success = true });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }
}

public record CreateWorkspaceRequest
{
    public string Source { get; init; } = "";
    /// <summary>game | folder | file (empty = legacy samples source).</summary>
    public string? Mode { get; init; }
    public string? Path { get; init; }
    public string? Slot { get; init; }
}

public record WorkspaceOpenFileRequest
{
    public string FileName { get; init; } = "";
    public string Action { get; init; } = "";
}

public record WorkspaceFileRequest
{
    public string RelPath { get; init; } = "";
    public string? NewFile { get; init; }
    public bool UseCurrentSource { get; init; }
}
