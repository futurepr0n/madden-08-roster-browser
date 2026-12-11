using Microsoft.AspNetCore.Mvc;
using Madden08.API;
using Madden08.Server.Services;
using System.Security.Cryptography;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/explorer")]
public class ExplorerController : ControllerBase
{
    private readonly MaddenService _maddenService;
    private readonly PlaybookFileService _playbookFileService;
    private readonly string _uploadDir;

    public ExplorerController(MaddenService maddenService, PlaybookFileService playbookFileService, IWebHostEnvironment env)
    {
        _maddenService = maddenService;
        _playbookFileService = playbookFileService;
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

            // If the session file is currently OPEN in either service, we must close it before overwriting
            if (_maddenService.CurrentFile == sessionPath && _maddenService.IsOpen)
            {
                 _maddenService.Close();
            }
            if (_playbookFileService.CurrentFile == sessionPath && _playbookFileService.IsOpen)
            {
                _playbookFileService.Close();
            }

            // Overwrite session file with original
            System.IO.File.Copy(originalPath, sessionPath, true);
            System.IO.File.SetLastWriteTimeUtc(sessionPath, DateTime.UtcNow);

            // 4. Open the Session Copy - detect if it's a playbook and route accordingly
            var isPlaybook = false;
            try
            {
                using var probe = MaddenAPI.Open(sessionPath);
                var tables = probe.GetTables();
                var tableNames = tables.Select(t => t.Name.ToUpperInvariant()).ToHashSet();
                isPlaybook = tableNames.Contains("PLYL") && tableNames.Contains("ARTL") && !tableNames.Contains("PLAY");
            }
            catch { /* probe failed, default to roster service */ }

            if (isPlaybook)
                _playbookFileService.Open(sessionPath);
            else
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

    /// <summary>
    /// Returns whichever service currently has an open file, preferring MaddenService.
    /// Returns null if neither has a file open.
    /// </summary>
    private (bool isMadden, bool isPlaybook) GetActiveService()
    {
        return (_maddenService.IsOpen, _playbookFileService.IsOpen);
    }

    private T ExecuteOnActive<T>(Func<MaddenAPI, T> action)
    {
        if (_maddenService.IsOpen)
            return _maddenService.Execute(action);
        if (_playbookFileService.IsOpen)
            return _playbookFileService.Execute(action);
        throw new InvalidOperationException("No file currently loaded.");
    }

    private string? GetActiveCurrentFile()
    {
        if (_maddenService.IsOpen) return _maddenService.CurrentFile;
        if (_playbookFileService.IsOpen) return _playbookFileService.CurrentFile;
        return null;
    }

    private bool IsAnyFileOpen() => _maddenService.IsOpen || _playbookFileService.IsOpen;

    [HttpGet("tables")]
    public IActionResult GetTables()
    {
        if (!IsAnyFileOpen())
        {
            return Ok(new { count = 0, tables = new List<object>(), sourceFile = (string?)null, sourceType = "none" });
        }

        var currentFile = GetActiveCurrentFile();
        var sourceFile = currentFile != null ? Path.GetFileName(currentFile) : null;
        var sourceType = _maddenService.IsOpen ? "roster" : "playbook";

        return ExecuteOnActive(api =>
        {
            try
            {
                var tables = api.GetTables();
                return Ok(new { count = tables.Count, tables, sourceFile, sourceType });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        });
    }

    /// <summary>
    /// Checks if the currently loaded file is a playbook (.db with PLYL/ARTL tables).
    /// </summary>
    [HttpGet("filetype")]
    public IActionResult GetFileType()
    {
        if (!IsAnyFileOpen())
        {
            return Ok(new { isOpen = false, fileType = "none" });
        }

        var currentFile = GetActiveCurrentFile();

        return ExecuteOnActive(api =>
        {
            try
            {
                var tables = api.GetTables();
                var tableNames = tables.Select(t => t.Name.ToUpperInvariant()).ToHashSet();

                // Playbook files have PLYL (plays) and ARTL (route art) tables
                var isPlaybook = tableNames.Contains("PLYL") && tableNames.Contains("ARTL");

                // Roster/Franchise files have PLAY (players) or TEAM tables
                var isRoster = tableNames.Contains("PLAY") || tableNames.Contains("TEAM") || tableNames.Contains("DCHT");

                string fileType;
                if (isPlaybook && !isRoster)
                {
                    fileType = "playbook";
                }
                else if (isRoster)
                {
                    fileType = "roster";
                }
                else
                {
                    fileType = "unknown";
                }

                // For playbooks, try to detect the team name from filename
                string? teamHint = null;
                string? playbookTypeHint = null;
                var filename = Path.GetFileName(currentFile ?? "");
                if (fileType == "playbook")
                {
                    // Try to parse team name from filename like "Steelers_Offensive.db"
                    var parts = filename.Replace(".db", "").Replace("_orig", "").Replace("_edit", "").Split('_');
                    if (parts.Length >= 1)
                    {
                        teamHint = parts[0];
                    }
                    if (parts.Length >= 2)
                    {
                        playbookTypeHint = parts[1].ToLowerInvariant().Contains("off") ? "offensive" :
                                          parts[1].ToLowerInvariant().Contains("def") ? "defensive" : null;
                    }
                }

                return Ok(new
                {
                    isOpen = true,
                    fileType,
                    isPlaybook,
                    isRoster,
                    tableCount = tables.Count,
                    teamHint,
                    playbookTypeHint,
                    filename
                });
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
        if (!IsAnyFileOpen())
        {
             return NotFound(new { error = "No file currently loaded." });
        }

        return ExecuteOnActive(api =>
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

    /// <summary>
    /// Get field schema for a table.
    /// </summary>
    [HttpGet("table/{tableName}/schema")]
    public IActionResult GetTableSchema(string tableName)
    {
        if (!IsAnyFileOpen())
        {
            return NotFound(new { error = "No file currently loaded." });
        }

        return ExecuteOnActive(api =>
        {
            try
            {
                var fields = api.GetFieldSchemas(tableName);
                var recordCount = api.GetRecordCount(tableName);
                return Ok(new { tableName, recordCount, fields });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        });
    }

    /// <summary>
    /// Update a single field value in a table record.
    /// </summary>
    public record UpdateFieldRequest(int RecordIndex, string FieldName, object Value);

    [HttpPut("table/{tableName}/field")]
    public IActionResult UpdateField(string tableName, [FromBody] UpdateFieldRequest request)
    {
        if (!IsAnyFileOpen())
        {
            return NotFound(new { error = "No file currently loaded." });
        }
        _maddenService.MarkDirty();   // raw table edit: make sure installs save it

        return ExecuteOnActive<IActionResult>(api =>
        {
            try
            {
                var fields = api.GetFieldSchemas(tableName);
                var field = fields.FirstOrDefault(f => f.Name.Equals(request.FieldName, StringComparison.OrdinalIgnoreCase));

                if (field == null)
                {
                    return BadRequest(new { error = $"Unknown field '{request.FieldName}'" });
                }

                bool success;
                if (field.FieldType == "tdbString")
                {
                    var strValue = request.Value?.ToString() ?? "";
                    success = api.SetFieldValue(tableName, request.FieldName, request.RecordIndex, strValue);
                }
                else
                {
                    // Convert to int
                    if (!int.TryParse(request.Value?.ToString(), out var intValue))
                    {
                        return BadRequest(new { error = $"Invalid integer value for field '{request.FieldName}'" });
                    }
                    success = api.SetFieldValue(tableName, request.FieldName, request.RecordIndex, intValue);
                }

                if (!success)
                {
                    return StatusCode(500, new { error = "Failed to update field value" });
                }

                return Ok(new { success = true, tableName, recordIndex = request.RecordIndex, fieldName = request.FieldName });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        });
    }

    /// <summary>
    /// Bulk update: set field values for multiple records in one call.
    /// </summary>
    public record BulkUpdateRequest(string FieldName, string Value, int[] RecordIndices);

    [HttpPut("table/{tableName}/bulk")]
    public IActionResult BulkUpdateField(string tableName, [FromBody] BulkUpdateRequest[] requests)
    {
        if (!IsAnyFileOpen())
        {
            return NotFound(new { error = "No file currently loaded." });
        }
        _maddenService.MarkDirty();   // raw table edit: make sure installs save it

        return ExecuteOnActive<IActionResult>(api =>
        {
            try
            {
                var fields = api.GetFieldSchemas(tableName);
                int updated = 0;
                int errors = 0;

                foreach (var req in requests)
                {
                    var field = fields.FirstOrDefault(f => f.Name.Equals(req.FieldName, StringComparison.OrdinalIgnoreCase));
                    if (field == null) { errors += req.RecordIndices.Length; continue; }

                    bool isString = field.FieldType == "tdbString";
                    int? intValue = null;
                    if (!isString && int.TryParse(req.Value, out var parsed))
                        intValue = parsed;

                    foreach (var idx in req.RecordIndices)
                    {
                        bool ok;
                        if (isString)
                            ok = api.SetFieldValue(tableName, req.FieldName, idx, req.Value ?? "");
                        else if (intValue.HasValue)
                            ok = api.SetFieldValue(tableName, req.FieldName, idx, intValue.Value);
                        else
                        {
                            errors++;
                            continue;
                        }

                        if (ok) updated++; else errors++;
                    }
                }

                return Ok(new { success = true, tableName, updated, errors });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        });
    }

    /// <summary>
    /// Save changes to the file.
    /// </summary>
    [HttpPost("save")]
    public IActionResult SaveChanges()
    {
        if (!IsAnyFileOpen())
        {
            return NotFound(new { error = "No file currently loaded." });
        }

        try
        {
            if (_maddenService.IsOpen)
                _maddenService.Save();
            else
                _playbookFileService.Save();

            return Ok(new { success = true, message = "Changes saved successfully" });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    [HttpGet("download")]
    public IActionResult DownloadFile([FromQuery] string? fileName)
    {
        if (!IsAnyFileOpen())
        {
            return NotFound(new { error = "No file currently loaded." });
        }

        try
        {
            string? path;
            // Save and close whichever service has the file open
            if (_maddenService.IsOpen)
            {
                path = _maddenService.CurrentFile;
                _maddenService.Save();
                _maddenService.Close();
            }
            else
            {
                path = _playbookFileService.CurrentFile;
                _playbookFileService.Save();
                _playbookFileService.Close();
            }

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
