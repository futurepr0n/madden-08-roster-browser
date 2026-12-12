using System.Collections.Concurrent;
using System.Text.Json;
using Madden08.API;
using Madden08.API.IO;

namespace Madden08.Server.Services;

/// <summary>
/// Manages workspace sessions — full directory copies from samples/{source} to playground/{id}.
/// No files are auto-loaded. Each page uses its own file picker.
/// </summary>
public class WorkspaceService
{
    private readonly string _samplesDir;
    private readonly string _playgroundDir;
    private readonly GameSettings _settings;
    private readonly ConcurrentDictionary<string, bool> _cancel = new();
    private readonly MaddenService _maddenService;
    private readonly PlaybookService _playbookService;
    private readonly PlaybookFileService _playbookFileService;
    private readonly PortraitService _portraitService;
    private readonly IWebHostEnvironment _env;

    // Active workspace state
    public string? ActiveWorkspaceId { get; private set; }
    public string? WorkspaceDirectory { get; private set; }
    public string? SourceName { get; private set; }

    public bool HasActiveWorkspace => ActiveWorkspaceId != null && WorkspaceDirectory != null;

    // Copy progress tracking
    private readonly ConcurrentDictionary<string, CopyProgress> _copyProgress = new();

    public WorkspaceService(
        IWebHostEnvironment env,
        MaddenService maddenService,
        PlaybookService playbookService,
        PlaybookFileService playbookFileService,
        PortraitService portraitService,
        GameSettings settings)
    {
        _settings = settings;
        _env = env;
        _maddenService = maddenService;
        _playbookService = playbookService;
        _playbookFileService = playbookFileService;
        _portraitService = portraitService;
        _samplesDir = Path.Combine(env.ContentRootPath, "samples");
        _playgroundDir = Path.Combine(env.ContentRootPath, "playground");

        if (!Directory.Exists(_playgroundDir))
            Directory.CreateDirectory(_playgroundDir);
    }

    /// <summary>
    /// Creates a new workspace: starts async copy of ALL files from source dir.
    /// Returns immediately with workspace ID. Poll GetCopyProgress() for status.
    /// </summary>
    public WorkspaceInfo CreateWorkspace(string source)
    {
        var sourceDir = Path.Combine(_samplesDir, source);
        if (!Directory.Exists(sourceDir))
            throw new DirectoryNotFoundException($"Source directory not found: {source}");
        return Create("folder", sourceDir, null);
    }

    /// <summary>Workspaces live in the configured folder; older ones may still be in the server's playground.</summary>
    public string WorkspacesRoot => _settings.Load().WorkspacesDir;

    public string ResolveDir(string workspaceId)
    {
        if (workspaceId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || workspaceId.Contains(".."))
            throw new ArgumentException("Invalid workspace id.");
        var d = Path.Combine(WorkspacesRoot, workspaceId);
        return Directory.Exists(d) ? d : Path.Combine(_playgroundDir, workspaceId);
    }

    public ModKit.CreatePreview PreviewCreate(string mode, string? path) =>
        ModKit.WorkspaceCreator.Preview(mode, path, _settings.Load());

    /// <summary>
    /// Starts a full-copy workspace (mode game | folder | file). Checks space and the file's slot first, then copies
    /// in the background; poll GetCopyProgress. Failures and cancels delete the partial workspace.
    /// </summary>
    public WorkspaceInfo Create(string mode, string? path, string? slot)
    {
        var folders = _settings.Load();
        var pv = ModKit.WorkspaceCreator.Preview(mode, path, folders);
        if (!pv.Enough)
            throw new IOException($"Not enough free space: this workspace needs {FormatSize(pv.TotalBytes)} plus 1 GB spare; {FormatSize(pv.FreeBytes)} is free.");
        if (mode == "file" && pv.Slot == null && slot == null)
            throw new ArgumentException("choose where this file goes");
        var id = $"{mode}_{DateTime.Now:yyyyMMdd_HHmmss}";
        var dir = Path.Combine(folders.WorkspacesDir, id);
        var progress = new CopyProgress { WorkspaceId = id, TotalFiles = pv.FileCount };
        _copyProgress[id] = progress;
        _ = Task.Run(() =>
        {
            try
            {
                ModKit.WorkspaceCreator.Create(dir, id, mode, path, slot, folders,
                    cancelled: () => _cancel.ContainsKey(id),
                    onFile: (rel, size) => { progress.CurrentFile = rel; progress.CurrentFileSize = size; progress.CopiedFiles++; });
            }
            catch (Exception e) { progress.Error = e.Message; progress.Cancelled = e is OperationCanceledException; }
            finally { progress.Done = true; progress.CurrentFile = ""; _cancel.TryRemove(id, out _); }
        });
        return new WorkspaceInfo
        {
            Id = id, Source = mode, Created = DateTime.Now, Description = pv.Slot ?? mode,
            FileCount = pv.FileCount, TotalSize = pv.TotalBytes, TotalSizeFormatted = FormatSize(pv.TotalBytes), WorkspaceDir = dir
        };
    }

    public void CancelCreate(string workspaceId) => _cancel[workspaceId] = true;

    /// <summary>Moves an older workspace into the workspaces folder and fills what it lacks from the game.</summary>
    public WorkspaceInfo UpgradeLegacy(string workspaceId)
    {
        if (workspaceId == ActiveWorkspaceId) throw new InvalidOperationException("Close this workspace before upgrading it.");
        var dest = ModKit.WorkspaceLegacy.Upgrade(ResolveDir(workspaceId), _settings.Load());
        return ListWorkspaces().First(w => w.WorkspaceDir.Equals(dest, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Gets the copy progress for a workspace being created.
    /// </summary>
    public CopyProgress? GetCopyProgress(string workspaceId)
    {
        _copyProgress.TryGetValue(workspaceId, out var progress);
        return progress;
    }

    /// <summary>
    /// Gives workspaces created before baselines existed one now (flagged as late), and saves the manifest.
    /// </summary>
    internal static void EnsureBaseline(string workspaceDir, WorkspaceManifest manifest)
    {
        if (manifest.SourceHashes.Count > 0) return;
        manifest.SourceHashes = ModKit.WorkspaceBaseline.HashFolder(workspaceDir);
        manifest.BaselineComputedLate = true;
        WriteManifest(workspaceDir, manifest);
    }

    internal static WorkspaceManifest ReadManifest(string workspaceDir) =>
        JsonSerializer.Deserialize<WorkspaceManifest>(File.ReadAllText(Path.Combine(workspaceDir, "workspace.json")))
            ?? throw new InvalidOperationException("Invalid workspace manifest");

    internal static void WriteManifest(string workspaceDir, WorkspaceManifest manifest) =>
        File.WriteAllText(Path.Combine(workspaceDir, "workspace.json"),
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));

    /// <summary>
    /// Activates a workspace. Does NOT auto-load any files.
    /// </summary>
    public WorkspaceInfo ActivateWorkspace(string workspaceId)
    {
        var workspaceDir = ResolveDir(workspaceId);
        var manifestPath = Path.Combine(workspaceDir, "workspace.json");

        if (!File.Exists(manifestPath))
            throw new FileNotFoundException($"Workspace not found: {workspaceId}");

        var json = File.ReadAllText(manifestPath);
        var manifest = JsonSerializer.Deserialize<WorkspaceManifest>(json)
            ?? throw new InvalidOperationException("Invalid workspace manifest");
        EnsureBaseline(workspaceDir, manifest);

        // Set active workspace state (no file loading)
        ActiveWorkspaceId = workspaceId;
        WorkspaceDirectory = workspaceDir;
        SourceName = manifest.Source;

        Console.WriteLine($"[WorkspaceService] Activated workspace: {workspaceId}");

        // Get actual files in the workspace
        var files = Directory.EnumerateFiles(workspaceDir, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(workspaceDir, f))
            .Where(f => !ModKit.WorkspaceCopyRules.IsBookkeeping(f))
            .ToList();

        return new WorkspaceInfo
        {
            Id = workspaceId,
            Source = manifest.Source,
            Created = manifest.Created,
            Description = manifest.Description,
            CopiedFiles = files,
            FileCount = files.Count,
            TotalSize = files.Sum(f => new FileInfo(Path.Combine(workspaceDir, f)).Length),
            TotalSizeFormatted = FormatSize(files.Sum(f => new FileInfo(Path.Combine(workspaceDir, f)).Length)),
            WorkspaceDir = workspaceDir,
            IsActive = true,
            OpenOnStart = manifest.OpenOnStart
        };
    }

    /// <summary>
    /// Lists all existing workspaces.
    /// </summary>
    public List<WorkspaceInfo> ListWorkspaces()
    {
        var result = new List<WorkspaceInfo>();

        var roots = new[] { WorkspacesRoot, _playgroundDir }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in roots.SelectMany(Directory.GetDirectories))
        {
            var manifestPath = Path.Combine(dir, "workspace.json");
            if (!File.Exists(manifestPath))
                continue;

            try
            {
                var json = File.ReadAllText(manifestPath);
                var manifest = JsonSerializer.Deserialize<WorkspaceManifest>(json);
                if (manifest == null) continue;

                var files = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                    .Where(f => !ModKit.WorkspaceCopyRules.IsBookkeeping(Path.GetRelativePath(dir, f)))
                    .ToList();

                var totalSize = files.Sum(f => new FileInfo(f).Length);

                result.Add(new WorkspaceInfo
                {
                    Id = manifest.Id,
                    Source = manifest.Source,
                    Created = manifest.Created,
                    Description = manifest.Description,
                    CopiedFiles = files.Select(f => Path.GetRelativePath(dir, f)).ToList(),
                    FileCount = files.Count,
                    TotalSize = totalSize,
                    TotalSizeFormatted = FormatSize(totalSize),
                    WorkspaceDir = dir,
                    IsActive = manifest.Id == ActiveWorkspaceId,
                    Legacy = ModKit.WorkspaceLegacy.IsLegacy(manifest)
                });
            }
            catch
            {
                // Skip malformed manifests
            }
        }

        return result.OrderByDescending(w => w.Created).ToList();
    }

    /// <summary>
    /// Deactivates the current workspace: closes all open files across all services,
    /// clears workspace state. Does NOT delete the workspace directory.
    /// </summary>
    public void DeactivateWorkspace()
    {
        // Close roster/franchise file
        if (_maddenService.IsOpen)
        {
            try { _maddenService.Close(); }
            catch (Exception ex) { Console.WriteLine($"[WorkspaceService] Error closing roster: {ex.Message}"); }
        }

        // Close standalone playbook .db file
        if (_playbookFileService.IsOpen)
        {
            try { _playbookFileService.Close(); }
            catch (Exception ex) { Console.WriteLine($"[WorkspaceService] Error closing playbook file: {ex.Message}"); }
        }

        // Clear GAMEDATA.dat path and cache
        _playbookService.ClearCache();

        // Unload portraits
        _portraitService.Unload();

        // Clear workspace state
        var previousId = ActiveWorkspaceId;
        ActiveWorkspaceId = null;
        WorkspaceDirectory = null;
        SourceName = null;

        Console.WriteLine($"[WorkspaceService] Deactivated workspace: {previousId}");
    }

    /// <summary>
    /// Deletes a workspace directory.
    /// </summary>
    public void DeleteWorkspace(string workspaceId)
    {
        if (workspaceId == ActiveWorkspaceId)
        {
            // Close any open files first
            if (_maddenService.IsOpen)
                _maddenService.Close();

            ActiveWorkspaceId = null;
            WorkspaceDirectory = null;
            SourceName = null;
        }

        var workspaceDir = ResolveDir(workspaceId);
        if (Directory.Exists(workspaceDir))
        {
            Directory.Delete(workspaceDir, true);
            Console.WriteLine($"[WorkspaceService] Deleted workspace: {workspaceId}");
        }

        // Clean up progress tracker
        _copyProgress.TryRemove(workspaceId, out _);
    }

    /// <summary>
    /// Gets the currently active workspace info.
    /// </summary>
    public WorkspaceInfo? GetActiveWorkspace()
    {
        if (!HasActiveWorkspace) return null;

        var manifestPath = Path.Combine(WorkspaceDirectory!, "workspace.json");
        if (!File.Exists(manifestPath)) return null;

        var json = File.ReadAllText(manifestPath);
        var manifest = JsonSerializer.Deserialize<WorkspaceManifest>(json);
        if (manifest == null) return null;

        var files = Directory.GetFiles(WorkspaceDirectory!)
            .Where(f => !Path.GetFileName(f).Equals("workspace.json", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var totalSize = files.Sum(f => new FileInfo(f).Length);

        return new WorkspaceInfo
        {
            Id = manifest.Id,
            Source = manifest.Source,
            Created = manifest.Created,
            Description = manifest.Description,
            CopiedFiles = files.Select(f => Path.GetFileName(f)).ToList(),
            FileCount = files.Count,
            TotalSize = totalSize,
            TotalSizeFormatted = FormatSize(totalSize),
            WorkspaceDir = WorkspaceDirectory!,
            IsActive = true
        };
    }

    /// <summary>
    /// Gets files in the active workspace, optionally filtered by type.
    /// </summary>
    public List<WorkspaceFileInfo> GetPlaygroundFiles(string? filter = null)
    {
        if (WorkspaceDirectory == null)
            return [];

        var result = new List<WorkspaceFileInfo>();

        // Get files from workspace dir
        foreach (var filePath in Directory.EnumerateFiles(WorkspaceDirectory, "*", SearchOption.AllDirectories))
        {
            var fileName = Path.GetRelativePath(WorkspaceDirectory, filePath);   // e.g. Rosters\x.ros
            if (ModKit.WorkspaceCopyRules.IsBookkeeping(fileName))
                continue;

            var fileType = ClassifyFile(Path.GetFileName(fileName));
            result.Add(new WorkspaceFileInfo
            {
                FileName = fileName,
                FileType = fileType,
                Size = new FileInfo(filePath).Length,
                SizeFormatted = FormatSize(new FileInfo(filePath).Length),
                FullPath = filePath,
                DisplayLabel = GetDisplayLabel(fileName, fileType)
            });
        }

        // Also include extracted files
        var extractedDir = Path.Combine(WorkspaceDirectory, "_extracted");
        if (Directory.Exists(extractedDir))
        {
            foreach (var filePath in Directory.GetFiles(extractedDir))
            {
                var fileName = Path.GetFileName(filePath);
                var ext = Path.GetExtension(fileName).ToLowerInvariant();
                var fileType = ext == ".ros" || ext == ".fra" ? "roster" : "database";

                result.Add(new WorkspaceFileInfo
                {
                    FileName = $"_extracted/{fileName}",
                    FileType = fileType,
                    Size = new FileInfo(filePath).Length,
                    SizeFormatted = FormatSize(new FileInfo(filePath).Length),
                    FullPath = filePath,
                    DisplayLabel = GetDisplayLabel(fileName, fileType)
                });
            }
        }

        // Apply filter
        if (!string.IsNullOrEmpty(filter) && filter != "all")
        {
            result = result.Where(f => MatchesFilter(f.FileType, filter)).ToList();
        }

        return result.OrderBy(f => f.FileName).ToList();
    }

    /// <summary>
    /// Opens a specific playground file in the appropriate service.
    /// </summary>
    public OpenFileResult OpenFile(string fileName, string action)
    {
        if (WorkspaceDirectory == null)
            throw new InvalidOperationException("No active workspace");

        // Resolve file path
        string filePath;
        if (fileName.StartsWith("_extracted/"))
        {
            filePath = Path.Combine(WorkspaceDirectory, "_extracted", fileName.Substring("_extracted/".Length));
        }
        else
        {
            filePath = Path.Combine(WorkspaceDirectory, fileName);
        }

        if (!File.Exists(filePath))
            throw new FileNotFoundException($"File not found in workspace: {fileName}");

        switch (action)
        {
            case "roster":
                return OpenAsRoster(filePath, fileName);

            case "playbook":
                return OpenAsPlaybook(filePath, fileName);

            case "terf":
                return OpenAsTerf(filePath, fileName);

            case "portraits":
                return OpenAsPortraits(filePath, fileName);

            default:
                throw new ArgumentException($"Unknown action: {action}");
        }
    }

    private OpenFileResult OpenAsRoster(string filePath, string fileName)
    {
        // If it's DB_TEMPLATES.dat, extract entry 5 first
        if (fileName.Equals("DB_TEMPLATES.dat", StringComparison.OrdinalIgnoreCase))
        {
            var extractedDir = Path.Combine(WorkspaceDirectory!, "_extracted");
            if (!Directory.Exists(extractedDir))
                Directory.CreateDirectory(extractedDir);

            var rosterPath = Path.Combine(extractedDir, "roster_entry5.ros");

            // Only re-extract if needed
            if (!File.Exists(rosterPath) ||
                File.GetLastWriteTime(filePath) > File.GetLastWriteTime(rosterPath))
            {
                var entry = TerfReader.ReadEntry(filePath, 5);
                if (entry.Data.Length < 2 || entry.Data[0] != 'D' || entry.Data[1] != 'B')
                    throw new InvalidOperationException("DB_TEMPLATES entry 5 is not valid TDB data");

                File.WriteAllBytes(rosterPath, entry.Data);
                Console.WriteLine($"[WorkspaceService] Extracted roster entry 5: {entry.Data.Length} bytes");
            }

            filePath = rosterPath;
        }

        // Close existing roster if open
        if (_maddenService.IsOpen)
            _maddenService.Close();

        _maddenService.Open(filePath);
        var playerCount = _maddenService.Execute(api => api.Players.Count);

        Console.WriteLine($"[WorkspaceService] Opened roster: {filePath} ({playerCount} players)");

        return new OpenFileResult
        {
            Success = true,
            Path = filePath,
            FileName = fileName,
            Action = "roster",
            PlayerCount = playerCount,
            DisplayName = fileName.Equals("DB_TEMPLATES.dat", StringComparison.OrdinalIgnoreCase)
                ? $"Active Roster ({playerCount} players)"
                : Path.GetFileName(filePath)
        };
    }

    private OpenFileResult OpenAsPlaybook(string filePath, string fileName)
    {
        if (fileName.Equals("GAMEDATA.dat", StringComparison.OrdinalIgnoreCase))
        {
            // Set the GAMEDATA.dat path for PlaybookService
            _playbookService.SetGameDataPath(filePath);
            Console.WriteLine($"[WorkspaceService] Set GAMEDATA path: {filePath}");

            return new OpenFileResult
            {
                Success = true,
                Path = filePath,
                FileName = fileName,
                Action = "playbook",
                DisplayName = "GAMEDATA.dat (Playbooks)"
            };
        }
        else
        {
            // Standalone .db playbook file — open via PlaybookFileService
            _playbookFileService.Open(filePath);
            Console.WriteLine($"[WorkspaceService] Opened playbook file: {filePath}");

            return new OpenFileResult
            {
                Success = true,
                Path = filePath,
                FileName = fileName,
                Action = "playbook",
                DisplayName = Path.GetFileName(filePath)
            };
        }
    }

    private OpenFileResult OpenAsTerf(string filePath, string fileName)
    {
        // TERF loading is handled by TerfController's static state,
        // so we just return the path for the frontend to call the existing TERF endpoints
        return new OpenFileResult
        {
            Success = true,
            Path = filePath,
            FileName = fileName,
            Action = "terf",
            DisplayName = Path.GetFileName(filePath)
        };
    }

    private OpenFileResult OpenAsPortraits(string filePath, string fileName)
    {
        _portraitService.LoadPortraitFile(filePath);
        var count = _portraitService.GetEntryCount();
        Console.WriteLine($"[WorkspaceService] Loaded portraits: {filePath} ({count} entries)");

        return new OpenFileResult
        {
            Success = true,
            Path = filePath,
            FileName = fileName,
            Action = "portraits",
            DisplayName = $"Portraits ({count} entries)"
        };
    }

    /// <summary>
    /// Gets available source directories (modded, original, etc.).
    /// </summary>
    public List<SourceDirectoryInfo> GetAvailableSources()
    {
        var result = new List<SourceDirectoryInfo>();

        if (!Directory.Exists(_samplesDir))
            return result;

        foreach (var dir in Directory.GetDirectories(_samplesDir))
        {
            var dirName = Path.GetFileName(dir);
            var files = Directory.GetFiles(dir);
            var totalSize = files.Sum(f => new FileInfo(f).Length);

            result.Add(new SourceDirectoryInfo
            {
                Name = dirName,
                Path = dir,
                FileCount = files.Length,
                TotalSize = totalSize,
                TotalSizeFormatted = FormatSize(totalSize),
                HasDbTemplates = File.Exists(Path.Combine(dir, "DB_TEMPLATES.dat")),
                HasGameData = File.Exists(Path.Combine(dir, "GAMEDATA.dat")),
                HasPortraits = File.Exists(Path.Combine(dir, "UIS_LIB_PLAYER_PORT.dat"))
            });
        }

        return result;
    }

    /// <summary>
    /// Classifies a file by its name into a type category.
    /// </summary>
    public static string ClassifyFile(string fileName)
    {
        var lower = fileName.ToLowerInvariant();

        if (lower == "db_templates.dat") return "roster-archive";
        if (lower == "gamedata.dat") return "playbook-archive";
        if (lower.EndsWith(".ros") || lower.EndsWith(".fra")) return "roster";
        if (lower.EndsWith(".db")) return "playbook";
        if (lower == "uis_lib_player_port.dat") return "portraits";
        if (lower.StartsWith("uis_lib_") && lower.EndsWith(".dat")) return "art";
        if (lower == "fieldart.dat") return "art";
        if (lower == "stadiums.dat") return "art";
        if (lower == "uniforms.dat") return "art";
        if (lower == "streameddata.db") return "database";

        return "data";
    }

    private static bool MatchesFilter(string fileType, string filter)
    {
        return filter switch
        {
            "roster" => fileType is "roster" or "roster-archive",
            "playbook" => fileType is "playbook" or "playbook-archive",
            "terf" => fileType.EndsWith("-archive") || fileType == "data" || fileType == "art" || fileType == "portraits",
            "art" => fileType is "art" or "portraits",
            _ => true
        };
    }

    private static string GetDisplayLabel(string fileName, string fileType)
    {
        return fileType switch
        {
            "roster-archive" => $"{fileName} (Active Roster - extract entry 5)",
            "playbook-archive" => $"{fileName} (Playbooks)",
            "portraits" => $"{fileName} (Player Portraits)",
            _ => fileName
        };
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024.0 * 1024):F1} MB";
        return $"{bytes / (1024.0 * 1024 * 1024):F2} GB";
    }
}

// DTOs

public class WorkspaceManifest
{
    public string Id { get; set; } = "";
    public string Source { get; set; } = "";
    public string SourceDirectory { get; set; } = "";
    public DateTime Created { get; set; }
    public List<string> CopiedFiles { get; set; } = [];
    public string Description { get; set; } = "";
    /// <summary>SHA-256 of each source file at creation: the baseline for "what changed" and packs.</summary>
    public Dictionary<string, string> SourceHashes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>True when the baseline was computed after creation (older workspace), so earlier edits are invisible.</summary>
    public bool BaselineComputedLate { get; set; }
    /// <summary>Roster files (in the game's Rosters folder) that installs also write roster changes into.</summary>
    public List<string> RosterTargets { get; set; } = [];
    /// <summary>game | folder | file | legacy (empty = created before modes existed).</summary>
    public string Mode { get; set; } = "";
    /// <summary>Relative path → game | folder:&lt;path&gt; | file:&lt;path&gt; | swapped:&lt;path&gt; | install | unknown.</summary>
    public Dictionary<string, string> Origins { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string? OpenOnStart { get; set; }
    public List<string> Skipped { get; set; } = [];
    public string? GameDataDir { get; set; }
    public string? GameInstallDir { get; set; }
}

public class CopyProgress
{
    public string WorkspaceId { get; set; } = "";
    public int TotalFiles { get; set; }
    public int CopiedFiles { get; set; }
    public string CurrentFile { get; set; } = "";
    public long CurrentFileSize { get; set; }
    public bool Done { get; set; }
    public string? Error { get; set; }
    public bool Cancelled { get; set; }
}

public record WorkspaceInfo
{
    public string Id { get; init; } = "";
    public string Source { get; init; } = "";
    public DateTime Created { get; init; }
    public string Description { get; init; } = "";
    public List<string> CopiedFiles { get; init; } = [];
    public int FileCount { get; init; }
    public long TotalSize { get; init; }
    public string TotalSizeFormatted { get; init; } = "";
    public string WorkspaceDir { get; init; } = "";
    public bool IsActive { get; init; }
    /// <summary>The file a "From a file" workspace was made for (opened after creation).</summary>
    public string? OpenOnStart { get; init; }
    public bool Legacy { get; init; }
}

public record WorkspaceFileInfo
{
    public string FileName { get; init; } = "";
    public string FileType { get; init; } = "";
    public long Size { get; init; }
    public string SizeFormatted { get; init; } = "";
    public string FullPath { get; init; } = "";
    public string DisplayLabel { get; init; } = "";
}

public record OpenFileResult
{
    public bool Success { get; init; }
    public string Path { get; init; } = "";
    public string FileName { get; init; } = "";
    public string Action { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public int PlayerCount { get; init; }
}

public record SourceDirectoryInfo
{
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public int FileCount { get; init; }
    public long TotalSize { get; init; }
    public string TotalSizeFormatted { get; init; } = "";
    public bool HasDbTemplates { get; init; }
    public bool HasGameData { get; init; }
    public bool HasPortraits { get; init; }
}
