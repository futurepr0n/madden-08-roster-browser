using Microsoft.AspNetCore.Mvc;
using Madden08.Server.Services;
using Madden08.API;
using Madden08.API.IO;
using System.Security.Cryptography;

namespace Madden08.Server.Controllers;

/// <summary>
/// Controller for managing hosted sample files and file selection.
/// Implements copy-on-write pattern: original files are never modified.
/// </summary>
[ApiController]
[Route("api/files")]
public class FilesController : ControllerBase
{
    private readonly MaddenService _maddenService;
    private readonly PlaybookFileService _playbookFileService;
    private readonly string _samplesDir;
    private readonly string _uploadDir;
    private readonly string _playgroundDir;  // Working copies go here
    private readonly string _origPcDataDir;

    // File categories and their descriptions
    private static readonly Dictionary<string, string> FileDescriptions = new()
    {
        // Roster/Franchise files
        { "2025JINXROSTER V9.50.ros", "2025 Jinx Roster - Community roster update with current players" },
        { "2025OFFSEASON.fra", "2025 Offseason Franchise - Full franchise save file" },
        { "SFL.fra", "SFL Franchise - Test franchise file for development" },
        { "bears-offense.db", "Bears Offensive Playbook - Extracted for analysis" },

        // TERF Archives (Playbooks) - Multiple GAMEDATA variants
        { "GAMEDATA.dat", "Team Playbooks (Gold Copy 2007) - Complete original, RefPack compressed (needs QuickBMS)" },
        { "GAMEDATA-uncompressed.dat", "Team Playbooks (TERF v1.0) - Works without decompression, 912 entries" },
        { "GAMEDATA-modified.dat", "Team Playbooks (2011 Community) - RefPack compressed (needs QuickBMS)" },
        { "GAMEDATA-tweaked.dat", "Team Playbooks (2021) - ★ RECOMMENDED - Works without decompression" },

        // Asset Archives
        { "UIS_LIB_TEAM_LOGOS.dat", "Team Logos - All 32 team logos and wordmarks" },
        { "UIS_LIB_LOGO_SLIVERS.dat", "Logo Slivers - Thin logo variants for UI" },
        { "UIS_LIB_TEAM_FONTS.dat", "Team Fonts - Custom team typography" },
        { "UIS_LIB_FE_BACKGROUNDS.dat", "Frontend Backgrounds - Menu background images" },
        { "UNIFORMS.dat", "Team Uniforms - Jersey and pants textures" },
        { "FIELDART.dat", "Field Art - End zone and midfield logos" },
    };

    // Art files - these should open in Art Explorer, not TERF Explorer
    private static readonly HashSet<string> ArtFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "UIS_LIB_TEAM_LOGOS.dat",
        "UIS_LIB_LOGO_SLIVERS.dat",
        "UIS_LIB_TEAM_FONTS.dat",
        "UIS_LIB_FE_BACKGROUNDS.dat",
        "UNIFORMS.dat",
        "FIELDART.dat"
    };

    public FilesController(MaddenService maddenService, PlaybookFileService playbookFileService, IWebHostEnvironment env)
    {
        _maddenService = maddenService;
        _playbookFileService = playbookFileService;
        _samplesDir = Path.Combine(env.ContentRootPath, "samples");
        _uploadDir = Path.Combine(env.ContentRootPath, "uploads");
        _playgroundDir = Path.Combine(env.ContentRootPath, "playground");

        // Path to original PC game data
        var projectRoot = Path.GetFullPath(Path.Combine(env.ContentRootPath, "..", "..", ".."));
        _origPcDataDir = Path.Combine(projectRoot, "orig", "pc", "data0");

        if (!Directory.Exists(_samplesDir))
            Directory.CreateDirectory(_samplesDir);
        if (!Directory.Exists(_uploadDir))
            Directory.CreateDirectory(_uploadDir);
        if (!Directory.Exists(_playgroundDir))
            Directory.CreateDirectory(_playgroundDir);
    }

    /// <summary>
    /// Get all available sample files that can be loaded.
    /// Returns files from both the samples directory and known game data locations.
    /// </summary>
    [HttpGet("available")]
    public IActionResult GetAvailableFiles()
    {
        var files = new List<SampleFileInfo>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Check samples directory (highest priority)
        // These are "golden copies" - templates that are never modified
        if (Directory.Exists(_samplesDir))
        {
            foreach (var file in Directory.GetFiles(_samplesDir))
            {
                var info = new FileInfo(file);
                var fileName = info.Name.ToLowerInvariant();

                // Skip backup, edit, playground, and session files - these shouldn't be in samples
                if (fileName.EndsWith(".backup") ||
                    fileName.Contains("_edit.") ||
                    fileName.Contains("_edit_") ||
                    fileName.Contains("_session.") ||
                    fileName.Contains("_playground.") ||
                    fileName.Contains("_playground_") ||
                    fileName.Contains("_orig."))
                {
                    continue;
                }

                if (seenPaths.Add(info.FullName))
                {
                    files.Add(CreateFileInfo(info, "samples"));
                }
            }
        }

        // 2. Check original game data directory for GAMEDATA.dat (playbooks)
        // Skip if samples already has GAMEDATA.dat (Gold copy is now in samples)
        var hasGamedataInSamples = files.Any(f =>
            f.Name.Equals("GAMEDATA.dat", StringComparison.OrdinalIgnoreCase) && f.Source == "samples");

        if (!hasGamedataInSamples && Directory.Exists(_origPcDataDir))
        {
            var gamedataPath = Path.Combine(_origPcDataDir, "GAMEDATA.dat");
            if (System.IO.File.Exists(gamedataPath) && seenPaths.Add(gamedataPath))
            {
                var info = new FileInfo(gamedataPath);
                files.Add(CreateFileInfo(info, "gamedata"));
            }
        }

        // 3. Check user's Madden folder for modified playbooks
        var userGamedata = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Madden NFL 08", "GAMEDATA.dat");
        if (System.IO.File.Exists(userGamedata) && seenPaths.Add(userGamedata))
        {
            var info = new FileInfo(userGamedata);
            files.Add(CreateFileInfo(info, "user", "User GAMEDATA.dat (Modified Playbooks)"));
        }

        // 4. Check roster-browser root for scattered sample files (lower priority)
        var rosterBrowserRoot = Path.GetFullPath(Path.Combine(_samplesDir, ".."));
        var rootFiles = new[] { ".ros", ".fra", ".dat", ".db" };
        if (Directory.Exists(rosterBrowserRoot))
        {
            foreach (var file in Directory.GetFiles(rosterBrowserRoot))
            {
                var ext = Path.GetExtension(file).ToLowerInvariant();
                // Skip if already in samples, or is a temp/edit file, or not a supported type
                if (rootFiles.Contains(ext) &&
                    !file.Contains("_edit") &&
                    !file.Contains("_orig") &&
                    seenPaths.Add(file))
                {
                    var info = new FileInfo(file);
                    // Skip very large files or temp files
                    if (info.Length < 100_000_000)
                    {
                        files.Add(CreateFileInfo(info, "project"));
                    }
                }
            }
        }

        // Sort: samples first, then roster/franchise, then by name
        files = files
            .OrderByDescending(f => f.Source == "samples")
            .ThenByDescending(f => f.FileType is "roster" or "franchise" or "database")
            .ThenBy(f => f.Name)
            .ToList();

        return Ok(new { count = files.Count, files });
    }

    /// <summary>
    /// Load a hosted file by creating a working copy in the playground directory.
    /// The original file is never modified - all edits happen on the playground copy.
    /// </summary>
    [HttpPost("load")]
    public IActionResult LoadHostedFile([FromBody] LoadFileRequest request)
    {
        if (string.IsNullOrEmpty(request.Path))
            return BadRequest(new { error = "File path is required" });

        if (!System.IO.File.Exists(request.Path))
            return NotFound(new { error = $"File not found: {request.Path}" });

        try
        {
            var ext = Path.GetExtension(request.Path).ToLowerInvariant();
            var originalName = Path.GetFileName(request.Path);
            var nameWithoutExt = Path.GetFileNameWithoutExtension(request.Path);

            // Determine source location for display
            var sourceLocation = request.Path.Contains(_samplesDir) ? "samples"
                               : request.Path.Contains(_origPcDataDir) ? "gamedata"
                               : "external";

            // Create playground copy with clear naming: FILENAME_playground.ext
            var playgroundPath = Path.Combine(_playgroundDir, $"{nameWithoutExt}_playground{ext}");

            // Close any currently open file if we're replacing it
            if (ext == ".db")
            {
                if (_playbookFileService.IsOpen && _playbookFileService.CurrentFile == playgroundPath)
                    _playbookFileService.Close();
            }
            else
            {
                if (_maddenService.IsOpen && _maddenService.CurrentFile == playgroundPath)
                    _maddenService.Close();
            }

            // Always create fresh playground copy from source
            System.IO.File.Copy(request.Path, playgroundPath, true);
            System.IO.File.SetLastWriteTimeUtc(playgroundPath, DateTime.UtcNow);

            // Route to the correct service based on file type
            if (ext == ".db")
            {
                _playbookFileService.Open(playgroundPath);
            }
            else if (ext is ".ros" or ".fra")
            {
                _maddenService.Open(playgroundPath);
            }

            return Ok(new
            {
                success = true,
                path = playgroundPath,
                originalName,
                originalPath = request.Path,
                sourceLocation,
                workingLocation = "playground",
                fileType = GetFileType(ext),
                isArtFile = ArtFileNames.Contains(originalName),
                isEditable = true,
                message = $"Playground copy created from {sourceLocation}. Original file is protected."
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// List files currently in the playground directory.
    /// These are working copies that can be edited without affecting originals.
    /// </summary>
    [HttpGet("playground/list")]
    public IActionResult ListPlaygroundFiles()
    {
        try
        {
            if (!Directory.Exists(_playgroundDir))
                return Ok(new { files = Array.Empty<object>(), playgroundPath = _playgroundDir });

            var files = Directory.GetFiles(_playgroundDir)
                .Select(f => new FileInfo(f))
                .Where(fi => !fi.Name.EndsWith(".backup", StringComparison.OrdinalIgnoreCase))
                .Select(fi =>
                {
                    var ext = fi.Extension.ToLowerInvariant();
                    var nameWithoutExt = Path.GetFileNameWithoutExtension(fi.Name);

                    // Determine original name (remove _playground suffix if present)
                    var originalName = nameWithoutExt.Replace("_playground", "") + ext;

                    // Check if original exists in samples
                    var originalInSamples = System.IO.File.Exists(Path.Combine(_samplesDir, originalName));

                    // Determine file type
                    var fileType = GetFileType(ext);
                    var isArtFile = ext == ".dat" && ArtFileNames.Contains(originalName);
                    if (isArtFile) fileType = "art";

                    return new PlaygroundFileInfo
                    {
                        FileName = fi.Name,
                        OriginalName = originalName,
                        FilePath = fi.FullName,
                        FileSize = fi.Length,
                        SizeFormatted = FormatFileSize(fi.Length),
                        Extension = ext,
                        FileType = fileType,
                        IsArtFile = isArtFile,
                        LastModified = fi.LastWriteTimeUtc,
                        HasOriginalInSamples = originalInSamples,
                        IsPlaygroundCopy = fi.Name.Contains("_playground")
                    };
                })
                .OrderByDescending(f => f.LastModified)
                .ToList();

            return Ok(new { files, playgroundPath = _playgroundDir, count = files.Count });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = $"Error listing playground files: {ex.Message}" });
        }
    }

    /// <summary>
    /// Clear the playground directory (remove all working copies).
    /// </summary>
    [HttpDelete("playground/clear")]
    public IActionResult ClearPlayground()
    {
        try
        {
            if (_maddenService.IsOpen)
            {
                _maddenService.Close();
            }

            if (Directory.Exists(_playgroundDir))
            {
                foreach (var file in Directory.GetFiles(_playgroundDir))
                {
                    try { System.IO.File.Delete(file); } catch { }
                }
            }

            return Ok(new { success = true, message = "Playground cleared" });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Get a specific file from the playground for download.
    /// </summary>
    [HttpGet("playground/download/{fileName}")]
    public IActionResult DownloadPlaygroundFile(string fileName)
    {
        var filePath = Path.Combine(_playgroundDir, fileName);
        if (!System.IO.File.Exists(filePath))
            return NotFound(new { error = "File not found in playground" });

        var bytes = System.IO.File.ReadAllBytes(filePath);
        var contentType = "application/octet-stream";

        // Remove _playground suffix for download name
        var downloadName = fileName.Replace("_playground", "");

        return File(bytes, contentType, downloadName);
    }

    /// <summary>
    /// Rename a playground file.
    /// </summary>
    [HttpPost("playground/rename")]
    public IActionResult RenamePlaygroundFile([FromBody] RenameFileRequest request)
    {
        if (string.IsNullOrEmpty(request.OldName) || string.IsNullOrEmpty(request.NewName))
            return BadRequest(new { error = "Both old and new names are required" });

        var oldPath = Path.Combine(_playgroundDir, request.OldName);
        if (!System.IO.File.Exists(oldPath))
            return NotFound(new { error = $"File not found: {request.OldName}" });

        // Ensure new name has same extension
        var oldExt = Path.GetExtension(request.OldName);
        var newExt = Path.GetExtension(request.NewName);
        var finalNewName = request.NewName;
        if (!newExt.Equals(oldExt, StringComparison.OrdinalIgnoreCase))
        {
            finalNewName = Path.GetFileNameWithoutExtension(request.NewName) + oldExt;
        }

        var newPath = Path.Combine(_playgroundDir, finalNewName);

        // Check if target already exists
        if (System.IO.File.Exists(newPath))
            return Conflict(new { error = $"A file named '{finalNewName}' already exists" });

        try
        {
            // Close file if it's currently open
            if (_maddenService.IsOpen && _maddenService.CurrentFile == oldPath)
            {
                _maddenService.Close();
            }

            System.IO.File.Move(oldPath, newPath);

            return Ok(new
            {
                success = true,
                oldName = request.OldName,
                newName = finalNewName,
                newPath = newPath
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Delete a specific playground file.
    /// </summary>
    [HttpDelete("playground/{fileName}")]
    public IActionResult DeletePlaygroundFile(string fileName)
    {
        var filePath = Path.Combine(_playgroundDir, fileName);
        if (!System.IO.File.Exists(filePath))
            return NotFound(new { error = $"File not found: {fileName}" });

        try
        {
            // Close file if it's currently open
            if (_maddenService.IsOpen && _maddenService.CurrentFile == filePath)
            {
                _maddenService.Close();
            }

            System.IO.File.Delete(filePath);

            return Ok(new { success = true, deletedFile = fileName });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Duplicate a playground file.
    /// </summary>
    [HttpPost("playground/duplicate")]
    public IActionResult DuplicatePlaygroundFile([FromBody] DuplicateFileRequest request)
    {
        if (string.IsNullOrEmpty(request.SourceName))
            return BadRequest(new { error = "Source file name is required" });

        var sourcePath = Path.Combine(_playgroundDir, request.SourceName);
        if (!System.IO.File.Exists(sourcePath))
            return NotFound(new { error = $"File not found: {request.SourceName}" });

        try
        {
            var ext = Path.GetExtension(request.SourceName);
            var baseName = Path.GetFileNameWithoutExtension(request.SourceName);

            // Generate unique name with _copy suffix
            var newName = $"{baseName}_copy{ext}";
            var counter = 1;
            while (System.IO.File.Exists(Path.Combine(_playgroundDir, newName)))
            {
                newName = $"{baseName}_copy{counter++}{ext}";
            }

            // Use custom name if provided
            if (!string.IsNullOrEmpty(request.NewName))
            {
                var customName = request.NewName;
                if (!Path.GetExtension(customName).Equals(ext, StringComparison.OrdinalIgnoreCase))
                {
                    customName = Path.GetFileNameWithoutExtension(customName) + ext;
                }
                if (!System.IO.File.Exists(Path.Combine(_playgroundDir, customName)))
                {
                    newName = customName;
                }
            }

            var newPath = Path.Combine(_playgroundDir, newName);
            System.IO.File.Copy(sourcePath, newPath);

            var info = new FileInfo(newPath);
            return Ok(new
            {
                success = true,
                sourceName = request.SourceName,
                newName = newName,
                newPath = newPath,
                fileSize = info.Length
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Universal file upload with automatic format detection.
    /// Tries multiple formats and returns the detected type for routing.
    /// </summary>
    [HttpPost("upload")]
    public async Task<IActionResult> UploadFile(IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { error = "No file uploaded" });

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var originalName = file.FileName;
        var nameWithoutExt = Path.GetFileNameWithoutExtension(file.FileName);

        try
        {
            // Calculate hash for unique filename
            string hash;
            using (var md5 = MD5.Create())
            using (var stream = file.OpenReadStream())
            {
                var hashBytes = await md5.ComputeHashAsync(stream);
                hash = BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
            }

            // Save to playground with meaningful name
            var playgroundPath = Path.Combine(_playgroundDir, $"{nameWithoutExt}_playground{ext}");

            // Close if currently open in either service
            if (_maddenService.IsOpen && _maddenService.CurrentFile == playgroundPath)
            {
                _maddenService.Close();
            }
            if (_playbookFileService.IsOpen && _playbookFileService.CurrentFile == playgroundPath)
            {
                _playbookFileService.Close();
            }

            using (var stream = new FileStream(playgroundPath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            // Detect file format
            var detection = await DetectFileFormat(playgroundPath, originalName);

            // Route to the correct service based on detected format
            if (detection.Format is "playbook")
            {
                _playbookFileService.Open(playgroundPath);
            }
            else if (detection.Format is "tdb" or "roster" or "franchise")
            {
                _maddenService.Open(playgroundPath);
            }

            return Ok(new
            {
                success = true,
                path = playgroundPath,
                originalName,
                hash,
                detection
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Detect the format of an uploaded file.
    /// Returns detailed info about what the file contains.
    /// </summary>
    private async Task<FileFormatDetection> DetectFileFormat(string filePath, string originalName)
    {
        var result = new FileFormatDetection
        {
            FileName = originalName,
            FilePath = filePath
        };

        var bytes = await System.IO.File.ReadAllBytesAsync(filePath);

        if (bytes.Length < 4)
        {
            result.Format = "unknown";
            result.Error = "File too small to detect format";
            return result;
        }

        // Check for TDB database signature ("DB" at start)
        if (bytes.Length >= 2 && bytes[0] == 'D' && bytes[1] == 'B')
        {
            result.IsTdb = true;

            // Try to open as TDB and check tables
            try
            {
                using var api = MaddenAPI.Open(filePath);
                var tables = api.GetTables();
                result.Tables = tables.Select(t => t.Name).ToList();
                result.TableCount = tables.Count;

                // Determine specific TDB type
                var tableSet = new HashSet<string>(result.Tables, StringComparer.OrdinalIgnoreCase);

                if (tableSet.Contains("PLAY") || tableSet.Contains("TEAM") || tableSet.Contains("DCHT"))
                {
                    // Roster/Franchise file
                    result.Format = tableSet.Contains("PLAY") ? "roster" : "franchise";
                    result.RecommendedExplorer = "table";
                }
                else if (tableSet.Contains("PLYL") && tableSet.Contains("ARTL"))
                {
                    // Playbook file
                    result.Format = "playbook";
                    result.RecommendedExplorer = "playbook";
                }
                else
                {
                    // Generic TDB file
                    result.Format = "tdb";
                    result.RecommendedExplorer = "table";
                }
            }
            catch (Exception ex)
            {
                result.Format = "tdb";
                result.Error = $"TDB detected but error reading: {ex.Message}";
                result.RecommendedExplorer = "table";
            }

            return result;
        }

        // Check for TERF archive (multiple formats possible)
        // TERF files often start with entry count or have specific patterns
        try
        {
            var entries = TerfReader.Read(filePath);
            if (entries.Count > 0)
            {
                result.IsTerf = true;
                result.TerfEntryCount = entries.Count;

                // Check what kind of content is in the TERF
                var hasImages = false;
                var hasPlaybooks = false;
                var imageCount = 0;
                var tdbCount = 0;

                foreach (var entry in entries.Take(10)) // Sample first 10 entries
                {
                    if (entry.Data.Length >= 4)
                    {
                        // Check for MMAP signature
                        if (entry.Data[0] == 'M' && entry.Data[1] == 'M' && entry.Data[2] == 'A' && entry.Data[3] == 'P')
                        {
                            hasImages = true;
                            imageCount++;
                        }
                        // Check for DDS signature
                        else if (entry.Data[0] == 'D' && entry.Data[1] == 'D' && entry.Data[2] == 'S' && entry.Data[3] == ' ')
                        {
                            hasImages = true;
                            imageCount++;
                        }
                        // Check for TDB signature
                        else if (entry.Data[0] == 'D' && entry.Data[1] == 'B')
                        {
                            hasPlaybooks = true;
                            tdbCount++;
                        }
                    }
                }

                // Count all entries for images
                if (hasImages)
                {
                    imageCount = 0;
                    foreach (var entry in entries)
                    {
                        if (entry.Data.Length >= 4 &&
                            ((entry.Data[0] == 'M' && entry.Data[1] == 'M') ||
                             (entry.Data[0] == 'D' && entry.Data[1] == 'D')))
                        {
                            imageCount++;
                        }
                    }
                    result.ImageCount = imageCount;
                }

                if (hasPlaybooks && tdbCount > 0)
                {
                    result.Format = "terf-playbooks";
                    result.RecommendedExplorer = "terf";
                    result.TdbCount = entries.Count(e => e.Data.Length >= 2 && e.Data[0] == 'D' && e.Data[1] == 'B');
                }
                else if (hasImages && imageCount > 0)
                {
                    result.Format = "terf-images";
                    result.RecommendedExplorer = "art";
                }
                else if (entries.Count > 0)
                {
                    result.Format = "terf";
                    result.RecommendedExplorer = "terf";
                }

                return result;
            }
        }
        catch
        {
            // Not a TERF file, continue checking
        }

        // Check for standalone MMAP image
        if (bytes.Length >= 4 && bytes[0] == 'M' && bytes[1] == 'M' && bytes[2] == 'A' && bytes[3] == 'P')
        {
            result.Format = "mmap";
            result.IsImage = true;
            result.RecommendedExplorer = "art";
            return result;
        }

        // Check for standalone DDS image
        if (bytes.Length >= 4 && bytes[0] == 'D' && bytes[1] == 'D' && bytes[2] == 'S' && bytes[3] == ' ')
        {
            result.Format = "dds";
            result.IsImage = true;
            result.RecommendedExplorer = "art";
            return result;
        }

        // Unknown format - still useful to see raw hex
        result.Format = "unknown";
        result.MagicBytes = BitConverter.ToString(bytes.Take(8).ToArray());
        result.RecommendedExplorer = "hex"; // Future: hex viewer
        result.Error = "Unknown file format";

        return result;
    }

    /// <summary>
    /// List available sample .dat files from the samples directory.
    /// Used by Art Explorer to show which files can be loaded.
    /// </summary>
    [HttpGet("samples/list")]
    public IActionResult ListSampleDatFiles()
    {
        try
        {
            if (!Directory.Exists(_samplesDir))
                return Ok(new { files = Array.Empty<object>() });

            var datFiles = Directory.GetFiles(_samplesDir, "*.dat", SearchOption.TopDirectoryOnly)
                .Select(f => new FileInfo(f))
                .Where(fi => !fi.Name.EndsWith("_edit.dat", StringComparison.OrdinalIgnoreCase) &&
                             !fi.Name.EndsWith("_session.dat", StringComparison.OrdinalIgnoreCase))
                .Select(fi => new
                {
                    fileName = fi.Name,
                    fileSize = fi.Length,
                    lastModified = fi.LastWriteTime,
                    isArtFile = ArtFileNames.Contains(fi.Name)
                })
                .OrderBy(f => f.fileName)
                .ToList();

            return Ok(new { files = datFiles, samplesPath = _samplesDir });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error listing sample files: {ex.Message}");
        }
    }

    /// <summary>
    /// Get the path to a hosted file (for TERF/asset loading without creating a copy).
    /// </summary>
    [HttpGet("path")]
    public IActionResult GetFilePath([FromQuery] string name)
    {
        if (string.IsNullOrEmpty(name))
            return BadRequest(new { error = "File name is required" });

        // Search in known locations
        var searchPaths = new[]
        {
            _samplesDir,
            Path.GetFullPath(Path.Combine(_samplesDir, "..")),
            _origPcDataDir,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Madden NFL 08")
        };

        foreach (var dir in searchPaths)
        {
            if (!Directory.Exists(dir)) continue;

            var filePath = Path.Combine(dir, name);
            if (System.IO.File.Exists(filePath))
            {
                return Ok(new { path = filePath, exists = true });
            }
        }

        return NotFound(new { error = $"File not found: {name}", exists = false });
    }

    private SampleFileInfo CreateFileInfo(FileInfo info, string source, string? customDescription = null)
    {
        var ext = info.Extension.ToLowerInvariant();
        var name = info.Name;

        FileDescriptions.TryGetValue(name, out var description);

        // Check if this is an art file (should open in Art Explorer)
        var isArtFile = ArtFileNames.Contains(name);

        return new SampleFileInfo
        {
            Name = name,
            Path = info.FullName,
            Size = info.Length,
            SizeFormatted = FormatFileSize(info.Length),
            Extension = ext,
            FileType = isArtFile ? "art" : GetFileType(ext),  // Mark art files specially
            Source = source,
            Description = customDescription ?? description ?? GetDefaultDescription(ext),
            LastModified = info.LastWriteTimeUtc,
            IsArtFile = isArtFile
        };
    }

    private static string GetFileType(string ext) => ext switch
    {
        ".ros" => "roster",
        ".fra" => "franchise",
        ".db" => "database",
        ".dat" => "archive",
        _ => "unknown"
    };

    private static string GetDefaultDescription(string ext) => ext switch
    {
        ".ros" => "Roster file",
        ".fra" => "Franchise file",
        ".db" => "Database file",
        ".dat" => "TERF Archive",
        _ => "Unknown file type"
    };

    private static string FormatFileSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F1} MB";
    }
}

public record LoadFileRequest
{
    public string Path { get; init; } = "";
}

public record SampleFileInfo
{
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public long Size { get; init; }
    public string SizeFormatted { get; init; } = "";
    public string Extension { get; init; } = "";
    public string FileType { get; init; } = "";
    public string Source { get; init; } = "";
    public string Description { get; init; } = "";
    public DateTime LastModified { get; init; }
    public bool IsArtFile { get; init; }  // True for art/texture .dat files (go to Art Explorer)
}

public record PlaygroundFileInfo
{
    public string FileName { get; init; } = "";
    public string OriginalName { get; init; } = "";
    public string FilePath { get; init; } = "";
    public long FileSize { get; init; }
    public string SizeFormatted { get; init; } = "";
    public string Extension { get; init; } = "";
    public string FileType { get; init; } = "";
    public bool IsArtFile { get; init; }
    public DateTime LastModified { get; init; }
    public bool HasOriginalInSamples { get; init; }
    public bool IsPlaygroundCopy { get; init; }
}

public record RenameFileRequest
{
    public string OldName { get; init; } = "";
    public string NewName { get; init; } = "";
}

public record DuplicateFileRequest
{
    public string SourceName { get; init; } = "";
    public string? NewName { get; init; }
}

public record FileFormatDetection
{
    public string FileName { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string Format { get; set; } = "unknown";
    public string? RecommendedExplorer { get; set; }
    public string? Error { get; set; }

    // TDB info
    public bool IsTdb { get; set; }
    public int TableCount { get; set; }
    public List<string> Tables { get; set; } = new();

    // TERF info
    public bool IsTerf { get; set; }
    public int TerfEntryCount { get; set; }
    public int TdbCount { get; set; }
    public int ImageCount { get; set; }

    // Image info
    public bool IsImage { get; set; }

    // Raw format info
    public string? MagicBytes { get; set; }
}
