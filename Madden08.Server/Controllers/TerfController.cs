using Madden08.API;
using Madden08.API.IO;
using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;
using System.Security.Cryptography;

namespace Madden08.Server.Controllers;

/// <summary>
/// Controller for working with TERF archive files (.dat).
/// Allows uploading, browsing entries, extracting playbooks,
/// classifying entries by content, and editing individual entries in-place.
/// </summary>
[ApiController]
[Route("api/terf")]
public class TerfController : ControllerBase
{
    private readonly MaddenService _maddenService;
    private readonly PlaybookFileService _playbookFileService;
    private readonly WorkspaceService _workspaceService;
    private readonly string _uploadDir;
    private readonly string _extractDir;
    private static string? _currentTerfPath;
    private static List<TerfEntryInfo>? _cachedEntries;
    private static string? _cachedTerfHash;

    // Editing state - tracks which TERF entry is currently loaded for editing
    private static int? _editingEntryIndex;
    private static string? _editingTempPath;
    private static string? _editingSourceTerfPath;
    private static string? _editingOpenedIn; // "madden" or "playbook"

    // Team names for playbook identification
    private static readonly string[] TeamNames =
    [
        "Bears", "Bengals", "Bills", "Broncos", "Browns", "Buccaneers", "Cardinals", "Chargers",
        "Chiefs", "Colts", "Cowboys", "Dolphins", "Eagles", "Falcons", "49ers", "Giants",
        "Jaguars", "Jets", "Lions", "Packers", "Panthers", "Patriots", "Raiders", "Rams",
        "Ravens", "Redskins", "Saints", "Seahawks", "Steelers", "Texans", "Titans", "Vikings"
    ];

    private static readonly string[] GenericDefensive = ["4-3", "3-4", "46", "Cover 2", "Balanced", "QB Contain"];
    private static readonly string[] GenericOffensive = ["Balanced", "Pass Balanced", "Run Balanced", "Run Heavy", "West Coast", "Run-n-Gun", "Trick Plays"];

    public TerfController(MaddenService maddenService, PlaybookFileService playbookFileService,
        WorkspaceService workspaceService, IWebHostEnvironment env)
    {
        _maddenService = maddenService;
        _playbookFileService = playbookFileService;
        _workspaceService = workspaceService;
        _uploadDir = Path.Combine(env.ContentRootPath, "terf_uploads");
        _extractDir = Path.Combine(env.ContentRootPath, "terf_extracts");

        if (!Directory.Exists(_uploadDir))
            Directory.CreateDirectory(_uploadDir);
        if (!Directory.Exists(_extractDir))
            Directory.CreateDirectory(_extractDir);

        // Configure QuickBMS for fallback decompression
        var quickBmsPath = Path.GetFullPath(Path.Combine(env.ContentRootPath, "..", "Madden-DAT-Decryptor", "Quick-BMS-GUI", "tools", "quickbms.exe"));
        var quickBmsScript = Path.GetFullPath(Path.Combine(env.ContentRootPath, "..", "Madden-DAT-Decryptor", "Quick-BMS-GUI", "Scripts", "madden_terf.bms"));

        Console.WriteLine($"QuickBMS Path: {quickBmsPath}, Exists: {System.IO.File.Exists(quickBmsPath)}");
        Console.WriteLine($"QuickBMS Script: {quickBmsScript}, Exists: {System.IO.File.Exists(quickBmsScript)}");

        if (System.IO.File.Exists(quickBmsPath) && System.IO.File.Exists(quickBmsScript))
        {
            TerfReader.SetQuickBmsPath(quickBmsPath, quickBmsScript);
            Console.WriteLine("QuickBMS configured for fallback decompression");
        }
        else
        {
            Console.WriteLine("QuickBMS not found - fallback decompression disabled");
        }
    }

    /// <summary>
    /// Upload a .dat TERF archive file.
    /// </summary>
    [HttpPost("upload")]
    public async Task<IActionResult> UploadTerf(IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { error = "No file uploaded" });

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext != ".dat")
            return BadRequest(new { error = "Only .dat files are supported" });

        try
        {
            // Calculate hash to avoid duplicates
            string hash;
            using (var md5 = MD5.Create())
            using (var stream = file.OpenReadStream())
            {
                var hashBytes = await md5.ComputeHashAsync(stream);
                hash = BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
            }

            var filePath = Path.Combine(_uploadDir, $"{hash}.dat");

            // Save file if not already cached
            if (!System.IO.File.Exists(filePath))
            {
                using var stream = new FileStream(filePath, FileMode.Create);
                await file.CopyToAsync(stream);
            }

            // Parse TERF and cache entries
            _currentTerfPath = filePath;
            _cachedTerfHash = hash;
            _cachedEntries = ParseTerfEntries(filePath);

            return Ok(new
            {
                success = true,
                path = filePath,
                originalName = file.FileName,
                hash,
                entryCount = _cachedEntries.Count,
                entries = _cachedEntries
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Get the currently loaded TERF file info and entries.
    /// </summary>
    [HttpGet("current")]
    public IActionResult GetCurrentTerf()
    {
        if (_currentTerfPath == null || _cachedEntries == null)
        {
            return Ok(new { loaded = false });
        }

        return Ok(new
        {
            loaded = true,
            path = _currentTerfPath,
            hash = _cachedTerfHash,
            entryCount = _cachedEntries.Count,
            entries = _cachedEntries
        });
    }

    /// <summary>
    /// Clears the static TERF cache (path, entries, hash) and editing state.
    /// Public so other controllers can call it during coordinated cleanup.
    /// </summary>
    public static void ClearStaticCache()
    {
        _currentTerfPath = null;
        _cachedEntries = null;
        _cachedTerfHash = null;
        _editingEntryIndex = null;
        _editingTempPath = null;
        _editingSourceTerfPath = null;
        _editingOpenedIn = null;
    }

    /// <summary>
    /// Clear the currently loaded TERF file cache.
    /// </summary>
    [HttpPost("clear")]
    public IActionResult ClearTerf()
    {
        // If editing, close the service first
        CleanupEditingState();
        ClearStaticCache();
        return Ok(new { success = true, message = "TERF cache cleared" });
    }

    /// <summary>
    /// List files in the active workspace that are valid TERF containers.
    /// Probes the first 4 bytes of each file for the ASCII "TERF" magic tag.
    /// Returns 404 if no workspace is active.
    /// </summary>
    [HttpGet("workspace-files")]
    public IActionResult GetWorkspaceFiles()
    {
        if (!_workspaceService.HasActiveWorkspace)
            return BadRequest(new { error = "No active workspace" });

        var allFiles = _workspaceService.GetPlaygroundFiles();
        var terfFiles = new List<object>();

        foreach (var file in allFiles)
        {
            try
            {
                var magic = new byte[4];
                using var fs = new FileStream(
                    file.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (fs.Read(magic, 0, 4) == 4 &&
                    System.Text.Encoding.ASCII.GetString(magic) == "TERF")
                {
                    terfFiles.Add(new
                    {
                        fileName     = file.FileName,
                        fullPath     = file.FullPath,
                        size         = file.Size,
                        displayLabel = file.DisplayLabel
                    });
                }
            }
            catch
            {
                // Skip unreadable files silently
            }
        }

        return Ok(new { files = terfFiles });
    }

    /// <summary>
    /// Load a .dat file from a local path (for files already in the project).
    /// </summary>
    [HttpPost("load")]
    public IActionResult LoadTerfFromPath([FromBody] LoadTerfRequest request)
    {
        if (string.IsNullOrEmpty(request.Path))
            return BadRequest(new { error = "Path is required" });

        if (!System.IO.File.Exists(request.Path))
            return NotFound(new { error = $"File not found: {request.Path}" });

        try
        {
            _currentTerfPath = request.Path;
            _cachedTerfHash = null; // No hash for local files
            _cachedEntries = ParseTerfEntries(request.Path);

            return Ok(new
            {
                success = true,
                path = _currentTerfPath,
                entryCount = _cachedEntries.Count,
                entries = _cachedEntries
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Get details about a specific entry.
    /// </summary>
    [HttpGet("entry/{index:int}")]
    public IActionResult GetEntry(int index)
    {
        if (_currentTerfPath == null || _cachedEntries == null)
            return BadRequest(new { error = "No TERF file loaded" });

        if (index < 0 || index >= _cachedEntries.Count)
            return NotFound(new { error = $"Entry {index} not found" });

        return Ok(_cachedEntries[index]);
    }

    /// <summary>
    /// Extract an entry and return its data as a playbook.
    /// </summary>
    [HttpGet("entry/{index:int}/playbook")]
    public IActionResult GetEntryAsPlaybook(int index)
    {
        if (_currentTerfPath == null || _cachedEntries == null)
            return BadRequest(new { error = "No TERF file loaded" });

        if (index < 0 || index >= _cachedEntries.Count)
            return NotFound(new { error = $"Entry {index} not found" });

        var entry = _cachedEntries[index];
        if (!entry.IsValidTdb)
            return BadRequest(new { error = $"Entry {index} is not a valid TDB file" });

        try
        {
            // Read the raw TERF data
            var terfEntries = TerfReader.Read(_currentTerfPath);
            var terfEntry = terfEntries[index];

            // Write to temp file
            var tempFile = Path.Combine(_extractDir, $"entry_{index}.db");
            System.IO.File.WriteAllBytes(tempFile, terfEntry.Data);

            try
            {
                using var api = MaddenAPI.Open(tempFile);

                var tables = api.GetTables();

                // Load playbook data
                List<Dictionary<string, object>> plays = [];
                List<Dictionary<string, object>> formations = [];
                List<Dictionary<string, object>> routeArt = [];
                List<Dictionary<string, object>> playLinks = [];
                List<Dictionary<string, object>> subStacks = [];
                List<Dictionary<string, object>> setList = [];      // Formation set definitions
                List<Dictionary<string, object>> setPlayers = [];   // Player positions per formation
                List<Dictionary<string, object>> playSlots = [];    // Play slot data (links routes to players)
                List<Dictionary<string, object>> setGroups = [];    // Set groups

                try { plays = api.GetTableRecords("PLYL"); } catch { }
                try { formations = api.GetTableRecords("PBFM"); } catch { }
                try { routeArt = api.GetTableRecords("ARTL"); } catch { }
                try { playLinks = api.GetTableRecords("PBPL"); } catch { }
                try { subStacks = api.GetTableRecords("PBST"); } catch { }
                try { setList = api.GetTableRecords("SETL"); } catch { }
                try { setPlayers = api.GetTableRecords("SETP"); } catch { }
                try { playSlots = api.GetTableRecords("PLYS"); } catch { }
                try { setGroups = api.GetTableRecords("SETG"); } catch { }

                return Ok(new
                {
                    entryIndex = index,
                    isValid = true,
                    fileSize = terfEntry.Data.Length,
                    tables = tables.Select(t => new
                    {
                        name = t.Name,
                        recordCount = t.RecordCount,
                        fieldCount = t.FieldCount
                    }).ToList(),
                    plays,
                    formations,
                    routeArt,
                    playLinks,
                    subStacks,
                    setList,       // SETL - formation sets
                    setPlayers,    // SETP - player positions
                    playSlots,     // PLYS - links routes to player slots
                    setGroups      // SETG - set groups
                });
            }
            finally
            {
                try { System.IO.File.Delete(tempFile); } catch { }
            }
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Download an entry as a .db file.
    /// </summary>
    [HttpGet("entry/{index:int}/download")]
    public IActionResult DownloadEntry(int index, [FromQuery] string? filename)
    {
        if (_currentTerfPath == null || _cachedEntries == null)
            return BadRequest(new { error = "No TERF file loaded" });

        if (index < 0 || index >= _cachedEntries.Count)
            return NotFound(new { error = $"Entry {index} not found" });

        try
        {
            var terfEntries = TerfReader.Read(_currentTerfPath);
            var entry = terfEntries[index];

            var downloadName = filename ?? $"entry_{index}.db";
            return File(entry.Data, "application/octet-stream", downloadName);
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Get playbook entries only (filtered view).
    /// </summary>
    [HttpGet("playbooks")]
    public IActionResult GetPlaybookEntries()
    {
        if (_currentTerfPath == null || _cachedEntries == null)
            return BadRequest(new { error = "No TERF file loaded" });

        var playbooks = _cachedEntries
            .Where(e => e.IsPlaybook && e.IsValidTdb)
            .ToList();

        return Ok(new
        {
            count = playbooks.Count,
            playbooks
        });
    }

    /// <summary>
    /// Classify all entries by probing their TDB table contents.
    /// Returns updated entries with ContentCategory, Description, TableCount, etc.
    /// </summary>
    [HttpPost("classify")]
    public IActionResult ClassifyEntries()
    {
        if (_currentTerfPath == null || _cachedEntries == null)
            return BadRequest(new { error = "No TERF file loaded" });

        try
        {
            var terfEntries = TerfReader.Read(_currentTerfPath);
            var updated = new List<TerfEntryInfo>();

            for (int i = 0; i < _cachedEntries.Count; i++)
            {
                var cached = _cachedEntries[i];
                var terfEntry = terfEntries[i];

                if (!cached.IsValidTdb || terfEntry.Data.Length == 0)
                {
                    // Non-TDB or empty entries
                    var category = terfEntry.Data.Length == 0 ? "Empty" : "Unknown";
                    string? sig = null;

                    // Check for MMAP signature
                    if (terfEntry.Data.Length >= 4)
                    {
                        var header = System.Text.Encoding.ASCII.GetString(terfEntry.Data, 0, 4);
                        if (header == "MMAP")
                        {
                            category = "Texture";
                            sig = "MMAP";
                        }
                    }

                    updated.Add(cached with
                    {
                        ContentCategory = category,
                        Description = category == "Empty" ? "Empty entry (0 bytes)" :
                                      category == "Texture" ? $"MMAP texture ({terfEntry.Data.Length / 1024.0:F1} KB)" :
                                      $"Unknown format ({terfEntry.Data.Length} bytes)",
                        Signature = sig ?? cached.Signature
                    });
                    continue;
                }

                // It's a valid TDB - probe it
                var tempFile = Path.Combine(_extractDir, $"classify_{i}.db");
                try
                {
                    System.IO.File.WriteAllBytes(tempFile, terfEntry.Data);
                    using var api = MaddenAPI.Open(tempFile);
                    var tables = api.GetTables();
                    var tableNames = tables.Select(t => t.Name.ToUpperInvariant()).ToHashSet();

                    int totalRecords = tables.Sum(t => t.RecordCount);
                    var tableNameList = tables.Select(t => t.Name).ToList();

                    // Classify by table contents
                    var (contentCategory, description) = ClassifyByTables(tableNames, tables, totalRecords);

                    // For GAMEDATA.dat entries, overlay team name mapping
                    if (cached.TeamName != null && contentCategory == "Playbook")
                    {
                        var playCount = tables.FirstOrDefault(t => t.Name.Equals("PLYL", StringComparison.OrdinalIgnoreCase))?.RecordCount ?? 0;
                        description = $"{cached.TeamName} {cached.PlaybookType} - {playCount} plays";
                        if (cached.IsGeneric) description += " (Generic)";
                    }

                    updated.Add(cached with
                    {
                        ContentCategory = contentCategory,
                        Description = description,
                        TableCount = tables.Count,
                        TableNames = tableNameList,
                        TotalRecords = totalRecords
                    });
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Classify] Entry {i} probe failed: {ex.Message}");
                    updated.Add(cached with
                    {
                        ContentCategory = "Unknown",
                        Description = $"TDB probe failed: {ex.Message}"
                    });
                }
                finally
                {
                    try { System.IO.File.Delete(tempFile); } catch { }
                }
            }

            _cachedEntries = updated;

            return Ok(new
            {
                success = true,
                entryCount = updated.Count,
                entries = updated
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Load a TERF entry for editing via ExplorerController.
    /// Extracts the entry, opens it in the appropriate service (MaddenService or PlaybookFileService),
    /// so all ExplorerController endpoints work automatically.
    /// </summary>
    [HttpPost("entry/{index:int}/edit")]
    public IActionResult LoadEntryForEditing(int index)
    {
        if (_currentTerfPath == null || _cachedEntries == null)
            return BadRequest(new { error = "No TERF file loaded" });

        if (index < 0 || index >= _cachedEntries.Count)
            return NotFound(new { error = $"Entry {index} not found" });

        var entry = _cachedEntries[index];
        if (!entry.IsValidTdb)
            return BadRequest(new { error = $"Entry {index} is not a valid TDB file" });

        try
        {
            // Clean up any previous editing session
            CleanupEditingState();

            // Extract entry bytes
            var terfEntries = TerfReader.Read(_currentTerfPath);
            var terfEntry = terfEntries[index];

            // Determine which service to use by probing table contents
            var tableNames = new HashSet<string>();
            var tempProbe = Path.Combine(_extractDir, $"probe_{index}.db");
            string contentCategory = entry.ContentCategory ?? "Unknown";
            int tableCount = 0;

            try
            {
                System.IO.File.WriteAllBytes(tempProbe, terfEntry.Data);
                using var probeApi = MaddenAPI.Open(tempProbe);
                var tables = probeApi.GetTables();
                tableNames = tables.Select(t => t.Name.ToUpperInvariant()).ToHashSet();
                tableCount = tables.Count;

                if (contentCategory == "Unknown")
                {
                    var (cat, _) = ClassifyByTables(tableNames, tables, tables.Sum(t => t.RecordCount));
                    contentCategory = cat;
                }
            }
            finally
            {
                try { System.IO.File.Delete(tempProbe); } catch { }
            }

            // Route to correct service:
            // - Has PLAY/TEAM/DCHT (roster-like) → MaddenService with .ros extension
            // - Everything else → PlaybookFileService with .db extension
            bool useRosterService = tableNames.Contains("PLAY") && tableNames.Contains("TEAM") && tableNames.Contains("DCHT");
            string openedIn;

            if (useRosterService)
            {
                // Save as .ros so MaddenService accepts it
                var tempPath = Path.Combine(_extractDir, $"terf_edit_{index}.ros");
                System.IO.File.WriteAllBytes(tempPath, terfEntry.Data);

                // Close PlaybookFileService if open
                if (_playbookFileService.IsOpen)
                    _playbookFileService.Close();

                // Close MaddenService if open (will be replaced)
                if (_maddenService.IsOpen)
                    _maddenService.Close();

                _maddenService.Open(tempPath);
                openedIn = "madden";
                _editingTempPath = tempPath;
            }
            else
            {
                // Save as .db for PlaybookFileService
                var tempPath = Path.Combine(_extractDir, $"terf_edit_{index}.db");
                System.IO.File.WriteAllBytes(tempPath, terfEntry.Data);

                // Close MaddenService if open
                if (_maddenService.IsOpen)
                    _maddenService.Close();

                // Close PlaybookFileService if open (will be replaced)
                if (_playbookFileService.IsOpen)
                    _playbookFileService.Close();

                _playbookFileService.Open(tempPath);
                openedIn = "playbook";
                _editingTempPath = tempPath;
            }

            _editingEntryIndex = index;
            _editingSourceTerfPath = _currentTerfPath;
            _editingOpenedIn = openedIn;

            return Ok(new
            {
                success = true,
                entryIndex = index,
                contentCategory,
                tableCount,
                openedIn
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Save the edited entry back into the TERF archive.
    /// </summary>
    [HttpPost("entry/{index:int}/save-back")]
    public IActionResult SaveEntryBack(int index)
    {
        if (_editingEntryIndex == null || _editingEntryIndex != index)
            return BadRequest(new { error = $"Entry {index} is not currently being edited" });

        if (_editingTempPath == null || _editingSourceTerfPath == null)
            return BadRequest(new { error = "No editing session active" });

        try
        {
            // Save via whichever service is open
            if (_editingOpenedIn == "madden" && _maddenService.IsOpen)
            {
                _maddenService.Save();
                _maddenService.Close();
            }
            else if (_editingOpenedIn == "playbook" && _playbookFileService.IsOpen)
            {
                _playbookFileService.Save();
                _playbookFileService.Close();
            }
            else
            {
                return BadRequest(new { error = "Editing service is not open" });
            }

            // Read the modified bytes
            var modifiedBytes = System.IO.File.ReadAllBytes(_editingTempPath);

            // Read original TERF
            var entries = TerfReader.Read(_editingSourceTerfPath);

            if (index < 0 || index >= entries.Count)
                return BadRequest(new { error = $"Entry index {index} out of range for TERF with {entries.Count} entries" });

            // Replace the entry data
            entries[index] = entries[index] with { Data = modifiedBytes };

            // Write back
            TerfWriter.Write(_editingSourceTerfPath, entries);

            var bytesWritten = modifiedBytes.Length;

            // Clean up temp file
            try { System.IO.File.Delete(_editingTempPath); } catch { }

            // Clear editing state
            _editingEntryIndex = null;
            _editingTempPath = null;
            _editingSourceTerfPath = null;
            _editingOpenedIn = null;

            // Re-parse entries to update cache
            _cachedEntries = ParseTerfEntries(_currentTerfPath!);

            return Ok(new
            {
                success = true,
                entryIndex = index,
                bytesWritten
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Discard edits and close the editing session.
    /// </summary>
    [HttpPost("entry/{index:int}/discard-edit")]
    public IActionResult DiscardEdit(int index)
    {
        if (_editingEntryIndex == null || _editingEntryIndex != index)
            return BadRequest(new { error = $"Entry {index} is not currently being edited" });

        CleanupEditingState();

        return Ok(new { success = true, message = $"Edit of entry {index} discarded" });
    }

    /// <summary>
    /// Get the current editing status.
    /// </summary>
    [HttpGet("edit-status")]
    public IActionResult GetEditStatus()
    {
        return Ok(new
        {
            isEditing = _editingEntryIndex != null,
            entryIndex = _editingEntryIndex,
            sourceTerfPath = _editingSourceTerfPath,
            openedIn = _editingOpenedIn
        });
    }

    /// <summary>
    /// List all .dat files available in the samples directories.
    /// Returns files from both samples/original/ and samples/modded/.
    /// </summary>
    [HttpGet("browse")]
    public IActionResult BrowseDataFiles()
    {
        try
        {
            var samplesDir = Path.Combine(
                Path.GetDirectoryName(typeof(TerfController).Assembly.Location) ?? "",
                "..", "..", "..", "samples");
            samplesDir = Path.GetFullPath(samplesDir);

            // Fallback: try relative to content root
            if (!Directory.Exists(samplesDir))
            {
                var env = HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>();
                samplesDir = Path.Combine(env.ContentRootPath, "samples");
            }

            var files = new List<object>();

            foreach (var subdir in new[] { "original", "modded" })
            {
                var dir = Path.Combine(samplesDir, subdir);
                if (!Directory.Exists(dir)) continue;

                foreach (var filePath in Directory.GetFiles(dir, "*.dat").OrderBy(f => Path.GetFileName(f)))
                {
                    var fi = new FileInfo(filePath);
                    files.Add(new
                    {
                        name = fi.Name,
                        path = fi.FullName,
                        source = subdir,
                        size = fi.Length,
                        sizeFormatted = fi.Length > 1024 * 1024
                            ? $"{fi.Length / 1024.0 / 1024.0:F1} MB"
                            : $"{fi.Length / 1024.0:F1} KB",
                        lastModified = fi.LastWriteTimeUtc
                    });
                }
            }

            return Ok(new { files });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Load a TERF file using metadata-only (lazy) loading.
    /// Does not read entry data into memory — only DIR1/COMP metadata.
    /// Suitable for very large files (1GB+ portrait archives, etc.)
    /// </summary>
    [HttpPost("load-lazy")]
    public IActionResult LoadTerfLazy([FromBody] LoadTerfRequest request)
    {
        if (string.IsNullOrEmpty(request.Path))
            return BadRequest(new { error = "Path is required" });

        if (!System.IO.File.Exists(request.Path))
            return NotFound(new { error = $"File not found: {request.Path}" });

        try
        {
            _currentTerfPath = request.Path;
            _cachedTerfHash = null;
            _cachedEntries = ParseTerfEntriesLazy(request.Path);

            return Ok(new
            {
                success = true,
                path = _currentTerfPath,
                entryCount = _cachedEntries.Count,
                entries = _cachedEntries,
                lazyLoaded = true
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Get a texture preview for a specific entry.
    /// Returns base64-encoded PNG for EA-P8 and MMAP textures.
    /// </summary>
    [HttpGet("entry/{index:int}/preview")]
    public IActionResult GetEntryPreview(int index, [FromQuery] int maxSize = 256)
    {
        if (_currentTerfPath == null || _cachedEntries == null)
            return BadRequest(new { error = "No TERF file loaded" });

        if (index < 0 || index >= _cachedEntries.Count)
            return NotFound(new { error = $"Entry {index} not found" });

        try
        {
            // Read just this one entry
            var entry = TerfReader.ReadEntry(_currentTerfPath, index);

            if (entry.Data.Length == 0)
                return Ok(new { preview = (string?)null, reason = "Empty entry" });

            // Try EA Shape format
            if (Madden08.API.IO.EaShapeReader.IsEaShapeFormat(entry.Data))
            {
                var info = Madden08.API.IO.EaShapeReader.ReadInfo(entry.Data);
                var png = Madden08.API.IO.EaShapeReader.ToPng(entry.Data);
                if (png != null)
                {
                    return Ok(new
                    {
                        preview = Convert.ToBase64String(png),
                        format = "EA-P8",
                        width = info?.Width,
                        height = info?.Height,
                        pixelFormat = info?.Format == 9 ? "8bpp" : "4bpp",
                        paletteSize = info?.PaletteEntryCount,
                        dataSize = entry.Data.Length
                    });
                }
            }

            // Try MMAP format
            if (entry.Data.Length >= 4 && entry.Data[0] == 'M' && entry.Data[1] == 'M' &&
                entry.Data[2] == 'A' && entry.Data[3] == 'P')
            {
                return Ok(new
                {
                    preview = (string?)null,
                    format = "MMAP",
                    reason = "MMAP preview not yet implemented",
                    dataSize = entry.Data.Length
                });
            }

            return Ok(new
            {
                preview = (string?)null,
                format = "Unknown",
                firstBytes = entry.Data.Length >= 8
                    ? BitConverter.ToString(entry.Data, 0, Math.Min(8, entry.Data.Length))
                    : null,
                dataSize = entry.Data.Length
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    private void CleanupEditingState()
    {
        try
        {
            if (_editingOpenedIn == "madden" && _maddenService.IsOpen)
                _maddenService.Close();
            else if (_editingOpenedIn == "playbook" && _playbookFileService.IsOpen)
                _playbookFileService.Close();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TerfController] Error closing service during cleanup: {ex.Message}");
        }

        if (_editingTempPath != null)
        {
            try { System.IO.File.Delete(_editingTempPath); } catch { }
        }

        _editingEntryIndex = null;
        _editingTempPath = null;
        _editingSourceTerfPath = null;
        _editingOpenedIn = null;
    }

    private static (string Category, string Description) ClassifyByTables(
        HashSet<string> tableNames,
        List<Madden08.API.Domain.TableExplorer.TableSchema> tables,
        int totalRecords)
    {
        // Has PLAY+TEAM+DCHT → "Roster"
        if (tableNames.Contains("PLAY") && tableNames.Contains("TEAM") && tableNames.Contains("DCHT"))
        {
            var playerCount = tables.FirstOrDefault(t => t.Name.Equals("PLAY", StringComparison.OrdinalIgnoreCase))?.RecordCount ?? 0;
            var teamCount = tables.FirstOrDefault(t => t.Name.Equals("TEAM", StringComparison.OrdinalIgnoreCase))?.RecordCount ?? 0;
            return ("Roster", $"{playerCount} players, {teamCount} teams, {tables.Count} tables");
        }

        // Has PLYL+ARTL, no PLAY → "Playbook"
        if (tableNames.Contains("PLYL") && tableNames.Contains("ARTL") && !tableNames.Contains("PLAY"))
        {
            var playCount = tables.FirstOrDefault(t => t.Name.Equals("PLYL", StringComparison.OrdinalIgnoreCase))?.RecordCount ?? 0;
            var plcmCount = tables.FirstOrDefault(t => t.Name.Equals("PLCM", StringComparison.OrdinalIgnoreCase))?.RecordCount ?? 0;
            var plrdCount = tables.FirstOrDefault(t => t.Name.Equals("PLRD", StringComparison.OrdinalIgnoreCase))?.RecordCount ?? 0;
            var playbookType = (plcmCount > 0 || plrdCount > 0) ? "Offensive" : "Defensive";
            return ("Playbook", $"{playbookType} - {playCount} plays, {tables.Count} tables");
        }

        // TableCount > 50 → "Franchise"
        if (tables.Count > 50)
        {
            return ("Franchise", $"{tables.Count} tables, {totalRecords} records");
        }

        // Has GOPT or SOPT → "Settings"
        if (tableNames.Contains("GOPT") || tableNames.Contains("SOPT"))
        {
            return ("Settings", $"{tables.Count} tables, {totalRecords} records");
        }

        // Has PSNG or PCDE → "Presentation"
        if (tableNames.Contains("PSNG") || tableNames.Contains("PCDE"))
        {
            return ("Presentation", $"{tables.Count} tables, {totalRecords} records");
        }

        // Has SCHD, TableCount < 5 → "Schedule"
        if (tableNames.Contains("SCHD") && tables.Count < 5)
        {
            return ("Schedule", $"{tables.Count} tables, {totalRecords} records");
        }

        // Has UINF or UPST → "Profile"
        if (tableNames.Contains("UINF") || tableNames.Contains("UPST"))
        {
            return ("Profile", $"{tables.Count} tables, {totalRecords} records");
        }

        // IsValidTdb, TotalRecords == 0 → "Template"
        if (totalRecords == 0)
        {
            return ("Template", $"Empty template - {tables.Count} tables, 0 records");
        }

        return ("Unknown", $"{tables.Count} tables, {totalRecords} records");
    }

    private List<TerfEntryInfo> ParseTerfEntries(string path)
    {
        var entries = TerfReader.Read(path);
        var result = new List<TerfEntryInfo>();

        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];

            // Check for TDB signature and scan for table names
            bool isValidTdb = entry.Data.Length >= 2 && entry.Data[0] == 'D' && entry.Data[1] == 'B';
            string? signature = isValidTdb ? "DB" : null;
            bool hasArtl = false, hasPbfm = false, hasPlyl = false;

            if (isValidTdb)
            {
                var dataStr = System.Text.Encoding.ASCII.GetString(entry.Data.Take(512).ToArray());
                hasArtl = dataStr.Contains("ARTL");
                hasPbfm = dataStr.Contains("PBFM");
                hasPlyl = dataStr.Contains("PLYL");
            }

            // Determine playbook type based on index (for GAMEDATA.dat compatibility)
            bool isPlaybook = i <= 78;
            string? playbookType = null;
            string? teamName = null;
            bool isGeneric = false;

            if (i <= 31)
            {
                playbookType = "Defensive";
                teamName = i < TeamNames.Length ? TeamNames[i] : null;
            }
            else if (i >= 32 && i <= 37)
            {
                playbookType = "Defensive";
                teamName = GenericDefensive[i - 32];
                isGeneric = true;
            }
            else if (i >= 40 && i <= 71)
            {
                playbookType = "Offensive";
                teamName = (i - 40) < TeamNames.Length ? TeamNames[i - 40] : null;
            }
            else if (i >= 72 && i <= 78)
            {
                playbookType = "Offensive";
                teamName = (i - 72) < GenericOffensive.Length ? GenericOffensive[i - 72] : null;
                isGeneric = true;
            }

            // Detect entry format
            string entryFormat = DetectEntryFormat(entry.Data);
            int? width = null, height = null;
            bool previewAvailable = false;

            if (entryFormat == "EA-P8")
            {
                var info = Madden08.API.IO.EaShapeReader.ReadInfo(entry.Data);
                if (info != null)
                {
                    width = info.Width;
                    height = info.Height;
                    previewAvailable = true;
                }
            }

            result.Add(new TerfEntryInfo
            {
                Index = i,
                Size = entry.Data.Length,
                IsCompressed = entry.Algo != 0,
                CompressedSize = entry.Size,
                DecompressedSize = entry.DecompressedSize,
                Algo = entry.Algo,
                IsValidTdb = isValidTdb,
                Signature = signature,
                HasArtl = hasArtl,
                HasPbfm = hasPbfm,
                HasPlyl = hasPlyl,
                IsPlaybook = isPlaybook,
                PlaybookType = playbookType,
                TeamName = teamName,
                IsGeneric = isGeneric,
                EntryFormat = entryFormat,
                Width = width,
                Height = height,
                PreviewAvailable = previewAvailable
            });
        }

        return result;
    }

    /// <summary>
    /// Parses TERF entries using metadata-only loading (no data read into memory).
    /// Reads just the first few bytes of each entry to detect format.
    /// </summary>
    private List<TerfEntryInfo> ParseTerfEntriesLazy(string path)
    {
        var (entries, dataChunkStart) = TerfReader.ReadMetadataOnly(path);
        var result = new List<TerfEntryInfo>();

        // Open file once to probe first bytes of each entry
        using var fs = System.IO.File.OpenRead(path);
        using var reader = new BinaryReader(fs);

        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];

            // Read just the first 64 bytes to detect format
            byte[] headerBytes = Array.Empty<byte>();
            if (dataChunkStart > 0 && entry.Size > 0)
            {
                var absoluteOffset = dataChunkStart + entry.Offset;
                if (absoluteOffset < fs.Length)
                {
                    reader.BaseStream.Seek(absoluteOffset, SeekOrigin.Begin);
                    int bytesToRead = Math.Min(64, entry.Size);
                    headerBytes = reader.ReadBytes(bytesToRead);
                }
            }

            // For compressed entries, we can't detect format from raw bytes without decompression.
            // But we can still fill in metadata fields.
            bool isCompressed = entry.Algo != 0;
            int effectiveSize = isCompressed ? entry.DecompressedSize : entry.Size;
            bool isEmpty = entry.Size == 0;

            // Format detection from raw header bytes (only reliable for uncompressed entries)
            string entryFormat = "Unknown";
            bool isValidTdb = false;
            string? signature = null;
            int? width = null, height = null;
            bool previewAvailable = false;

            if (isEmpty)
            {
                entryFormat = "Empty";
            }
            else if (!isCompressed && headerBytes.Length >= 4)
            {
                entryFormat = DetectEntryFormat(headerBytes);

                if (entryFormat == "TDB")
                {
                    isValidTdb = true;
                    signature = "DB";
                }
                else if (entryFormat == "EA-P8" && headerBytes.Length >= 0x28)
                {
                    width = BitConverter.ToUInt16(headerBytes, 0x20);
                    height = BitConverter.ToUInt16(headerBytes, 0x22);
                    previewAvailable = true;
                }
            }
            else if (isCompressed)
            {
                entryFormat = "Compressed";
            }

            result.Add(new TerfEntryInfo
            {
                Index = i,
                Size = effectiveSize,
                IsCompressed = isCompressed,
                CompressedSize = entry.Size,
                DecompressedSize = entry.DecompressedSize,
                Algo = entry.Algo,
                IsValidTdb = isValidTdb,
                Signature = signature,
                EntryFormat = entryFormat,
                Width = width,
                Height = height,
                PreviewAvailable = previewAvailable
            });
        }

        return result;
    }

    private static string DetectEntryFormat(byte[] data)
    {
        if (data.Length == 0) return "Empty";

        if (data.Length >= 2 && data[0] == 'D' && data[1] == 'B')
            return "TDB";

        if (data.Length >= 4 && data[0] == 'M' && data[1] == 'M' && data[2] == 'A' && data[3] == 'P')
            return "MMAP";

        if (data.Length >= 4 && data[0] == 0x00 && data[1] == 0x01 && data[2] == 0x02 && data[3] == 0x03)
            return "EA-P8";

        if (data.Length >= 4 && data[0] == 'D' && data[1] == 'D' && data[2] == 'S' && data[3] == ' ')
            return "DDS";

        return "Raw";
    }
}

public record LoadTerfRequest
{
    public string Path { get; init; } = "";
}

public record TerfEntryInfo
{
    public int Index { get; init; }
    public int Size { get; init; }
    public bool IsCompressed { get; init; }
    public int CompressedSize { get; init; }
    public int DecompressedSize { get; init; }
    public int Algo { get; init; }
    public bool IsValidTdb { get; init; }
    public string? Signature { get; init; }
    public bool HasArtl { get; init; }
    public bool HasPbfm { get; init; }
    public bool HasPlyl { get; init; }
    public bool IsPlaybook { get; init; }
    public string? PlaybookType { get; init; }
    public string? TeamName { get; init; }
    public bool IsGeneric { get; init; }

    // Classification fields (populated by /classify endpoint)
    public string ContentCategory { get; init; } = "Unknown";
    public string? Description { get; init; }
    public int TableCount { get; init; }
    public List<string> TableNames { get; init; } = [];
    public int TotalRecords { get; init; }

    // Format detection fields (populated by metadata-only load)
    public string EntryFormat { get; init; } = "Unknown";  // "TDB", "MMAP", "EA-P8", "DDS", "Raw", "Empty", "Compressed"
    public int? Width { get; init; }
    public int? Height { get; init; }
    public bool PreviewAvailable { get; init; }
}
