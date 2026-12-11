using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PortraitController : ControllerBase
{
    private readonly PortraitService _portraitService;

    public PortraitController(PortraitService portraitService)
    {
        _portraitService = portraitService;
    }

    /// <summary>
    /// Get portrait status (loaded, entry count, file path).
    /// </summary>
    [HttpGet("status")]
    public IActionResult GetStatus()
    {
        return Ok(new
        {
            loaded = _portraitService.IsLoaded,
            entryCount = _portraitService.GetEntryCount(),
            filePath = _portraitService.GetFilePath()
        });
    }

    /// <summary>
    /// Get a portrait as PNG image by PGID.
    /// </summary>
    [HttpGet("{pgid:int}")]
    public IActionResult GetPortrait(int pgid)
    {
        if (!_portraitService.IsLoaded)
            return NotFound(new { error = "No portrait file loaded" });

        var png = _portraitService.GetPortrait(pgid);
        if (png == null)
            return NotFound(new { error = $"Portrait not found for PGID {pgid}" });

        return File(png, "image/png");
    }

    /// <summary>
    /// Get a portrait as base64-encoded PNG.
    /// </summary>
    [HttpGet("{pgid:int}/base64")]
    public IActionResult GetPortraitBase64(int pgid)
    {
        if (!_portraitService.IsLoaded)
            return NotFound(new { error = "No portrait file loaded" });

        var base64 = _portraitService.GetPortraitBase64(pgid);
        if (base64 == null)
            return NotFound(new { error = $"Portrait not found for PGID {pgid}" });

        var info = _portraitService.GetPortraitInfo(pgid);

        return Ok(new
        {
            pgid,
            base64,
            width = info?.Width ?? 0,
            height = info?.Height ?? 0
        });
    }

    /// <summary>
    /// Get portraits for multiple PGIDs in a single batch request.
    /// </summary>
    [HttpPost("batch")]
    public IActionResult GetBatch([FromBody] BatchPortraitRequest request)
    {
        if (!_portraitService.IsLoaded)
            return Ok(new { portraits = new Dictionary<int, string>() });

        var portraits = _portraitService.GetPortraitBatch(request.Pgids);

        return Ok(new { portraits });
    }

    /// <summary>
    /// Load a portrait file by path.
    /// </summary>
    [HttpPost("load")]
    public IActionResult LoadPortraitFile([FromBody] LoadPortraitRequest request)
    {
        try
        {
            _portraitService.LoadPortraitFile(request.Path);
            return Ok(new
            {
                success = true,
                entryCount = _portraitService.GetEntryCount(),
                filePath = request.Path
            });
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
}

public record BatchPortraitRequest
{
    public List<int> Pgids { get; init; } = [];
}

public record LoadPortraitRequest
{
    public string Path { get; init; } = "";
}
