using Microsoft.AspNetCore.Mvc;
using Madden08.API;
using Madden08.API.IO;
using Madden08.Server.Services;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/analysis")]
public class FileAnalysisController : ControllerBase
{
    private readonly PlaybookService _playbookService;
    private readonly string _samplesDir;
    private readonly string _playgroundDir;
    private readonly string _origPcDataDir;

    // Art files that should open in Art Explorer
    private static readonly HashSet<string> ArtFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "UIS_LIB_TEAM_LOGOS.dat", "UIS_LIB_LOGO_SLIVERS.dat", "UIS_LIB_TEAM_FONTS.dat",
        "UIS_LIB_FE_BACKGROUNDS.dat", "UIS_LIB_PLAYER_PORT.dat", "UNIFORMS.dat",
        "FIELDART.dat", "STADIUMS.dat"
    };

    public FileAnalysisController(PlaybookService playbookService, IWebHostEnvironment env)
    {
        _playbookService = playbookService;
        _samplesDir = Path.Combine(env.ContentRootPath, "samples");
        _playgroundDir = Path.Combine(env.ContentRootPath, "playground");

        var projectRoot = Path.GetFullPath(Path.Combine(env.ContentRootPath, "..", "..", ".."));
        _origPcDataDir = Path.Combine(projectRoot, "orig", "pc", "data0");

        if (!Directory.Exists(_playgroundDir))
            Directory.CreateDirectory(_playgroundDir);
    }

    /// <summary>
    /// Analyze a file and return detailed information about its contents.
    /// Creates a playground copy for safe manipulation.
    /// </summary>
    [HttpPost("analyze")]
    public IActionResult Analyze([FromBody] AnalyzeRequest request)
    {
        if (string.IsNullOrEmpty(request.Path))
            return BadRequest(new { error = "File path is required" });

        if (!System.IO.File.Exists(request.Path))
            return NotFound(new { error = $"File not found: {request.Path}" });

        try
        {
            var fileInfo = new FileInfo(request.Path);
            var ext = fileInfo.Extension.ToLowerInvariant();
            var nameWithoutExt = Path.GetFileNameWithoutExtension(fileInfo.Name);

            // Create playground copy
            var playgroundPath = Path.Combine(_playgroundDir, $"{nameWithoutExt}_playground{ext}");
            System.IO.File.Copy(request.Path, playgroundPath, true);
            System.IO.File.SetLastWriteTimeUtc(playgroundPath, DateTime.UtcNow);

            var result = new FileAnalysisResult
            {
                FileName = fileInfo.Name,
                FileSize = fileInfo.Length,
                FileSizeFormatted = FormatFileSize(fileInfo.Length),
                PlaygroundPath = playgroundPath,
                OriginalPath = request.Path,
            };

            // Detect and analyze by type
            if (ext is ".ros" or ".fra")
            {
                AnalyzeRosterFranchise(result, playgroundPath, ext);
            }
            else if (ext == ".db")
            {
                AnalyzePlaybookDb(result, playgroundPath);
            }
            else if (ext == ".dat")
            {
                AnalyzeTerfArchive(result, playgroundPath, fileInfo.Name);
            }
            else
            {
                result.FileType = "unknown";
                result.Limitations.Add("Unknown file type - no analysis available");
            }

            // Generate navigation links
            result.NavigationLinks = GenerateNavigationLinks(result);

            return Ok(result);
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    private void AnalyzeRosterFranchise(FileAnalysisResult result, string playgroundPath, string ext)
    {
        result.FileType = ext == ".ros" ? "roster" : "franchise";
        result.IsWritable = true;

        try
        {
            using var api = MaddenAPI.Open(playgroundPath);
            var tables = api.GetTables();
            var tableNames = tables.Select(t => t.Name.ToUpperInvariant()).ToHashSet();

            var tdb = new TdbAnalysis
            {
                TableCount = tables.Count,
            };

            int totalRecords = 0;
            foreach (var table in tables)
            {
                totalRecords += table.RecordCount;
                var fields = api.GetFieldSchemas(table.Name);
                tdb.Tables.Add(new TableAnalysis
                {
                    Name = table.Name,
                    RecordCount = table.RecordCount,
                    FieldCount = table.FieldCount,
                    Fields = fields.Select(f => new FieldAnalysis
                    {
                        Name = f.Name,
                        Type = f.FieldType,
                        BitWidth = f.Size
                    }).ToList()
                });
            }
            tdb.TotalRecords = totalRecords;

            // Detect content specifics
            if (tableNames.Contains("PLAY"))
            {
                var playerCount = tables.FirstOrDefault(t => t.Name.Equals("PLAY", StringComparison.OrdinalIgnoreCase))?.RecordCount ?? 0;
                tdb.IsPlaybook = false;
                result.Summary = $"{playerCount} players, {tables.Count} tables, {totalRecords} total records";
            }
            else
            {
                result.Summary = $"{tables.Count} tables, {totalRecords} total records";
            }

            result.Tdb = tdb;

            result.Limitations.Add("Cannot add or delete records (TDB API limitation)");
            result.Limitations.Add("Field values constrained by bit widths");
            if (ext == ".ros")
                result.Limitations.Add("Roster files may lack some franchise-specific fields");
        }
        catch (Exception ex)
        {
            result.FileType = "unknown";
            result.Summary = $"Error analyzing: {ex.Message}";
        }
    }

    private void AnalyzePlaybookDb(FileAnalysisResult result, string playgroundPath)
    {
        result.FileType = "playbook";
        result.IsWritable = true;

        try
        {
            using var api = MaddenAPI.Open(playgroundPath);
            var tables = api.GetTables();
            var tableNames = tables.Select(t => t.Name.ToUpperInvariant()).ToHashSet();

            // Verify it's actually a playbook (has PLYL/ARTL)
            if (!tableNames.Contains("PLYL") || !tableNames.Contains("ARTL"))
            {
                // It's a generic TDB file that happens to have .db extension
                result.FileType = "database";
                AnalyzeGenericTdb(result, api, tables);
                return;
            }

            var tdb = new TdbAnalysis
            {
                TableCount = tables.Count,
                IsPlaybook = true,
            };

            int totalRecords = 0;
            foreach (var table in tables)
            {
                totalRecords += table.RecordCount;
                var fields = api.GetFieldSchemas(table.Name);
                tdb.Tables.Add(new TableAnalysis
                {
                    Name = table.Name,
                    RecordCount = table.RecordCount,
                    FieldCount = table.FieldCount,
                    Fields = fields.Select(f => new FieldAnalysis
                    {
                        Name = f.Name,
                        Type = f.FieldType,
                        BitWidth = f.Size
                    }).ToList()
                });
            }
            tdb.TotalRecords = totalRecords;

            // Classify O/D by checking PLCM and PLRD record counts
            var plcmCount = tables.FirstOrDefault(t => t.Name.Equals("PLCM", StringComparison.OrdinalIgnoreCase))?.RecordCount ?? 0;
            var plrdCount = tables.FirstOrDefault(t => t.Name.Equals("PLRD", StringComparison.OrdinalIgnoreCase))?.RecordCount ?? 0;
            tdb.PlaybookType = (plcmCount > 0 || plrdCount > 0) ? "Offensive" : "Defensive";

            // Get play count
            var plylCount = tables.FirstOrDefault(t => t.Name.Equals("PLYL", StringComparison.OrdinalIgnoreCase))?.RecordCount ?? 0;
            tdb.PlayCount = plylCount;

            // Get formation info
            try
            {
                var formations = api.GetTableRecords("PBFM");
                tdb.FormationCount = formations.Count;
                tdb.FormationNames = formations
                    .Select(f => f.GetValueOrDefault("name", f.GetValueOrDefault("NAME", ""))?.ToString() ?? "")
                    .Where(n => !string.IsNullOrEmpty(n))
                    .ToList();
            }
            catch { /* PBFM table may not exist */ }

            result.Tdb = tdb;
            result.Summary = $"{tdb.PlaybookType} playbook: {plylCount} plays, {tdb.FormationCount} formations, {tables.Count} tables";

            result.Limitations.Add("Cannot add or delete records (TDB API limitation)");
            result.Limitations.Add("Cannot add or delete plays/formations");
            result.Limitations.Add("Field values constrained by bit widths");
            if (tdb.PlaybookType == "Offensive")
            {
                result.Limitations.Add("FORM.FTYP must be 1, 2, or 3 for offensive playbooks");
            }
            else
            {
                result.Limitations.Add("FORM.FTYP must be 11, 12, or 13 for defensive playbooks");
                result.Limitations.Add("PLCM and PLRD tables must have 0 records");
            }
        }
        catch (Exception ex)
        {
            result.FileType = "unknown";
            result.Summary = $"Error analyzing: {ex.Message}";
        }
    }

    private void AnalyzeGenericTdb(FileAnalysisResult result, MaddenAPI api, List<Madden08.API.Domain.TableExplorer.TableSchema> tables)
    {
        var tdb = new TdbAnalysis { TableCount = tables.Count };
        int totalRecords = 0;

        foreach (var table in tables)
        {
            totalRecords += table.RecordCount;
            var fields = api.GetFieldSchemas(table.Name);
            tdb.Tables.Add(new TableAnalysis
            {
                Name = table.Name,
                RecordCount = table.RecordCount,
                FieldCount = table.FieldCount,
                Fields = fields.Select(f => new FieldAnalysis
                {
                    Name = f.Name,
                    Type = f.FieldType,
                    BitWidth = f.Size
                }).ToList()
            });
        }
        tdb.TotalRecords = totalRecords;
        result.Tdb = tdb;
        result.IsWritable = true;
        result.Summary = $"TDB database: {tables.Count} tables, {totalRecords} total records";
        result.Limitations.Add("Cannot add or delete records (TDB API limitation)");
    }

    private void AnalyzeTerfArchive(FileAnalysisResult result, string playgroundPath, string originalFileName)
    {
        result.FileType = ArtFileNames.Contains(originalFileName) ? "art-archive" : "terf";
        result.IsWritable = false; // TERF writing is partial/risky

        try
        {
            var terfAnalysis = PlaybookService.AnalyzeTerfFile(playgroundPath);

            var terf = new TerfAnalysis
            {
                EntryCount = terfAnalysis.EntryCount,
                TdbCount = terfAnalysis.TdbCount,
                MmapCount = terfAnalysis.MmapCount,
                EmptyCount = terfAnalysis.EmptyCount,
                UnknownCount = terfAnalysis.UnknownCount,
                CompressedCount = terfAnalysis.CompressedCount,
            };

            foreach (var entry in terfAnalysis.Entries)
            {
                terf.Entries.Add(new TerfEntryAnalysis
                {
                    Index = entry.Index,
                    Size = entry.Size,
                    SizeFormatted = FormatFileSize(entry.Size),
                    ContentType = entry.ContentType,
                    IsCompressed = entry.IsCompressed,
                    FirstBytes = entry.FirstBytes,
                });
            }

            result.Terf = terf;
            result.Summary = $"TERF archive: {terfAnalysis.EntryCount} entries ({terfAnalysis.TdbCount} TDB, {terfAnalysis.MmapCount} MMAP, {terfAnalysis.EmptyCount} empty)";

            if (result.FileType == "art-archive")
            {
                result.IsWritable = true; // Art files support image replacement
                result.Limitations.Add("Image replacement supported (MMAP/DDS formats)");
            }
            else
            {
                result.Limitations.Add("Individual TDB entry modification supported via extract-edit-repack");
                result.Limitations.Add("Wholesale rewrite is risky (RefPack compressor may differ from original)");
                result.Limitations.Add("Cannot add or remove entries (TERF header would need modification)");
                result.Limitations.Add("MMAP texture entries are read-only in playbook archives");
            }
        }
        catch (Exception ex)
        {
            result.FileType = "unknown";
            result.Summary = $"Error analyzing TERF: {ex.Message}";
        }
    }

    private List<NavigationLink> GenerateNavigationLinks(FileAnalysisResult result)
    {
        var links = new List<NavigationLink>();

        switch (result.FileType)
        {
            case "roster":
            case "franchise":
                links.Add(new NavigationLink
                {
                    Label = "Table Explorer",
                    Route = "/explorer",
                    Description = "Browse and edit all tables and fields",
                    LoadAction = "loadRoster"
                });
                links.Add(new NavigationLink
                {
                    Label = "Players",
                    Route = "/",
                    Description = "View and edit player attributes",
                    LoadAction = "loadRoster"
                });
                links.Add(new NavigationLink
                {
                    Label = "Teams",
                    Route = "/teams",
                    Description = "Browse team rosters and settings",
                    LoadAction = "loadRoster"
                });
                break;

            case "playbook":
                links.Add(new NavigationLink
                {
                    Label = "Table Explorer",
                    Route = "/explorer",
                    Description = "Browse all 19 playbook tables with raw field data",
                    LoadAction = "loadPlaybook"
                });
                links.Add(new NavigationLink
                {
                    Label = "Playbook Browser",
                    Route = "/playbook",
                    Description = "Visual play/formation browser with route diagrams",
                    LoadAction = "loadPlaybook"
                });
                break;

            case "database":
                links.Add(new NavigationLink
                {
                    Label = "Table Explorer",
                    Route = "/explorer",
                    Description = "Browse and edit all tables and fields",
                    LoadAction = "loadPlaybook"
                });
                break;

            case "terf":
                links.Add(new NavigationLink
                {
                    Label = "TERF Explorer",
                    Route = "/terf",
                    Description = "Browse archive entries, export/import TDB playbooks",
                    LoadAction = "loadTerf"
                });
                links.Add(new NavigationLink
                {
                    Label = "Table Editor",
                    Route = "/terf",
                    Description = "Edit individual TDB entries within the archive",
                    LoadAction = "loadTerf"
                });
                links.Add(new NavigationLink
                {
                    Label = "Playbook Manager",
                    Route = "/playbook-manager",
                    Description = "Manage team playbooks within GAMEDATA.dat",
                    LoadAction = "loadGameData"
                });
                links.Add(new NavigationLink
                {
                    Label = "Playbook Browser",
                    Route = "/playbook",
                    Description = "Visual play browser for individual team playbooks",
                    LoadAction = "loadGameData"
                });
                if (result.Terf?.MmapCount > 0)
                {
                    links.Add(new NavigationLink
                    {
                        Label = "Art Explorer",
                        Route = "/logos",
                        Description = $"Browse {result.Terf.MmapCount} embedded textures (MMAP format)",
                        LoadAction = "loadArt"
                    });
                }
                break;

            case "art-archive":
                links.Add(new NavigationLink
                {
                    Label = "Art Explorer",
                    Route = "/logos",
                    Description = "Browse and replace team logos and textures",
                    LoadAction = "loadArt"
                });
                links.Add(new NavigationLink
                {
                    Label = "TERF Explorer",
                    Route = "/terf",
                    Description = "Browse raw archive entries",
                    LoadAction = "loadTerf"
                });
                break;
        }

        return links;
    }

    private static string FormatFileSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F2} MB";
    }
}

// === DTOs ===

public record AnalyzeRequest
{
    public string Path { get; init; } = "";
}

public record FileAnalysisResult
{
    public string FileName { get; init; } = "";
    public long FileSize { get; init; }
    public string FileSizeFormatted { get; init; } = "";
    public string FileType { get; set; } = "unknown";
    public string PlaygroundPath { get; init; } = "";
    public string OriginalPath { get; init; } = "";
    public bool IsWritable { get; set; }
    public string Summary { get; set; } = "";
    public List<string> Limitations { get; init; } = [];

    public TdbAnalysis? Tdb { get; set; }
    public TerfAnalysis? Terf { get; set; }
    public List<NavigationLink> NavigationLinks { get; set; } = [];
}

public record TdbAnalysis
{
    public int TableCount { get; init; }
    public int TotalRecords { get; set; }
    public List<TableAnalysis> Tables { get; init; } = [];
    public bool IsPlaybook { get; set; }
    public string? PlaybookType { get; set; }
    public int PlayCount { get; set; }
    public int FormationCount { get; set; }
    public List<string> FormationNames { get; set; } = [];
}

public record TableAnalysis
{
    public string Name { get; init; } = "";
    public int RecordCount { get; init; }
    public int FieldCount { get; init; }
    public List<FieldAnalysis> Fields { get; init; } = [];
}

public record FieldAnalysis
{
    public string Name { get; init; } = "";
    public string Type { get; init; } = "";
    public int BitWidth { get; init; }
}

public record TerfAnalysis
{
    public int EntryCount { get; init; }
    public int TdbCount { get; init; }
    public int MmapCount { get; init; }
    public int EmptyCount { get; init; }
    public int UnknownCount { get; init; }
    public int CompressedCount { get; init; }
    public List<TerfEntryAnalysis> Entries { get; init; } = [];
}

public record TerfEntryAnalysis
{
    public int Index { get; init; }
    public int Size { get; init; }
    public string SizeFormatted { get; init; } = "";
    public string ContentType { get; init; } = "";
    public bool IsCompressed { get; init; }
    public string FirstBytes { get; init; } = "";
}

public record NavigationLink
{
    public string Label { get; init; } = "";
    public string Route { get; init; } = "";
    public string Description { get; init; } = "";
    public string LoadAction { get; init; } = "";
}
