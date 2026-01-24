using Madden08.API.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/files")]
public class FileExplorerController : ControllerBase
{
    private readonly IWebHostEnvironment _env;

    public FileExplorerController(IWebHostEnvironment env)
    {
        _env = env;
    }

    [HttpPost("upload")]
    [DisableRequestSizeLimit]
    public async Task<IActionResult> UploadFile(IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest("No file uploaded.");

        var uploadsPath = Path.Combine(_env.ContentRootPath, "uploads");
        if (!Directory.Exists(uploadsPath))
            Directory.CreateDirectory(uploadsPath);

        // Sanitize filename but keep extension
        var fileName = Path.GetFileName(file.FileName);
        var filePath = Path.Combine(uploadsPath, fileName);

        using (var stream = new FileStream(filePath, FileMode.Create))
        {
            await file.CopyToAsync(stream);
        }

        return Ok(new { filePath, fileName, size = file.Length });
    }

    [HttpGet("explore/logos")]
    public IActionResult GetLogos([FromQuery] string fileName)
    {
        if (string.IsNullOrEmpty(fileName))
            return BadRequest("FileName is required.");

        var uploadsPath = Path.Combine(_env.ContentRootPath, "uploads");
        var filePath = Path.Combine(uploadsPath, fileName);

        if (!System.IO.File.Exists(filePath))
            return NotFound($"File not found: {fileName}");

        try
        {
            var reader = new TeamLogoReader(filePath);
            var logos = reader.GetLogos();
            
            // Convert to base64 for frontend display
            var result = logos.Select((item, index) => new 
            {
                Index = index,
                Size = item.Data.Length,
                Base64 = Convert.ToBase64String(item.Data),
                HeaderHex = item.HeaderHex
            }).ToList();

            return Ok(result);
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error reading logos: {ex.Message}");
        }
    }
}
