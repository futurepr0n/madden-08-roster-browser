using Microsoft.AspNetCore.Mvc;
using Madden08.Server.Services;
using System.Security.Cryptography;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/explorer")]
public class ExplorerController : ControllerBase
{
    private readonly MaddenService _maddenService;
    private readonly string _uploadDir;

    public ExplorerController(MaddenService maddenService, IWebHostEnvironment env)
    {
        _maddenService = maddenService;
        _uploadDir = Path.Combine(env.ContentRootPath, "uploads");
        if (!Directory.Exists(_uploadDir))
        {
            Directory.CreateDirectory(_uploadDir);
        }
    }

    [HttpPost("upload")]
    public async Task<IActionResult> UploadFile(IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest("No file uploaded.");

        try
        {
            // 1. Calculate MD5 to prevent duplicates
            string hash;
            using (var md5 = MD5.Create())
            using (var stream = file.OpenReadStream())
            {
                var hashBytes = await md5.ComputeHashAsync(stream);
                hash = BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
            }

            var ext = Path.GetExtension(file.FileName);
            
            // Define file paths for "Original" (Immutable) and "Session" (Working Copy)
            // Example: [HASH]_orig.ros vs [HASH]_edit.ros
            var filenameBase = hash;
            var originalFilename = $"{filenameBase}_orig{ext}";
            var sessionFilename = $"{filenameBase}_edit{ext}";
            
            var originalPath = Path.Combine(_uploadDir, originalFilename);
            var sessionPath = Path.Combine(_uploadDir, sessionFilename);

            // 2. Save Original if it doesn't exist
            if (!System.IO.File.Exists(originalPath))
            {
                using (var stream = new FileStream(originalPath, FileMode.Create))
                {
                    await file.CopyToAsync(stream);
                }
            }
            else
            {
                // Touch original to update timestamp (keep it alive)
                System.IO.File.SetLastWriteTimeUtc(originalPath, DateTime.UtcNow);
            }

            // 3. Create/Reset Session Copy from Original
            // This ensures we always start fresh from the original upload, 
            // preventing previous session corruption or stale edits.
            
            // If the session file is currently OPEN in the service, we must close it before overwriting
            if (_maddenService.CurrentFile == sessionPath && _maddenService.IsOpen)
            {
                 _maddenService.Close();
            }

            // Overwrite session file with original
            System.IO.File.Copy(originalPath, sessionPath, true);
            System.IO.File.SetLastWriteTimeUtc(sessionPath, DateTime.UtcNow);

            // 4. Open the Session Copy
            _maddenService.Open(sessionPath);

            // Cleanup old files (fire and forget task)
            _ = Task.Run(() => CleanupOldFiles());

            return Ok(new 
            { 
                path = sessionPath, 
                originalName = file.FileName,
                success = true
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    [HttpGet("tables")]
    public IActionResult GetTables()
    {
        // Gracefully handle case where no file is open (e.g., after closing a file)
        if (!_maddenService.IsOpen) 
        {
            return Ok(new { count = 0, tables = new List<object>() });
        }

        return _maddenService.Execute(api =>
        {
            try
            {
                var tables = api.GetTables();
                return Ok(new { count = tables.Count, tables });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        });
    }

    [HttpGet("table/{tableName}")]
    public IActionResult GetTableRecords(string tableName)
    {
        if (!_maddenService.IsOpen) 
        {
             return NotFound(new { error = "No file currently loaded." });
        }

        return _maddenService.Execute(api =>
        {
            try
            {
                var records = api.GetTableRecords(tableName);
                return Ok(new { tableName, recordCount = records.Count, records });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        });
    }

    [HttpGet("download")]
    public IActionResult DownloadFile([FromQuery] string? fileName)
    {
        if (!_maddenService.IsOpen)
        {
            return NotFound(new { error = "No file currently loaded." });
        }

        try
        {
            var path = _maddenService.CurrentFile;
            
            // 1. Save changes
            _maddenService.Save();
            
            // 2. Close file (release lock so we can stream it)
            _maddenService.Close();

            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
            {
                return NotFound(new { error = "File not found on server." });
            }

            // 3. Determine download name
            var downloadName = !string.IsNullOrWhiteSpace(fileName) 
                ? fileName 
                : Path.GetFileName(path).Replace("_edit", ""); // Fallback cleanup

            // 4. Return file
            return PhysicalFile(path, "application/octet-stream", downloadName);
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    private void CleanupOldFiles()
    {
        try
        {
            var files = Directory.GetFiles(_uploadDir);
            var now = DateTime.UtcNow;
            foreach (var f in files)
            {
                var info = new FileInfo(f);
                if (now - info.LastWriteTimeUtc > TimeSpan.FromHours(24))
                {
                    try { info.Delete(); } catch { }
                }
            }
        }
        catch { }
    }
}
