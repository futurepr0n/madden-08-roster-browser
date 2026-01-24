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

            var result = logos.Select(item => new
            {
                Index = item.Index,
                Size = item.Size,
                Format = item.Format,
                Width = item.Width,
                Height = item.Height,
                IsValid = item.IsValid,
                ErrorMessage = item.ErrorMessage,
                PNGBase64 = item.PNGData.Length > 0 ? Convert.ToBase64String(item.PNGData) : null,
                RawBase64 = Convert.ToBase64String(item.RawData)
            }).ToList();

            return Ok(new
            {
                TotalFound = result.Count,
                ValidImages = result.Count(r => r.IsValid),
                Logos = result
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error reading logos: {ex.Message}");
        }
    }

    [HttpGet("explore/local")]
    public IActionResult GetLocalLogos()
    {
        // ContentRootPath is usually .../Madden08.Server
        // The file is in .../madden-08-roster-browser (the solution root)
        var solutionRoot = Directory.GetParent(_env.ContentRootPath)?.FullName ?? _env.ContentRootPath;
        var filePath = Path.Combine(solutionRoot, "UIS_LIB_TEAM_LOGOS.dat");

        if (!System.IO.File.Exists(filePath))
            return NotFound($"UIS_LIB_TEAM_LOGOS.dat not found in server directory: {filePath}");

        try
        {
            var reader = new TeamLogoReader(filePath);
            var logos = reader.GetLogos();

            var result = logos.Select(item => new
            {
                Index = item.Index,
                Size = item.Size,
                Format = item.Format,
                Width = item.Width,
                Height = item.Height,
                IsValid = item.IsValid,
                ErrorMessage = item.ErrorMessage,
                PNGBase64 = item.PNGData.Length > 0 ? Convert.ToBase64String(item.PNGData) : null,
                RawBase64 = Convert.ToBase64String(item.RawData)
            }).ToList();

            return Ok(new
            {
                FilePath = filePath,
                TotalFound = result.Count,
                ValidImages = result.Count(r => r.IsValid),
                Logos = result
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error reading logos: {ex.Message}");
        }
    }
}
