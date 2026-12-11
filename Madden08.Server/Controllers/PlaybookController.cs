using Madden08.API.IO;
using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

/// <summary>
/// Controller for accessing playbook data.
/// Supports two modes:
/// 1. Loading from currently open TDB file (franchise/roster files)
/// 2. Loading from GAMEDATA.dat TERF archive by team/entry index
/// </summary>
[ApiController]
[Route("api/playbook")]
public class PlaybookController : ControllerBase
{
    private readonly MaddenService _maddenService;
    private readonly PlaybookFileService _playbookFileService;
    private readonly PlaybookService _playbookService;
    private readonly IWebHostEnvironment _env;

    // Known playbook-related table names in franchise and playbook files
    private static readonly string[] PlaybookTableNames =
    [
        // Core playbook tables (from .db playbook files)
        "ARTL",  // Art/Route coordinates for play diagrams (bezier control points)
        "PBFM",  // Playbook Formations
        "PLYL",  // Play definitions
        "PSAL",  // Player slot assignments
        "SETL",  // Settings list
        "PBAI",  // Playbook AI tendencies
        "PBAU",  // Playbook audibles
        "PBPL",  // Playbook plays
        "PLRD",  // Play route data
        "FORM",  // Formations
        // Franchise file tables
        "PLRT",  // Play routes (franchise)
        "PSOF",  // Play setup - offense
        "PSDE",  // Defensive play setup
        "TSPB",  // Team playbooks
        "PLAY"   // Plays (if present)
    ];

    public PlaybookController(MaddenService maddenService, PlaybookFileService playbookFileService, PlaybookService playbookService, IWebHostEnvironment env)
    {
        _maddenService = maddenService;
        _playbookFileService = playbookFileService;
        _playbookService = playbookService;
        _env = env;
    }

    // ===== GAMEDATA.dat Playbook Endpoints =====

    /// <summary>
    /// Gets whether GAMEDATA.dat is available and lists all available playbooks.
    /// Also includes session copy status for modified file tracking.
    /// Read-only status check — does NOT create playground copies or modify state.
    /// </summary>
    [HttpGet("gamedata/status")]
    public IActionResult GetGameDataStatus()
    {
        if (!_playbookService.IsAvailable || string.IsNullOrEmpty(_playbookService.GameDataPath))
        {
            return Ok(new
            {
                available = false,
                path = "",
                fileName = "",
                directory = "",
                sourceDirectory = "",
                hasSessionCopy = false,
                hasPlaygroundCopy = false,
                playbooks = Array.Empty<object>(),
                modificationCount = 0,
                recentModifications = Array.Empty<object>(),
                quickBmsAvailable = TerfReader.IsQuickBmsConfigured,
                decompressionMethod = TerfReader.IsQuickBmsConfigured ? "quickbms" : "internal"
            });
        }

        var fullPath = _playbookService.GameDataPath;
        var fileName = System.IO.Path.GetFileName(fullPath);
        var directory = System.IO.Path.GetDirectoryName(fullPath) ?? "";
        var dirName = System.IO.Path.GetFileName(directory);

        var workingDir = _playbookService.HasPlaygroundCopy ? "playground/" : (string.IsNullOrEmpty(dirName) ? "" : dirName + "/");

        return Ok(new
        {
            available = _playbookService.IsAvailable,
            path = fullPath,
            fileName = fileName,
            directory = workingDir,
            sourceDirectory = string.IsNullOrEmpty(dirName) ? "" : dirName + "/",
            hasSessionCopy = _playbookService.HasSessionCopy,
            hasPlaygroundCopy = _playbookService.HasPlaygroundCopy,
            playbooks = _playbookService.GetAvailablePlaybooks(),
            modificationCount = _playbookService.SessionModifications.Count,
            recentModifications = _playbookService.SessionModifications.TakeLast(10).Reverse().ToList(),
            quickBmsAvailable = TerfReader.IsQuickBmsConfigured,
            decompressionMethod = TerfReader.IsQuickBmsConfigured ? "quickbms" : "internal"
        });
    }

    /// <summary>
    /// Sets a custom GAMEDATA.dat path (for hosted files).
    /// </summary>
    [HttpPost("gamedata/setpath")]
    public IActionResult SetGameDataPath([FromBody] SetPathRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.Path))
        {
            return BadRequest(new { error = "Path is required" });
        }

        if (!System.IO.File.Exists(request.Path))
        {
            return NotFound(new { error = $"File not found: {request.Path}" });
        }

        _playbookService.SetGameDataPath(request.Path);
        return Ok(new
        {
            success = true,
            path = _playbookService.GameDataPath,
            available = _playbookService.IsAvailable
        });
    }

    /// <summary>
    /// Resets to the default GAMEDATA.dat path (user's Documents folder).
    /// </summary>
    [HttpPost("gamedata/resetpath")]
    public IActionResult ResetGameDataPath()
    {
        _playbookService.ResetToDefaultPath();
        return Ok(new
        {
            success = true,
            path = _playbookService.GameDataPath,
            available = _playbookService.IsAvailable
        });
    }

    /// <summary>
    /// Downloads the current playground copy of GAMEDATA.dat (with any edits).
    /// </summary>
    [HttpGet("gamedata/download")]
    public IActionResult DownloadGameData()
    {
        // Get data from playground copy (or original if no playground exists)
        var data = _playbookService.HasPlaygroundCopy
            ? _playbookService.GetPlaygroundData()
            : (_playbookService.IsAvailable ? System.IO.File.ReadAllBytes(_playbookService.GameDataPath) : null);

        if (data == null)
        {
            return BadRequest(new { error = "No file available to download" });
        }

        var fileName = System.IO.Path.GetFileNameWithoutExtension(_playbookService.GameDataPath);
        return File(data, "application/octet-stream", $"{fileName}.dat");
    }

    /// <summary>
    /// Downloads the original GAMEDATA.dat file (without modifications).
    /// </summary>
    [HttpGet("gamedata/download-original")]
    public IActionResult DownloadOriginalGameData()
    {
        if (!_playbookService.IsAvailable)
        {
            return NotFound(new { error = "GAMEDATA.dat not found" });
        }

        var data = System.IO.File.ReadAllBytes(_playbookService.GameDataPath);
        var fileName = System.IO.Path.GetFileName(_playbookService.GameDataPath);
        return File(data, "application/octet-stream", fileName);
    }

    /// <summary>
    /// Saves session copy back to original GAMEDATA.dat.
    /// Creates a timestamped backup of the original first.
    /// </summary>
    [HttpPost("gamedata/save")]
    public IActionResult SaveGameData()
    {
        if (!_playbookService.HasSessionCopy)
        {
            return BadRequest(new { error = "No changes to save" });
        }

        var backupPath = _playbookService.SaveSessionToOriginal();
        return Ok(new
        {
            success = true,
            backup = backupPath,
            message = "Changes saved to original file"
        });
    }

    /// <summary>
    /// Deploys the modified GAMEDATA.dat to the user's Documents folder.
    /// Creates a backup of any existing file first.
    /// </summary>
    [HttpPost("gamedata/deploy-to-documents")]
    public IActionResult DeployToDocuments([FromBody] InstallRequest? request = null)
    {
        var r = _playbookService.InstallToGame(request?.TargetPath);
        if (!r.Success) return BadRequest(new { error = r.Error, path = r.Target });
        return Ok(new
        {
            success = true,
            path = r.Target,
            backup = r.BackupPath,
            message = r.BackupPath != null
                ? $"Installed to {r.Target} (backup: {System.IO.Path.GetFileName(r.BackupPath)}). Start Madden to see the changes."
                : $"Installed to {r.Target}. Start Madden to see the changes."
        });
    }

    /// <summary>Where "Install to game" writes (the game loads GAMEDATA.dat from Documents\Madden NFL 08).</summary>
    [HttpGet("gamedata/install-target")]
    public IActionResult GetInstallTarget() => Ok(new { path = PlaybookService.DefaultGameDataTarget, exists = System.IO.File.Exists(PlaybookService.DefaultGameDataTarget) });

    /// <summary>
    /// Gets list of modifications made in current session.
    /// Useful for tracking what plays/routes were changed for in-game verification.
    /// </summary>
    [HttpGet("gamedata/modifications")]
    public IActionResult GetModifications()
    {
        return Ok(new
        {
            modifications = _playbookService.SessionModifications,
            count = _playbookService.SessionModifications.Count
        });
    }

    /// <summary>
    /// Discards session copy and reloads from original GAMEDATA.dat.
    /// </summary>
    [HttpPost("gamedata/reset")]
    public IActionResult ResetGameData()
    {
        _playbookService.ClearSession();
        return Ok(new
        {
            success = true,
            message = "Session cleared, reverted to original file"
        });
    }

    /// <summary>
    /// Gets playbook data from the currently loaded standalone .db playbook file.
    /// This is used when a user uploads a standalone playbook .db file.
    /// </summary>
    [HttpGet("current")]
    public IActionResult GetCurrentPlaybook()
    {
        if (!_playbookFileService.IsOpen)
        {
            return NotFound(new { error = "No playbook file currently loaded" });
        }

        return _playbookFileService.Execute(api =>
        {
            try
            {
                var tables = api.GetTables();
                var tableNames = tables.Select(t => t.Name.ToUpperInvariant()).ToHashSet();

                // Check if it's a playbook (has PLYL/ARTL tables)
                if (!tableNames.Contains("PLYL") || !tableNames.Contains("ARTL"))
                {
                    return BadRequest(new { error = "Loaded file is not a playbook (missing PLYL/ARTL tables)" });
                }

                // Build playbook response similar to GetPlaybook but from current TDB
                var plays = api.GetTableRecords("PLYL");
                var routeArt = api.GetTableRecords("ARTL");
                var playSlots = tableNames.Contains("PLYS") ? api.GetTableRecords("PLYS") : new List<Dictionary<string, object>>();
                var formations = tableNames.Contains("PBFM") ? api.GetTableRecords("PBFM") : new List<Dictionary<string, object>>();
                var setPlayers = tableNames.Contains("SETP") ? api.GetTableRecords("SETP") : new List<Dictionary<string, object>>();
                var playLinks = tableNames.Contains("PBPL") ? api.GetTableRecords("PBPL") : new List<Dictionary<string, object>>();

                return Ok(new
                {
                    isValid = true,
                    source = "current",
                    fileName = System.IO.Path.GetFileName(_playbookFileService.CurrentFile ?? "Unknown"),
                    fileSize = new System.IO.FileInfo(_playbookFileService.CurrentFile ?? "").Length,
                    tables = tables.Select(t => new { name = t.Name, recordCount = t.RecordCount }),
                    plays = plays,
                    routeArt = routeArt,
                    playSlots = playSlots,
                    formations = formations,
                    setPlayers = setPlayers,
                    playLinks = playLinks
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        });
    }

    /// <summary>
    /// Closes the currently loaded standalone .db playbook file.
    /// </summary>
    [HttpPost("current/close")]
    public IActionResult CloseCurrentPlaybook()
    {
        if (!_playbookFileService.IsOpen)
        {
            return Ok(new { success = true, message = "No playbook file was open" });
        }

        _playbookFileService.Close();
        return Ok(new { success = true, message = "Playbook file closed" });
    }

    /// <summary>
    /// Closes all playbook-related state atomically:
    /// standalone .db playbook file handle AND GAMEDATA.dat session copy.
    /// Used by frontend when clearing TERF or resetting GAMEDATA to ensure no orphaned handles.
    /// </summary>
    [HttpPost("close-all")]
    public IActionResult CloseAllPlaybookState()
    {
        var closed = new List<string>();
        if (_playbookFileService.IsOpen)
        {
            _playbookFileService.Close();
            closed.Add("playbookFile");
        }
        if (_playbookService.HasSessionCopy)
        {
            _playbookService.ClearSession();
            closed.Add("gameDataSession");
        }
        return Ok(new { success = true, closed });
    }

    /// <summary>
    /// Gets a specific playbook from GAMEDATA.dat by entry index.
    /// Entry indices: 0-31 = team defensive, 32-39 = generic defensive,
    /// 40-71 = team offensive, 72-78 = generic offensive
    /// </summary>
    [HttpGet("gamedata/{entryIndex:int}")]
    public IActionResult GetPlaybookFromGameData(int entryIndex)
    {
        if (!_playbookService.IsAvailable)
        {
            return NotFound(new { error = "GAMEDATA.dat not found", path = _playbookService.GameDataPath });
        }

        var playbook = _playbookService.GetPlaybook(entryIndex);
        if (playbook == null)
        {
            return NotFound(new { error = $"Entry {entryIndex} not found in GAMEDATA.dat" });
        }

        if (!playbook.IsValid)
        {
            return BadRequest(new { error = playbook.ErrorMessage, entryIndex });
        }

        return Ok(playbook);
    }

    /// <summary>
    /// Updates routes in a playbook.
    /// </summary>
    [HttpPut("routes")]
    public IActionResult UpdateRoutes([FromBody] UpdateRoutesRequest request)
    {
        if (request.Changes == null || request.Changes.Count == 0)
        {
            return BadRequest(new { error = "No route changes provided" });
        }

        var changes = request.Changes.Select(c => new RouteChange
        {
            PlayId = c.PlayId,
            SlotIndex = c.SlotIndex,
            RoutePoints = c.RoutePoints?.Select(p => new RoutePoint
            {
                XOffset = p.XOffset,
                YOffset = p.YOffset,
                Command = p.Command,
                ControlU = p.ControlU,
                ControlV = p.ControlV,
                ControlType = p.ControlType,
                CurveType = p.CurveType,
                LookType = p.LookType
            }).ToList() ?? []
        }).ToList();

        var result = _playbookService.UpdateRoutes(request.EntryIndex, changes, request.ArtlOnly);

        if (!result.Success)
        {
            return BadRequest(new { error = result.Error });
        }

        return Ok(result);
    }

    /// <summary>
    /// Updates play fields (name, type) in a playbook entry.
    /// </summary>
    [HttpPut("plays/fields")]
    public IActionResult UpdatePlayFields([FromBody] UpdatePlayFieldsRequest request)
    {
        if (request.Changes == null || request.Changes.Count == 0)
        {
            return BadRequest(new { error = "No play field changes provided" });
        }

        var changes = request.Changes.Select(c => new PlayFieldChange
        {
            PlayId = c.PlayId,
            Name = c.Name,
            PlayType = c.PlayType
        }).ToList();

        var result = _playbookService.UpdatePlayFields(request.EntryIndex, changes);

        if (!result.Success)
        {
            return BadRequest(new { error = result.Error });
        }

        return Ok(result);
    }

    /// <summary>
    /// Updates formation fields (name) in a playbook entry.
    /// </summary>
    [HttpPut("formations/fields")]
    public IActionResult UpdateFormationFields([FromBody] UpdateFormationFieldsRequest request)
    {
        if (request.Changes == null || request.Changes.Count == 0)
        {
            return BadRequest(new { error = "No formation field changes provided" });
        }

        var changes = request.Changes.Select(c => new FormationFieldChange
        {
            FormationId = c.FormationId,
            Name = c.Name
        }).ToList();

        var result = _playbookService.UpdateFormationFields(request.EntryIndex, changes);

        if (!result.Success)
        {
            return BadRequest(new { error = result.Error });
        }

        return Ok(result);
    }

    /// <summary>
    /// Validates a playbook entry for cross-reference integrity, range validity, and structure.
    /// </summary>
    [HttpGet("entry/{index:int}/validate")]
    public IActionResult ValidateEntry(int index)
    {
        if (!_playbookService.IsAvailable)
        {
            return NotFound(new { error = "GAMEDATA.dat not found" });
        }

        var result = _playbookService.ValidatePlaybook(index);
        return Ok(result);
    }

    /// <summary>
    /// Gets a team's offensive or defensive playbook.
    /// NOTE: The actual GAMEDATA.dat layout has offensive playbooks at entries 48-70 (not 40-71).
    /// Entries 0-47 contain defensive playbooks or special teams data.
    /// </summary>
    [HttpGet("team/{teamIndex:int}/{type}")]
    public IActionResult GetTeamPlaybook(int teamIndex, string type)
    {
        if (teamIndex < 0 || teamIndex > 31)
        {
            return BadRequest(new { error = "Team index must be 0-31" });
        }

        // Corrected mapping based on actual GAMEDATA.dat content analysis:
        // Offensive playbooks: entries 48-70 (with some gaps)
        // Defensive playbooks: entries 0-31 (with many corrupted/empty entries)
        int entryIndex = type.ToLowerInvariant() switch
        {
            "offensive" or "offense" or "off" => teamIndex + Madden08.Server.Services.Playbook.PlaybookCatalog.OffenseEntryOffset,  // verified in game: offense = id + 40
            "defensive" or "defense" or "def" => teamIndex,
            _ => -1
        };

        if (entryIndex == -1)
        {
            return BadRequest(new { error = "Type must be 'offensive' or 'defensive'" });
        }

        return GetPlaybookFromGameData(entryIndex);
    }

    /// <summary>
    /// Lists all playbook-related tables found in the currently loaded file.
    /// Checks PlaybookFileService first (standalone .db), then MaddenService (roster/franchise).
    /// </summary>
    [HttpGet("tables")]
    public IActionResult GetPlaybookTables()
    {
        if (!_playbookFileService.IsOpen && !_maddenService.IsOpen)
            return BadRequest("No file open");

        try
        {
            List<PlaybookTableInfo> tables;
            if (_playbookFileService.IsOpen)
            {
                tables = _playbookFileService.Execute(api =>
                {
                    var allTables = api.GetTables();
                    return allTables
                        .Where(t => PlaybookTableNames.Contains(t.Name, StringComparer.OrdinalIgnoreCase))
                        .Select(t => new PlaybookTableInfo
                        {
                            Name = t.Name,
                            RecordCount = t.RecordCount,
                            FieldCount = t.FieldCount
                        })
                        .ToList();
                });
            }
            else
            {
                tables = _maddenService.Execute(api =>
                {
                    var allTables = api.GetTables();
                    return allTables
                        .Where(t => PlaybookTableNames.Contains(t.Name, StringComparer.OrdinalIgnoreCase))
                        .Select(t => new PlaybookTableInfo
                        {
                            Name = t.Name,
                            RecordCount = t.RecordCount,
                            FieldCount = t.FieldCount
                        })
                        .ToList();
                });
            }

            return Ok(new
            {
                count = tables.Count,
                tables
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error getting playbook tables: {ex}");
            return StatusCode(500, ex.Message);
        }
    }

    /// <summary>
    /// Gets all route data from the PLRT table.
    /// </summary>
    [HttpGet("routes")]
    public IActionResult GetRoutes()
    {
        return GetTableData("PLRT");
    }

    /// <summary>
    /// Gets offensive play setup data from the PSOF table.
    /// </summary>
    [HttpGet("setup/offense")]
    public IActionResult GetOffensiveSetup()
    {
        return GetTableData("PSOF");
    }

    /// <summary>
    /// Gets defensive play setup data from the PSDE table.
    /// </summary>
    [HttpGet("setup/defense")]
    public IActionResult GetDefensiveSetup()
    {
        return GetTableData("PSDE");
    }

    /// <summary>
    /// Gets ARTL (Art/Route) data for play diagram rendering.
    /// ARTL contains bezier control points (ax01-ax05, ay01-ay05) for drawing routes.
    /// </summary>
    [HttpGet("artl")]
    public IActionResult GetArtlData()
    {
        return GetTableData("ARTL");
    }

    /// <summary>
    /// Gets formation data from the PBFM table.
    /// </summary>
    [HttpGet("formations")]
    public IActionResult GetFormations()
    {
        return GetTableData("PBFM");
    }

    /// <summary>
    /// Gets play definitions from the PLYL table.
    /// </summary>
    [HttpGet("plays")]
    public IActionResult GetPlays()
    {
        return GetTableData("PLYL");
    }

    /// <summary>
    /// Gets data from any playbook-related table by name.
    /// </summary>
    [HttpGet("table/{tableName}")]
    public IActionResult GetPlaybookTable(string tableName)
    {
        // Validate table name is a known playbook table
        if (!PlaybookTableNames.Contains(tableName, StringComparer.OrdinalIgnoreCase))
        {
            return BadRequest(new
            {
                error = $"'{tableName}' is not a recognized playbook table",
                validTables = PlaybookTableNames
            });
        }

        return GetTableData(tableName.ToUpperInvariant());
    }

    // ===== Playbook Entry Management Endpoints =====

    /// <summary>
    /// Gets metadata for all 79 GAMEDATA.dat entries.
    /// </summary>
    [HttpGet("entries")]
    public IActionResult GetAllEntries()
    {
        if (!_playbookService.IsAvailable)
        {
            return NotFound(new { error = "GAMEDATA.dat not found" });
        }

        var entries = _playbookService.GetAllEntryInfo();
        return Ok(new
        {
            count = entries.Count,
            entries = entries
        });
    }

    /// <summary>
    /// Exports a playbook entry as a downloadable .db file.
    /// </summary>
    [HttpGet("entry/{index:int}/export")]
    public IActionResult ExportEntry(int index)
    {
        var data = _playbookService.ExportPlaybookEntry(index);
        if (data == null)
        {
            return NotFound(new { error = $"Entry {index} not found" });
        }

        var playbooks = _playbookService.GetAvailablePlaybooks();
        var info = playbooks.FirstOrDefault(p => p.EntryIndex == index);
        var filename = info != null ? $"{info.Name}_{info.Type}.db" : $"entry_{index}.db";

        return File(data, "application/octet-stream", filename);
    }

    /// <summary>
    /// Imports a .db file to replace a playbook entry.
    /// </summary>
    [HttpPost("entry/{index:int}/import")]
    public async Task<IActionResult> ImportEntry(int index, IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(new { error = "No file provided" });
        }

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var data = ms.ToArray();

        var result = _playbookService.ImportPlaybookEntry(index, data);
        if (!result.Success)
        {
            return BadRequest(new { error = result.Error });
        }

        return Ok(result);
    }

    /// <summary>
    /// Copies a playbook entry to another slot.
    /// </summary>
    [HttpPost("entry/copy")]
    public IActionResult CopyEntry([FromBody] CopyEntryRequest request)
    {
        var result = _playbookService.CopyPlaybookEntry(request.SourceIndex, request.TargetIndex);
        if (!result.Success)
        {
            return BadRequest(new { error = result.Error });
        }

        return Ok(result);
    }

    /// <summary>
    /// Resets a playbook entry to its original state.
    /// </summary>
    [HttpPost("entry/{index:int}/reset")]
    public IActionResult ResetEntry(int index)
    {
        var result = _playbookService.ResetPlaybookEntry(index);
        if (!result.Success)
        {
            return BadRequest(new { error = result.Error });
        }

        return Ok(result);
    }

    // ===== Formation Management Endpoints =====

    /// <summary>
    /// Gets all formations in a playbook entry.
    /// </summary>
    [HttpGet("entry/{index:int}/formations")]
    public IActionResult GetFormations(int index)
    {
        if (!_playbookService.IsAvailable)
        {
            return NotFound(new { error = "GAMEDATA.dat not found" });
        }

        var formations = _playbookService.GetFormations(index);
        return Ok(new
        {
            entryIndex = index,
            count = formations.Count,
            formations = formations
        });
    }

    /// <summary>
    /// Duplicates a formation within a playbook entry.
    /// </summary>
    [HttpPost("entry/{index:int}/formations/duplicate")]
    public IActionResult DuplicateFormation(int index, [FromBody] DuplicateFormationRequestDto request)
    {
        var result = _playbookService.DuplicateFormation(index, request.SourceFormationId, request.NewName);
        if (!result.Success)
        {
            return BadRequest(new { error = result.Error });
        }

        return Ok(result);
    }

    /// <summary>
    /// Updates positions for a formation.
    /// </summary>
    /// <summary>Formation families with their sets (PBST -> SETL) and slot positions.</summary>
    [HttpGet("entry/{index:int}/formation-sets")]
    public IActionResult GetFormationSets(int index) => Ok(new { families = _playbookService.GetFormationSets(index) });

    /// <summary>Moves players in one formation set (SETL); rejects moves that leave the field.</summary>
    [HttpPut("entry/{index:int}/sets/{setlId:int}/positions")]
    public IActionResult UpdateSetPositions(int index, int setlId, [FromBody] UpdatePositionsRequestDto request)
    {
        var positions = request.Positions.Select(p => new SlotPositionUpdate { Slot = p.Slot, X = p.X, Y = p.Y }).ToList();
        var result = _playbookService.UpdateSetPositions(index, setlId, positions);
        if (!result.Success) return BadRequest(new { error = result.Error });
        return Ok(result);
    }

    [HttpPut("entry/{index:int}/formations/{formationId:int}/positions")]
    public IActionResult UpdateFormationPositions(int index, int formationId, [FromBody] UpdatePositionsRequestDto request)
    {
        var positions = request.Positions.Select(p => new SlotPositionUpdate
        {
            Slot = p.Slot,
            X = p.X,
            Y = p.Y
        }).ToList();

        var result = _playbookService.UpdateFormationPositions(index, formationId, positions);
        if (!result.Success)
        {
            return BadRequest(new { error = result.Error });
        }

        return Ok(result);
    }

    /// <summary>
    /// Reassigns plays to a different formation.
    /// </summary>
    [HttpPost("entry/{index:int}/plays/reassign")]
    public IActionResult ReassignPlays(int index, [FromBody] ReassignPlaysRequestDto request)
    {
        var result = _playbookService.ReassignPlaysToFormation(index, request.PlayIds, request.NewFormationId);
        if (!result.Success)
        {
            return BadRequest(new { error = result.Error });
        }

        return Ok(result);
    }

    // ===== Playground Management Endpoints =====

    /// <summary>
    /// Gets information about all files in the playground directory.
    /// </summary>
    [HttpGet("playground/files")]
    public IActionResult GetPlaygroundFiles()
    {
        var files = _playbookService.GetPlaygroundFiles();
        var totalSize = files.Sum(f => f.Size);

        return Ok(new
        {
            count = files.Count,
            totalSizeBytes = totalSize,
            totalSizeFormatted = FormatSize(totalSize),
            files = files.Select(f => new
            {
                f.FileName,
                f.Size,
                sizeFormatted = FormatSize(f.Size),
                f.LastModified,
                f.IsCurrentSession
            })
        });
    }

    /// <summary>
    /// Cleans up unused playground files.
    /// </summary>
    [HttpPost("playground/cleanup")]
    public IActionResult CleanupPlayground([FromQuery] bool keepRecent = true, [FromQuery] int keepCount = 3)
    {
        var result = _playbookService.CleanupPlayground(keepRecent, keepCount);

        return Ok(new
        {
            deleted = result.DeletedFiles,
            kept = result.KeptFiles,
            freedBytes = result.FreedBytes,
            freedFormatted = FormatSize(result.FreedBytes)
        });
    }

    // ===== TERF Analysis Endpoints =====

    /// <summary>
    /// Analyzes a TERF archive file and returns detailed content information.
    /// </summary>
    /// <param name="path">The path to the .dat file to analyze.</param>
    [HttpGet("analyze")]
    public IActionResult AnalyzeFile([FromQuery] string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return BadRequest(new { error = "Path parameter is required" });
        }

        if (!System.IO.File.Exists(path))
        {
            return NotFound(new { error = $"File not found: {path}" });
        }

        try
        {
            var result = PlaybookService.AnalyzeTerfFile(path);
            return Ok(result);
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Analyzes all .dat files in the samples directory and returns batch results.
    /// </summary>
    [HttpGet("analyze/samples")]
    public IActionResult AnalyzeAllSamples()
    {
        var samplesDir = System.IO.Path.Combine(_env.ContentRootPath, "samples");
        if (!System.IO.Directory.Exists(samplesDir))
        {
            return NotFound(new { error = $"Samples directory not found: {samplesDir}" });
        }

        try
        {
            var results = new List<TerfAnalysisResult>();
            var files = System.IO.Directory.GetFiles(samplesDir, "*.dat*")
                .OrderBy(f => f)
                .ToList();

            foreach (var file in files)
            {
                try
                {
                    results.Add(PlaybookService.AnalyzeTerfFile(file));
                }
                catch (Exception ex)
                {
                    // Add a partial result with error info
                    results.Add(new TerfAnalysisResult
                    {
                        FilePath = file,
                        FileName = System.IO.Path.GetFileName(file),
                        FileSize = new System.IO.FileInfo(file).Length,
                        EntryCount = 0,
                        Entries = [new EntryAnalysis
                        {
                            Index = -1,
                            Size = 0,
                            ContentType = "Error",
                            FirstBytes = ex.Message,
                            IsCompressed = false
                        }]
                    });
                }
            }

            // Compute summary
            var totalFiles = results.Count;
            var totalEntries = results.Sum(r => r.EntryCount);
            var totalSize = results.Sum(r => r.FileSize);
            var totalTdb = results.Sum(r => r.TdbCount);
            var totalMmap = results.Sum(r => r.MmapCount);
            var totalTerf = results.Sum(r => r.TerfCount);
            var totalEmpty = results.Sum(r => r.EmptyCount);
            var totalUnknown = results.Sum(r => r.UnknownCount);
            var totalCompressed = results.Sum(r => r.CompressedCount);

            return Ok(new
            {
                samplesDirectory = samplesDir,
                fileCount = totalFiles,
                totalEntries,
                totalSizeBytes = totalSize,
                totalSizeFormatted = FormatSize(totalSize),
                summary = new
                {
                    tdbEntries = totalTdb,
                    mmapEntries = totalMmap,
                    terfEntries = totalTerf,
                    emptyEntries = totalEmpty,
                    unknownEntries = totalUnknown,
                    compressedEntries = totalCompressed
                },
                files = results
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes}B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1}KB";
        return $"{bytes / (1024.0 * 1024.0):F2}MB";
    }

    /// <summary>
    /// Helper method to retrieve table data with consistent error handling.
    /// Checks PlaybookFileService first, then MaddenService.
    /// </summary>
    private IActionResult GetTableData(string tableName)
    {
        if (!_playbookFileService.IsOpen && !_maddenService.IsOpen)
            return BadRequest("No file open");

        try
        {
            TableDataResponse result;
            if (_playbookFileService.IsOpen)
            {
                result = _playbookFileService.Execute(api =>
                {
                    try
                    {
                        var records = api.GetTableRecords(tableName);
                        return new TableDataResponse
                        {
                            Success = true,
                            TableName = tableName,
                            RecordCount = records.Count,
                            Records = records
                        };
                    }
                    catch (InvalidOperationException)
                    {
                        return new TableDataResponse
                        {
                            Success = false,
                            TableName = tableName,
                            RecordCount = 0,
                            Records = []
                        };
                    }
                });
            }
            else
            {
                result = _maddenService.Execute(api =>
                {
                    try
                    {
                        var records = api.GetTableRecords(tableName);
                        return new TableDataResponse
                        {
                            Success = true,
                            TableName = tableName,
                            RecordCount = records.Count,
                            Records = records
                        };
                    }
                    catch (InvalidOperationException)
                    {
                        return new TableDataResponse
                        {
                            Success = false,
                            TableName = tableName,
                            RecordCount = 0,
                            Records = []
                        };
                    }
                });
            }

            if (!result.Success)
            {
                return NotFound(new { error = $"{tableName} table not found in current file" });
            }

            return Ok(new
            {
                tableName = result.TableName,
                recordCount = result.RecordCount,
                records = result.Records
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error getting {tableName} table: {ex}");
            return StatusCode(500, ex.Message);
        }
    }
}

/// <summary>
/// Information about a playbook-related table.
/// </summary>
public record PlaybookTableInfo
{
    public string Name { get; init; } = "";
    public int RecordCount { get; init; }
    public int FieldCount { get; init; }
}

/// <summary>
/// Internal response type for table data retrieval.
/// </summary>
internal record TableDataResponse
{
    public bool Success { get; init; }
    public string TableName { get; init; } = "";
    public int RecordCount { get; init; }
    public List<Dictionary<string, object>> Records { get; init; } = [];
}

/// <summary>
/// Request to update routes in a playbook.
/// </summary>
public record UpdateRoutesRequest
{
    public int EntryIndex { get; init; }
    public List<RouteChangeDto> Changes { get; init; } = [];
    /// <summary>
    /// When true, only modifies ARTL (visual route diagram) and leaves PSAL (execution behavior) untouched.
    /// Essential for run plays where PSAL contains handoff/motion codes that must be preserved.
    /// </summary>
    public bool ArtlOnly { get; init; }
}

/// <summary>
/// A single route change.
/// </summary>
public record RouteChangeDto
{
    public int PlayId { get; init; }
    public int SlotIndex { get; init; }
    public List<RoutePointDto>? RoutePoints { get; init; }
}

/// <summary>
/// A route point for updating ARTL data.
/// </summary>
public record RoutePointDto
{
    public int XOffset { get; init; }
    public int YOffset { get; init; }
    public int Command { get; init; }
    public int ControlU { get; init; }
    public int ControlV { get; init; }
    public int ControlType { get; init; }
    public int CurveType { get; init; }
    public int LookType { get; init; }
}

/// <summary>
/// Request to set a custom GAMEDATA.dat path.
/// </summary>
public record SetPathRequest
{
    public string? Path { get; init; }
}

/// <summary>
/// Request to copy a playbook entry to another slot.
/// </summary>
public record CopyEntryRequest
{
    public int SourceIndex { get; init; }
    public int TargetIndex { get; init; }
}

/// <summary>
/// Request to duplicate a formation.
/// </summary>
public record DuplicateFormationRequestDto
{
    public int SourceFormationId { get; init; }
    public string NewName { get; init; } = "";
}

/// <summary>
/// Request to update formation positions.
/// </summary>
public record UpdatePositionsRequestDto
{
    public List<PositionUpdateDto> Positions { get; init; } = [];
}

/// <summary>
/// A single position update.
/// </summary>
public record PositionUpdateDto
{
    public int Slot { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
}

/// <summary>
/// Request to reassign plays to a different formation.
/// </summary>
public record ReassignPlaysRequestDto
{
    public List<int> PlayIds { get; init; } = [];
    public int NewFormationId { get; init; }
}

/// <summary>
/// Request to update play fields.
/// </summary>
public record UpdatePlayFieldsRequest
{
    public int EntryIndex { get; init; }
    public List<PlayFieldChangeDto> Changes { get; init; } = [];
}

/// <summary>
/// A single play field change.
/// </summary>
public record PlayFieldChangeDto
{
    public int PlayId { get; init; }
    public string? Name { get; init; }
    public int? PlayType { get; init; }
}

/// <summary>
/// Request to update formation fields.
/// </summary>
public record UpdateFormationFieldsRequest
{
    public int EntryIndex { get; init; }
    public List<FormationFieldChangeDto> Changes { get; init; } = [];
}

/// <summary>
/// A single formation field change.
/// </summary>
public record FormationFieldChangeDto
{
    public int FormationId { get; init; }
    public string? Name { get; init; }
}

public record InstallRequest(string? TargetPath);
