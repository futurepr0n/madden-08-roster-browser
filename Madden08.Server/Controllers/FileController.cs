using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class FileController : ControllerBase
{
    private readonly MaddenService _maddenService;

    public FileController(MaddenService maddenService)
    {
        _maddenService = maddenService;
    }

    [HttpPost("open")]
    public IActionResult Open([FromBody] OpenFileRequest request)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(request.Path))
                return BadRequest("Path is required");

            if (!System.IO.File.Exists(request.Path))
                return BadRequest($"File not found: {request.Path}");

            _maddenService.Open(request.Path);
            return Ok(new { Message = "File opened successfully", Path = request.Path });
        }
        catch (Exception ex)
        {
            return BadRequest(new { Message = ex.Message });
        }
    }

    [HttpPost("save")]
    public IActionResult Save()
    {
        try
        {
            _maddenService.Save();
            return Ok(new { Message = "File saved successfully" });
        }
        catch (Exception ex)
        {
            return BadRequest(new { Message = ex.Message });
        }
    }

    /// <summary>Discards unsaved roster edits (reopens the file as saved).</summary>
    [HttpPost("reload")]
    public IActionResult Reload()
    {
        try
        {
            _maddenService.Reload();
            return Ok(new { Message = "Unsaved changes discarded" });
        }
        catch (Exception ex)
        {
            return BadRequest(new { Message = ex.Message });
        }
    }

    [HttpPost("close")]
    public IActionResult Close()
    {
        try
        {
            _maddenService.Close();
            return Ok(new { Message = "File closed successfully" });
        }
        catch (Exception ex)
        {
            return BadRequest(new { Message = ex.Message });
        }
    }
}

public class OpenFileRequest
{
    public string Path { get; set; } = string.Empty;
}
