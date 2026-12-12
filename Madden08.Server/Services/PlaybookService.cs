using Madden08.API;
using Madden08.API.IO;

namespace Madden08.Server.Services;

/// <summary>
/// Service for loading playbooks from GAMEDATA.dat TERF archive.
/// Playbooks are stored as individual TDB entries within the archive.
/// </summary>
public class PlaybookService
{
    private static readonly string[] TeamNames =
    [
        "Bears", "Bengals", "Bills", "Broncos", "Browns", "Buccaneers", "Cardinals", "Chargers",
        "Chiefs", "Colts", "Cowboys", "Dolphins", "Eagles", "Falcons", "49ers", "Giants",
        "Jaguars", "Jets", "Lions", "Packers", "Panthers", "Patriots", "Raiders", "Rams",
        "Ravens", "Redskins", "Saints", "Seahawks", "Steelers", "Texans", "Titans", "Vikings"
    ];

    private static readonly string[] GenericOffensive = ["Balanced", "Pass Balanced", "Run Balanced", "Run Heavy", "West Coast", "Run-n-Gun", "Trick Plays"];
    private static readonly string[] GenericDefensive = ["4-3", "3-4", "46", "Cover 2", "Balanced", "QB Contain"];

    private string? _gamedataPath;  // null = no file loaded
    private readonly string _defaultGamedataPath;  // kept for reference only, not auto-loaded
    private readonly string _tempDir;
    private readonly string _uploadsDir;
    private readonly string _playgroundDir;  // Working copies go here
    private List<TerfReader.FileEntry>? _cachedEntries;
    private DateTime _cacheTime;

    // Playground copy support (replaces session copy)
    private string? _playgroundPath;
    private bool _hasPlaygroundCopy = false;
    private string? _sourceLocation;  // Where the original came from
    private string? _originalSourcePath;  // Full path to original file for QuickBMS reimport

    // Track modifications made during this session
    private readonly List<ModificationRecord> _sessionModifications = new();

    /// <summary>
    /// Gets the list of modifications made during this session.
    /// </summary>
    public IReadOnlyList<ModificationRecord> SessionModifications => _sessionModifications;

    public PlaybookService(IWebHostEnvironment env)
    {
        // Priority order for GAMEDATA.dat:
        // 1. GAMEDATA.dat (Gold copy 2007) - complete with all teams, preferred default
        // 2. GAMEDATA-tweaked.dat (2021) - works without decompression
        // 3. GAMEDATA-uncompressed.dat - works without decompression, TERF v1.0 format
        // 4. User's Documents folder
        // 5. Original game data (orig/pc/data0)
        //
        // Note: Gold Copy 2007 has all teams and is the most complete version.
        // If RefPack compressed, it may require QuickBMS decompression first.
        var contentRoot = env.ContentRootPath;
        var samplesPath = Path.Combine(contentRoot, "samples", "GAMEDATA.dat");
        var tweakedPath = Path.Combine(contentRoot, "samples", "GAMEDATA-tweaked.dat");
        var uncompressedPath = Path.Combine(contentRoot, "samples", "GAMEDATA-uncompressed.dat");
        var documentsPath = Path.Combine(GameSettings.CurrentDataDir(), "GAMEDATA.dat");
        var originalDataPath = Path.GetFullPath(Path.Combine(contentRoot, "..", "..", "..", "orig", "pc", "data0", "GAMEDATA.dat"));

        // Priority: Gold Copy (all teams) > tweaked > uncompressed > user > original
        if (File.Exists(samplesPath))
        {
            _defaultGamedataPath = samplesPath;
        }
        else if (File.Exists(tweakedPath))
        {
            _defaultGamedataPath = tweakedPath;
        }
        else if (File.Exists(uncompressedPath))
        {
            _defaultGamedataPath = uncompressedPath;
        }
        else if (File.Exists(documentsPath))
        {
            _defaultGamedataPath = documentsPath;
        }
        else if (File.Exists(originalDataPath))
        {
            _defaultGamedataPath = originalDataPath;
        }
        else
        {
            // Fallback to samples path (for reference only)
            _defaultGamedataPath = samplesPath;
        }
        // Don't auto-load any file - user must explicitly select one
        _gamedataPath = null;

        _tempDir = Path.Combine(env.ContentRootPath, "temp_playbooks");
        if (!Directory.Exists(_tempDir))
        {
            Directory.CreateDirectory(_tempDir);
        }
        else
        {
            // Clean stale temp files from previous sessions to avoid tdbaccess.dll handle conflicts
            foreach (var staleFile in Directory.GetFiles(_tempDir, "playbook_*.db"))
            {
                try { File.Delete(staleFile); } catch { }
            }
        }

        _uploadsDir = Path.Combine(env.ContentRootPath, "uploads");
        if (!Directory.Exists(_uploadsDir))
        {
            Directory.CreateDirectory(_uploadsDir);
        }

        _playgroundDir = Path.Combine(env.ContentRootPath, "playground");
        if (!Directory.Exists(_playgroundDir))
        {
            Directory.CreateDirectory(_playgroundDir);
        }

        // Configure QuickBMS for fallback decompression of EA Madden compressed entries
        // QuickBMS is in the parent directory (madden-08-roster-browser), not in Madden08.Server
        var parentDir = Path.GetDirectoryName(contentRoot) ?? contentRoot;
        var quickBmsPath = Path.Combine(parentDir, "Madden-DAT-Decryptor", "Quick-BMS-GUI", "tools", "quickbms.exe");
        var quickBmsScript = Path.Combine(parentDir, "Madden-DAT-Decryptor", "Quick-BMS-GUI", "Scripts", "madden_terf.bms");

        if (File.Exists(quickBmsPath) && File.Exists(quickBmsScript))
        {
            TerfReader.SetQuickBmsPath(quickBmsPath, quickBmsScript);
            Console.WriteLine($"[PlaybookService] QuickBMS configured for reading: {quickBmsPath}");
        }
        else
        {
            Console.WriteLine($"[PlaybookService] QuickBMS not found at expected paths:");
            Console.WriteLine($"  EXE: {quickBmsPath} (exists: {File.Exists(quickBmsPath)})");
            Console.WriteLine($"  BMS: {quickBmsScript} (exists: {File.Exists(quickBmsScript)})");
        }
    }

    /// <summary>
    /// Gets whether a GAMEDATA file has been loaded and exists.
    /// </summary>
    public bool IsAvailable => _gamedataPath != null && File.Exists(_gamedataPath);

    /// <summary>
    /// Gets whether any file has been selected (even if it doesn't exist).
    /// </summary>
    public bool HasFileSelected => _gamedataPath != null;

    /// <summary>
    /// Gets the path to the loaded GAMEDATA file.
    /// </summary>
    public string? GameDataPath => _gamedataPath;

    /// <summary>
    /// Sets a custom GAMEDATA.dat path (for hosted files).
    /// </summary>
    public void SetGameDataPath(string path)
    {
        if (path != _gamedataPath)
        {
            _gamedataPath = path;
            ClearCache();
        }
    }

    /// <summary>
    /// Resets to the default GAMEDATA.dat path (user's Documents folder).
    /// </summary>
    public void ResetToDefaultPath()
    {
        SetGameDataPath(_defaultGamedataPath);
    }

    /// <summary>
    /// Clears the cached entries.
    /// </summary>
    public void ClearCache()
    {
        _cachedEntries = null;
    }

    /// <summary>
    /// Gets whether a playground copy exists (working file).
    /// </summary>
    public bool HasSessionCopy => _hasPlaygroundCopy && _playgroundPath != null && File.Exists(_playgroundPath);

    /// <summary>
    /// Gets whether a playground copy has been modified.
    /// </summary>
    public bool HasPlaygroundCopy => _hasPlaygroundCopy;

    /// <summary>
    /// Gets the source location of the original file.
    /// </summary>
    public string? SourceLocation => _sourceLocation;

    /// <summary>
    /// Gets the path to use for reading/writing (playground copy if available, otherwise original).
    /// </summary>
    public string WorkingPath => HasSessionCopy ? _playgroundPath! : _gamedataPath;

    /// <summary>
    /// Creates a playground copy of GAMEDATA.dat for editing.
    /// Called automatically on first edit operation or when explicitly requested.
    /// </summary>
    public void EnsureSessionCopy()
    {
        EnsurePlaygroundCopy();
    }

    /// <summary>
    /// Creates a playground copy of GAMEDATA.dat for editing.
    /// All edits happen on this copy; the original is never modified.
    /// Uses smart deduplication to avoid unnecessary copies.
    /// </summary>
    public void EnsurePlaygroundCopy()
    {
        if (_hasPlaygroundCopy && _playgroundPath != null && File.Exists(_playgroundPath))
            return;

        var sourceInfo = new FileInfo(_gamedataPath);
        var sourceSize = sourceInfo.Length;
        var sourceHash = ComputeFileHash(_gamedataPath);
        var baseName = Path.GetFileNameWithoutExtension(_gamedataPath);

        // Determine source location for display
        _sourceLocation = _gamedataPath.Contains("samples") ? "samples"
                        : _gamedataPath.Contains("data0") ? "gamedata"
                        : _gamedataPath.Contains("Documents") ? "user"
                        : "external";

        // Store original source path for QuickBMS reimport during write
        _originalSourcePath = _gamedataPath;

        // Check for existing playground files
        var candidatePath = Path.Combine(_playgroundDir, $"{baseName}_playground.dat");

        if (File.Exists(candidatePath))
        {
            var existingSize = new FileInfo(candidatePath).Length;
            var existingHash = ComputeFileHash(candidatePath);

            if (existingSize == sourceSize && existingHash == sourceHash)
            {
                // Identical file already exists - reuse it
                _playgroundPath = candidatePath;
                _hasPlaygroundCopy = true;
                Console.WriteLine($"[PlaybookService] Reusing existing identical playground file: {candidatePath}");
                ClearCache();
                return;
            }
            else
            {
                // Different file with same base name - need unique name
                // Check if there's already a matching version
                var matchingFile = FindMatchingPlaygroundFile(sourceSize, sourceHash);
                if (matchingFile != null)
                {
                    _playgroundPath = matchingFile;
                    _hasPlaygroundCopy = true;
                    Console.WriteLine($"[PlaybookService] Found matching playground file: {matchingFile}");
                    ClearCache();
                    return;
                }

                // Create new unique name
                candidatePath = GenerateUniquePlaygroundPath(baseName, sourceSize);
                Console.WriteLine($"[PlaybookService] Existing file differs, creating versioned copy: {candidatePath}");
            }
        }

        // Create fresh playground copy
        File.Copy(_gamedataPath, candidatePath, true);
        _playgroundPath = candidatePath;
        _hasPlaygroundCopy = true;
        Console.WriteLine($"[PlaybookService] Created new playground copy: {candidatePath}");
        ClearCache();
    }

    /// <summary>
    /// Computes a simple hash of a file for comparison.
    /// Uses first 8KB + last 8KB + file size for fast comparison.
    /// </summary>
    private static string ComputeFileHash(string path)
    {
        using var fs = File.OpenRead(path);
        using var md5 = System.Security.Cryptography.MD5.Create();

        var buffer = new byte[Math.Min(16384, fs.Length)];

        // Read first chunk
        var firstRead = fs.Read(buffer, 0, Math.Min(8192, (int)fs.Length));

        // Read last chunk if file is large enough
        if (fs.Length > 8192)
        {
            fs.Seek(-Math.Min(8192, fs.Length - 8192), SeekOrigin.End);
            var lastRead = fs.Read(buffer, firstRead, Math.Min(8192, (int)(fs.Length - 8192)));
        }

        // Include file size in hash input
        var sizeBytes = BitConverter.GetBytes(fs.Length);
        var combined = new byte[buffer.Length + sizeBytes.Length];
        Buffer.BlockCopy(buffer, 0, combined, 0, buffer.Length);
        Buffer.BlockCopy(sizeBytes, 0, combined, buffer.Length, sizeBytes.Length);

        var hash = md5.ComputeHash(combined);
        return Convert.ToHexString(hash);
    }

    /// <summary>
    /// Finds an existing playground file that matches the given size and hash.
    /// </summary>
    private string? FindMatchingPlaygroundFile(long targetSize, string targetHash)
    {
        if (!Directory.Exists(_playgroundDir))
            return null;

        foreach (var file in Directory.GetFiles(_playgroundDir, "*.dat"))
        {
            try
            {
                var info = new FileInfo(file);
                if (info.Length == targetSize)
                {
                    var hash = ComputeFileHash(file);
                    if (hash == targetHash)
                        return file;
                }
            }
            catch
            {
                // Skip files we can't read
            }
        }
        return null;
    }

    /// <summary>
    /// Generates a unique playground file path, using size suffix if needed.
    /// </summary>
    private string GenerateUniquePlaygroundPath(string baseName, long size)
    {
        // Try with size suffix first
        var sizeKb = size / 1024;
        var candidate = Path.Combine(_playgroundDir, $"{baseName}_{sizeKb}kb_playground.dat");

        if (!File.Exists(candidate))
            return candidate;

        // Add timestamp if size-based name also exists
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        return Path.Combine(_playgroundDir, $"{baseName}_{timestamp}_playground.dat");
    }

    /// <summary>
    /// Gets information about all files in the playground directory.
    /// </summary>
    public List<PlaygroundFileInfo> GetPlaygroundFiles()
    {
        var result = new List<PlaygroundFileInfo>();

        if (!Directory.Exists(_playgroundDir))
            return result;

        foreach (var file in Directory.GetFiles(_playgroundDir))
        {
            try
            {
                var info = new FileInfo(file);
                result.Add(new PlaygroundFileInfo
                {
                    FileName = info.Name,
                    FullPath = info.FullName,
                    Size = info.Length,
                    LastModified = info.LastWriteTime,
                    IsCurrentSession = _playgroundPath != null &&
                                       Path.GetFullPath(file) == Path.GetFullPath(_playgroundPath)
                });
            }
            catch
            {
                // Skip files we can't read
            }
        }

        return result.OrderByDescending(f => f.LastModified).ToList();
    }

    /// <summary>
    /// Cleans up unused playground files (keeps current session and most recent).
    /// </summary>
    public PlaygroundCleanupResult CleanupPlayground(bool keepRecent = true, int keepCount = 3)
    {
        var files = GetPlaygroundFiles();
        var deleted = new List<string>();
        var kept = new List<string>();
        long freedBytes = 0;

        // Always keep current session file
        var toKeep = files.Where(f => f.IsCurrentSession).ToList();

        // Keep most recent files if requested
        if (keepRecent)
        {
            toKeep.AddRange(files
                .Where(f => !f.IsCurrentSession)
                .Take(keepCount - toKeep.Count));
        }

        var toDelete = files.Except(toKeep).ToList();

        foreach (var file in toDelete)
        {
            try
            {
                File.Delete(file.FullPath);
                deleted.Add(file.FileName);
                freedBytes += file.Size;
            }
            catch
            {
                kept.Add(file.FileName);
            }
        }

        foreach (var file in toKeep)
        {
            kept.Add(file.FileName);
        }

        return new PlaygroundCleanupResult
        {
            DeletedFiles = deleted,
            KeptFiles = kept,
            FreedBytes = freedBytes
        };
    }

    /// <summary>
    /// Clears the playground copy and reverts to original GAMEDATA.dat.
    /// </summary>
    public void ClearSession()
    {
        ClearPlayground();
    }

    /// <summary>
    /// Clears the playground copy and reverts to original.
    /// </summary>
    public void ClearPlayground()
    {
        if (_playgroundPath != null && File.Exists(_playgroundPath))
        {
            try { File.Delete(_playgroundPath); } catch { }
        }
        _playgroundPath = null;
        _hasPlaygroundCopy = false;
        _sourceLocation = null;
        _originalSourcePath = null;
        _sessionModifications.Clear();
        ClearCache();
    }

    /// <summary>
    /// Saves the playground copy back to the original GAMEDATA.dat.
    /// Creates a timestamped backup of the original first.
    /// </summary>
    /// <returns>The path to the backup file, or null if no playground copy exists.</returns>
    public string? SaveSessionToOriginal()
    {
        return SavePlaygroundToOriginal();
    }

    /// <summary>
    /// Saves the playground copy back to the original file.
    /// Creates a timestamped backup first.
    /// </summary>
    /// <summary>
    /// Where the game reads GAMEDATA.dat. With the JINX-style mod layout the game loads data from
    /// Documents\Madden NFL 08, not the install's data0 folder (an edit installed only in data0 is ignored).
    /// </summary>
    public static string DefaultGameDataTarget =>
        Path.Combine(GameSettings.CurrentDataDir(), "GAMEDATA.dat");

    internal static bool IsGameRunning() =>
        System.Diagnostics.Process.GetProcessesByName("mainapp").Length > 0 ||
        System.Diagnostics.Process.GetProcessesByName("Madden08").Length > 0;

    /// <summary>Installs the edited GAMEDATA (session copy, or the opened file if nothing was edited) into the game.</summary>
    public InstallResult InstallToGame(string? targetPath = null)
    {
        if (!IsAvailable)
            return new InstallResult { Success = false, Error = "No GAMEDATA.dat is open" };
        return InstallFile(WorkingPath, string.IsNullOrWhiteSpace(targetPath) ? DefaultGameDataTarget : targetPath, IsGameRunning);
    }

    internal static InstallResult InstallFile(string source, string target, Func<bool> gameRunning, GameWriteGuard? guard = null)
    {
        if ((guard ?? GameWriteGuard.Default).IsProtected(target))
            return new InstallResult { Success = false, Target = target, Error = "Installing into the game now goes through Install to Game (it keeps backups and can undo). Open the Install to Game page." };
        if (gameRunning())
            return new InstallResult { Success = false, Target = target, Error = "Madden is running; close the game before installing." };
        var dir = Path.GetDirectoryName(target);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            return new InstallResult { Success = false, Target = target, Error = $"Folder not found: {dir}" };
        if (Path.GetFullPath(source).Equals(Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            return new InstallResult { Success = false, Target = target, Error = "The open file already is the game's GAMEDATA.dat; nothing to install." };
        string tmp = target + ".installing";
        string? backup = null;
        try
        {
            File.Copy(source, tmp, true);                       // stage next to the target (same volume)
            if (File.Exists(target))
            {
                backup = target + $".before_install_{DateTime.Now:yyyyMMdd_HHmmss}";
                for (int n = 2; File.Exists(backup); n++)
                    backup = target + $".before_install_{DateTime.Now:yyyyMMdd_HHmmss}_{n}";
                File.Copy(target, backup);
                File.Replace(tmp, target, null);                // atomic swap: the target is never half-written
            }
            else
            {
                File.Move(tmp, target);
            }
            return new InstallResult { Success = true, Target = target, BackupPath = backup };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            return new InstallResult
            {
                Success = false, Target = target, BackupPath = backup,
                Error = $"Could not install to {target}: {ex.Message}" + (backup != null ? $" (your previous file is backed up as {Path.GetFileName(backup)})" : "")
            };
        }
    }

    public string? SavePlaygroundToOriginal()
    {
        if (!HasPlaygroundCopy || _playgroundPath == null)
            return null;
        var backupPath = CopyOverOriginal(_playgroundPath, _gamedataPath, GameWriteGuard.Default);
        ClearPlayground();
        return backupPath;
    }

    /// <summary>Overwrites the opened file with the session copy (backup first). Refused for files in the game's folders.</summary>
    internal static string CopyOverOriginal(string sessionCopy, string original, GameWriteGuard guard)
    {
        guard.Ensure(original);
        var backupPath = original + $".backup_{DateTime.Now:yyyyMMdd_HHmmss}";
        File.Copy(original, backupPath);
        File.Copy(sessionCopy, original, true);
        return backupPath;
    }

    /// <summary>
    /// Gets the playground copy data for download.
    /// </summary>
    public byte[]? GetSessionData()
    {
        return GetPlaygroundData();
    }

    /// <summary>
    /// Gets the playground copy data for download.
    /// </summary>
    public byte[]? GetPlaygroundData()
    {
        if (!HasPlaygroundCopy || _playgroundPath == null)
            return null;
        return File.ReadAllBytes(_playgroundPath);
    }

    /// <summary>
    /// Gets list of all available playbooks (teams + generic).
    /// NOTE: Corrected mapping based on actual GAMEDATA.dat content analysis:
    /// - Entries 0-31: Defensive playbooks (many corrupted in original data)
    /// - Entries 48-79: Offensive playbooks (some gaps at 58, 69)
    /// </summary>
    /// <summary>DB_TEMPLATES.dat the game uses (mod layout: Documents\Madden NFL 08).</summary>
    public static string DefaultDbTemplatesPath =>
        Path.Combine(GameSettings.CurrentDataDir(), "DB_TEMPLATES.dat");

    /// <summary>
    /// Playbooks as the game lists them (PLAB names, coach usage) when DB_TEMPLATES.dat is available;
    /// otherwise a fallback list with the verified offset (offense = index + 40).
    /// </summary>
    public List<PlaybookInfo> GetAvailablePlaybooks()
    {
        var catalog = Playbook.PlaybookCatalog.LoadCached(DefaultDbTemplatesPath);
        if (catalog != null)
            return catalog.Select(c => new PlaybookInfo
            {
                Id = c.EntryIndex,
                Name = c.Name,
                Type = c.IsOffense ? "Offensive" : "Defensive",
                EntryIndex = c.EntryIndex,
                IsGeneric = c.Bgid >= 32,
                Bgid = c.Bgid,
                HeadCoaches = c.HeadCoaches
            }).ToList();
        return GetFallbackPlaybooks();
    }

    List<PlaybookInfo> GetFallbackPlaybooks()
    {
        var playbooks = new List<PlaybookInfo>();

        // Team playbooks (0-31 defensive, 48-79 offensive - corrected from 40-71)
        for (int i = 0; i < TeamNames.Length; i++)
        {
            playbooks.Add(new PlaybookInfo
            {
                Id = i,
                Name = TeamNames[i],
                Type = "Defensive",
                EntryIndex = i,
                IsGeneric = false
            });

            playbooks.Add(new PlaybookInfo
            {
                Id = i + Playbook.PlaybookCatalog.OffenseEntryOffset,
                Name = TeamNames[i],
                Type = "Offensive",
                EntryIndex = i + Playbook.PlaybookCatalog.OffenseEntryOffset,
                IsGeneric = false
            });
        }

        // Generic defensive (32-37)
        for (int i = 0; i < GenericDefensive.Length; i++)
        {
            playbooks.Add(new PlaybookInfo
            {
                Id = 32 + i,
                Name = GenericDefensive[i],
                Type = "Defensive",
                EntryIndex = 32 + i,
                IsGeneric = true
            });
        }

        // Generic offensive (72-78)
        for (int i = 0; i < GenericOffensive.Length; i++)
        {
            playbooks.Add(new PlaybookInfo
            {
                Id = 72 + i,
                Name = GenericOffensive[i],
                Type = "Offensive",
                EntryIndex = 72 + i,
                IsGeneric = true
            });
        }

        return playbooks;
    }

    /// <summary>
    /// Gets playbook data from a specific GAMEDATA.dat entry.
    /// </summary>
    public PlaybookData? GetPlaybook(int entryIndex)
    {
        if (!IsAvailable)
            return null;

        try
        {
            // Read TERF archive (with caching)
            var entries = GetCachedEntries();

            if (entryIndex < 0 || entryIndex >= entries.Count)
                return null;

            var entry = entries[entryIndex];

            // Check if entry has valid TDB data (starts with "DB")
            if (entry.Data.Length < 2 || entry.Data[0] != 'D' || entry.Data[1] != 'B')
            {
                return new PlaybookData
                {
                    EntryIndex = entryIndex,
                    IsValid = false,
                    ErrorMessage = "Entry does not contain valid TDB data (no 'DB' header)"
                };
            }

            // Use unique temp filename to avoid stale tdbaccess.dll handle conflicts
            // The native DLL may retain internal state keyed by filename even after TDBClose
            var uniqueId = Guid.NewGuid().ToString("N")[..8];
            var tempFile = Path.Combine(_tempDir, $"playbook_{entryIndex}_{uniqueId}.db");
            File.WriteAllBytes(tempFile, entry.Data);

            try
            {
                // Retry once on failure — tdbaccess.dll can transiently reject opens
                // when a roster file is concurrently open via MaddenService
                MaddenAPI? api = null;
                try
                {
                    api = MaddenAPI.Open(tempFile);
                }
                catch (InvalidOperationException)
                {
                    // Wait briefly and retry once
                    Thread.Sleep(150);
                    api = MaddenAPI.Open(tempFile);
                }

                using (api)
                {
                    var tables = api.GetTables();

                    // Load all table data first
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

                    return new PlaybookData
                    {
                        EntryIndex = entryIndex,
                        IsValid = true,
                        FileSize = entry.Data.Length,
                        Tables = tables.Select(t => new TableSummary
                        {
                            Name = t.Name,
                            RecordCount = t.RecordCount,
                            FieldCount = t.FieldCount
                        }).ToList(),
                        Plays = plays,
                        Formations = formations,
                        RouteArt = routeArt,
                        PlayLinks = playLinks,
                        SubStacks = subStacks,
                        SetList = setList,
                        SetPlayers = setPlayers,
                        PlaySlots = playSlots,
                        SetGroups = setGroups
                    };
                }
            }
            finally
            {
                // Clean up temp file
                try { File.Delete(tempFile); } catch { }
            }
        }
        catch (Exception ex)
        {
            return new PlaybookData
            {
                EntryIndex = entryIndex,
                IsValid = false,
                ErrorMessage = ex.Message
            };
        }
    }

    private List<TerfReader.FileEntry> GetCachedEntries()
    {
        // Cache for 5 minutes
        if (_cachedEntries != null && DateTime.Now - _cacheTime < TimeSpan.FromMinutes(5))
        {
            return _cachedEntries;
        }

        // Read from working path (session copy if available)
        _cachedEntries = TerfReader.Read(WorkingPath);
        _cacheTime = DateTime.Now;
        return _cachedEntries;
    }

    /// <summary>
    /// Gets metadata for all 79 GAMEDATA.dat entries.
    /// </summary>
    public List<PlaybookEntryInfo> GetAllEntryInfo()
    {
        if (!IsAvailable)
            return [];

        var entries = GetCachedEntries();
        var result = new List<PlaybookEntryInfo>();

        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var contentType = DetectContentType(entry.Data);
            var isTdb = contentType == "TDB";

            // Determine playbook type based on size patterns (defensive ~85-97KB, offensive ~120-137KB)
            var playbookType = "Unknown";
            if (isTdb)
            {
                var sizeKb = entry.Data.Length / 1024;
                if (sizeKb >= 80 && sizeKb <= 100) playbookType = "Defensive";
                else if (sizeKb >= 115 && sizeKb <= 140) playbookType = "Offensive";
                else if (sizeKb < 60) playbookType = "Generic/Template";
                else playbookType = "Playbook";
            }

            // Determine safety classification for import targeting
            bool isGeneric = (i >= 32 && i <= 37) || (i >= 72 && i <= 78);
            bool isTeam = (i >= 0 && i <= 31) || (i >= 40 && i <= 71);
            string safetyWarning = "";
            if (isGeneric)
                safetyWarning = "Safe - generic slot";
            else if (isTeam)
                safetyWarning = "Team-specific - may crash if replaced, prefer generic slots";
            else if (i >= 100)
                safetyWarning = "Non-playbook data - do not replace";

            // Determine compression status
            var compressionStatus = entry.Algo == 0
                ? "Uncompressed"
                : entry.DecompressionMethod switch
                {
                    "internal" => "RefPack (OK)",
                    "quickbms" => "RefPack (QuickBMS fallback)",
                    "failed" => "RefPack (failed)",
                    _ => $"Algo {entry.Algo}"
                };

            var decompressedOk = entry.DecompressionMethod != "failed"
                && (contentType == "TDB" || contentType == "MMAP" || entry.Algo == 0);

            var info = new PlaybookEntryInfo
            {
                Index = i,
                Size = entry.Data.Length,
                IsValid = isTdb,
                ContentType = contentType,
                Type = isTdb ? playbookType : contentType,
                Name = GetEntryName(i, contentType, entry.Data.Length),
                IsGenericSlot = isGeneric,
                IsTeamSpecific = isTeam,
                SafetyWarning = safetyWarning,
                CompressionAlgo = entry.Algo,
                DecompressedSuccessfully = decompressedOk,
                CompressionStatus = compressionStatus
            };
            result.Add(info);
        }

        return result;
    }

    /// <summary>
    /// Detects the content type from entry data bytes.
    /// </summary>
    private static string DetectContentType(byte[] data)
    {
        if (data.Length == 0) return "Empty";
        if (data.Length >= 2 && data[0] == 'D' && data[1] == 'B') return "TDB";
        if (data.Length >= 4 && data[0] == 'M' && data[1] == 'M' && data[2] == 'A' && data[3] == 'P') return "MMAP";
        if (data.Length >= 4 && data[0] == 'T' && data[1] == 'E' && data[2] == 'R' && data[3] == 'F') return "TERF";
        return "Unknown";
    }

    /// <summary>
    /// Gets the first N bytes of data as a hex string for debugging.
    /// </summary>
    private static string GetFirstBytesHex(byte[] data, int count)
    {
        if (data.Length == 0) return "";
        var bytesToShow = Math.Min(count, data.Length);
        return BitConverter.ToString(data, 0, bytesToShow).Replace("-", " ");
    }

    /// <summary>
    /// Analyzes a TERF archive file and returns detailed content information.
    /// This method does not require loading the file as the "current" file.
    /// </summary>
    /// <param name="filePath">The path to the .dat file to analyze.</param>
    /// <returns>Analysis result with entry details and summary counts.</returns>
    public static TerfAnalysisResult AnalyzeTerfFile(string filePath)
    {
        if (!File.Exists(filePath))
        {
            return new TerfAnalysisResult
            {
                FilePath = filePath,
                FileName = Path.GetFileName(filePath),
                FileSize = 0,
                EntryCount = 0,
                Entries = []
            };
        }

        var fileInfo = new FileInfo(filePath);
        var entries = TerfReader.Read(filePath);

        var analysis = new TerfAnalysisResult
        {
            FilePath = filePath,
            FileName = fileInfo.Name,
            FileSize = fileInfo.Length,
            EntryCount = entries.Count,
            Entries = entries.Select((e, i) => new EntryAnalysis
            {
                Index = i,
                Size = e.Data.Length,
                ContentType = DetectContentType(e.Data),
                FirstBytes = GetFirstBytesHex(e.Data, 8),
                IsCompressed = e.OriginalCompressedData != null && e.OriginalCompressedData.Length > 0
            }).ToList()
        };

        return analysis;
    }

    /// <summary>
    /// Gets a descriptive name for a GAMEDATA.dat entry based on index and content.
    /// </summary>
    private string GetEntryName(int index, string contentType, int size)
    {
        // Non-TDB entries get generic names
        if (contentType != "TDB")
        {
            return contentType switch
            {
                "Empty" => "Empty",
                "MMAP" => $"Texture {index}",
                "TERF" => $"Archive {index}",
                _ => $"Data {index}"
            };
        }

        // For TDB entries, use the known playbook mapping
        // Based on analysis: Defensive entries tend to be 85-97KB, Offensive 120-137KB
        var sizeKb = size / 1024;

        // Try to map to known playbooks based on index patterns
        // The exact mapping needs to be verified empirically
        // For now, show index with size-based type hint
        if (sizeKb >= 80 && sizeKb <= 100)
        {
            // Likely defensive playbook
            if (index < TeamNames.Length)
                return $"{TeamNames[index]} (D?)";
            return $"Defensive {index}";
        }
        else if (sizeKb >= 115 && sizeKb <= 140)
        {
            // Likely offensive playbook
            var teamIndex = index - 48;
            if (teamIndex >= 0 && teamIndex < TeamNames.Length)
                return $"{TeamNames[teamIndex]} (O?)";
            return $"Offensive {index}";
        }
        else if (sizeKb < 60)
        {
            return $"Generic {index}";
        }

        return $"Playbook {index}";
    }

    /// <summary>
    /// Exports a playbook entry as raw .db bytes.
    /// </summary>
    public byte[]? ExportPlaybookEntry(int entryIndex)
    {
        if (!IsAvailable)
            return null;

        var entries = GetCachedEntries();
        if (entryIndex < 0 || entryIndex >= entries.Count)
            return null;

        return entries[entryIndex].Data;
    }

    /// <summary>
    /// Imports/replaces a playbook entry with external .db data.
    /// </summary>
    public PlaybookOperationResult ImportPlaybookEntry(int entryIndex, byte[] data)
    {
        if (!IsAvailable)
            return new PlaybookOperationResult { Success = false, Error = "GAMEDATA.dat not found" };

        // Validate it's a valid TDB file
        if (data.Length < 2 || data[0] != 'D' || data[1] != 'B')
            return new PlaybookOperationResult { Success = false, Error = "Invalid file format - not a TDB file" };

        try
        {
            EnsurePlaygroundCopy();
            var entries = TerfReader.Read(WorkingPath);

            if (entryIndex < 0 || entryIndex >= entries.Count)
                return new PlaybookOperationResult { Success = false, Error = $"Entry index {entryIndex} out of range" };

            // Replace the entry data
            entries[entryIndex] = entries[entryIndex] with { Data = data };

            // Write back
            TerfWriter.Write(WorkingPath, entries, _originalSourcePath);
            ClearCache();

            return new PlaybookOperationResult
            {
                Success = true,
                Message = $"Successfully imported playbook to entry {entryIndex}"
            };
        }
        catch (Exception ex)
        {
            return new PlaybookOperationResult { Success = false, Error = ex.Message };
        }
    }

    /// <summary>
    /// Copies a playbook entry to another slot.
    /// </summary>
    public PlaybookOperationResult CopyPlaybookEntry(int sourceIndex, int targetIndex)
    {
        if (!IsAvailable)
            return new PlaybookOperationResult { Success = false, Error = "GAMEDATA.dat not found" };

        if (sourceIndex == targetIndex)
            return new PlaybookOperationResult { Success = false, Error = "Source and target cannot be the same" };

        try
        {
            EnsurePlaygroundCopy();
            var entries = TerfReader.Read(WorkingPath);

            if (sourceIndex < 0 || sourceIndex >= entries.Count)
                return new PlaybookOperationResult { Success = false, Error = $"Source index {sourceIndex} out of range" };
            if (targetIndex < 0 || targetIndex >= entries.Count)
                return new PlaybookOperationResult { Success = false, Error = $"Target index {targetIndex} out of range" };

            // Copy the data
            entries[targetIndex] = entries[targetIndex] with { Data = entries[sourceIndex].Data };

            // Write back
            TerfWriter.Write(WorkingPath, entries, _originalSourcePath);
            ClearCache();

            return new PlaybookOperationResult
            {
                Success = true,
                Message = $"Successfully copied entry {sourceIndex} to {targetIndex}"
            };
        }
        catch (Exception ex)
        {
            return new PlaybookOperationResult { Success = false, Error = ex.Message };
        }
    }

    /// <summary>
    /// Resets a playbook entry from the original (non-session) GAMEDATA.dat.
    /// </summary>
    public PlaybookOperationResult ResetPlaybookEntry(int entryIndex)
    {
        if (!IsAvailable)
            return new PlaybookOperationResult { Success = false, Error = "GAMEDATA.dat not found" };

        try
        {
            // Read original file
            var originalEntries = TerfReader.Read(_gamedataPath);

            if (entryIndex < 0 || entryIndex >= originalEntries.Count)
                return new PlaybookOperationResult { Success = false, Error = $"Entry index {entryIndex} out of range" };

            // If we have a playground copy, update it
            if (HasPlaygroundCopy)
            {
                var entries = TerfReader.Read(WorkingPath);
                entries[entryIndex] = entries[entryIndex] with { Data = originalEntries[entryIndex].Data };
                TerfWriter.Write(WorkingPath, entries, _originalSourcePath);
                ClearCache();
            }

            return new PlaybookOperationResult
            {
                Success = true,
                Message = $"Successfully reset entry {entryIndex} to original"
            };
        }
        catch (Exception ex)
        {
            return new PlaybookOperationResult { Success = false, Error = ex.Message };
        }
    }

    /// <summary>
    /// Gets all formations in a playbook entry with position data.
    /// </summary>
    public List<FormationInfo> GetFormations(int entryIndex)
    {
        var playbook = GetPlaybook(entryIndex);
        if (playbook == null || !playbook.IsValid)
            return [];

        var formations = new List<FormationInfo>();

        // Build SETL -> positions map
        var setlPositions = new Dictionary<int, List<SlotPositionInfo>>();
        foreach (var setp in playbook.SetPlayers)
        {
            var setlId = Convert.ToInt32(setp.GetValueOrDefault("SETL", setp.GetValueOrDefault("setl", 0)));
            if (!setlPositions.ContainsKey(setlId))
                setlPositions[setlId] = [];

            var tabo = Convert.ToInt32(setp.GetValueOrDefault("tabo", setp.GetValueOrDefault("TABO", 1)));
            setlPositions[setlId].Add(new SlotPositionInfo
            {
                Slot = tabo - 1,  // Convert to 0-indexed
                X = Convert.ToInt32(setp.GetValueOrDefault("artx", setp.GetValueOrDefault("ARTX", 90))),
                Y = Convert.ToInt32(setp.GetValueOrDefault("arty", setp.GetValueOrDefault("ARTY", 90))),
                Epos = Convert.ToInt32(setp.GetValueOrDefault("EPos", setp.GetValueOrDefault("epos", 0))),
                Dpos = Convert.ToInt32(setp.GetValueOrDefault("DPos", setp.GetValueOrDefault("dpos", 0)))
            });
        }

        // Count plays per formation
        var playCountByFormation = new Dictionary<int, int>();
        foreach (var play in playbook.Plays)
        {
            var formId = Convert.ToInt32(play.GetValueOrDefault("PBFM", play.GetValueOrDefault("pbfm", 0)));
            playCountByFormation[formId] = playCountByFormation.GetValueOrDefault(formId, 0) + 1;
        }

        // Process formations
        foreach (var fm in playbook.Formations)
        {
            var formId = Convert.ToInt32(fm.GetValueOrDefault("PBFM", fm.GetValueOrDefault("pbfm", 0)));
            var setlId = Convert.ToInt32(fm.GetValueOrDefault("SETL", fm.GetValueOrDefault("setl", 0)));

            formations.Add(new FormationInfo
            {
                FormationId = formId,
                Name = fm.GetValueOrDefault("name", fm.GetValueOrDefault("NAME", "Unknown"))?.ToString() ?? "Unknown",
                Type = Convert.ToInt32(fm.GetValueOrDefault("FTYP", fm.GetValueOrDefault("ftyp", 1))),
                PlayCount = playCountByFormation.GetValueOrDefault(formId, 0),
                Positions = setlPositions.GetValueOrDefault(setlId, [])
            });
        }

        return formations;
    }

    /// <summary>
    /// Duplicates a formation within a playbook entry with a new name.
    /// Creates new PBFM record and copies SETP records with new SETL ID.
    /// </summary>
    public DuplicateFormationResult DuplicateFormation(int entryIndex, int sourceFormationId, string newName)
    {
        if (!IsAvailable)
            return new DuplicateFormationResult { Success = false, Error = "GAMEDATA.dat not found" };

        try
        {
            EnsurePlaygroundCopy();
            var entries = TerfReader.Read(WorkingPath);

            if (entryIndex < 0 || entryIndex >= entries.Count)
                return new DuplicateFormationResult { Success = false, Error = $"Entry index {entryIndex} out of range" };

            var entry = entries[entryIndex];
            if (entry.Data.Length < 2 || entry.Data[0] != 'D' || entry.Data[1] != 'B')
                return new DuplicateFormationResult { Success = false, Error = "Entry is not a valid TDB file" };

            var tempFile = Path.Combine(_tempDir, $"formation_dup_{entryIndex}_{DateTime.Now.Ticks}.db");
            File.WriteAllBytes(tempFile, entry.Data);

            try
            {
                using var api = MaddenAPI.Open(tempFile);

                // Get current formations to find max ID
                var formations = api.GetTableRecords("PBFM");
                var setlRecords = api.GetTableRecords("SETL");
                var setpRecords = api.GetTableRecords("SETP");

                // Find source formation
                int sourceRecordIndex = -1;
                int sourceSetlId = -1;
                for (int i = 0; i < formations.Count; i++)
                {
                    var formId = Convert.ToInt32(formations[i].GetValueOrDefault("PBFM", formations[i].GetValueOrDefault("pbfm", 0)));
                    if (formId == sourceFormationId)
                    {
                        sourceRecordIndex = i;
                        sourceSetlId = Convert.ToInt32(formations[i].GetValueOrDefault("SETL", formations[i].GetValueOrDefault("setl", 0)));
                        break;
                    }
                }

                if (sourceRecordIndex < 0)
                    return new DuplicateFormationResult { Success = false, Error = $"Formation {sourceFormationId} not found" };

                // Find max formation ID and SETL ID
                int maxFormId = formations.Max(f => Convert.ToInt32(f.GetValueOrDefault("PBFM", f.GetValueOrDefault("pbfm", 0))));
                int maxSetlId = setlRecords.Count > 0 ? setlRecords.Max(s => Convert.ToInt32(s.GetValueOrDefault("SETL", s.GetValueOrDefault("setl", 0)))) : 0;

                int newFormId = maxFormId + 1;
                int newSetlId = maxSetlId + 1;

                // Note: TDB doesn't support adding new records in the same way
                // For now, return an error explaining the limitation
                // A proper implementation would require raw TDB byte manipulation
                return new DuplicateFormationResult
                {
                    Success = false,
                    Error = "Formation duplication requires adding new TDB records, which is not yet supported. " +
                            "The TDB API currently only supports modifying existing records."
                };
            }
            finally
            {
                try { File.Delete(tempFile); } catch { }
            }
        }
        catch (Exception ex)
        {
            return new DuplicateFormationResult { Success = false, Error = ex.Message };
        }
    }

    /// <summary>
    /// Updates positions for a formation's SETP records.
    /// </summary>
    /// <summary>
    /// Moves players of one formation *set* (SETL). In this data PBFM is a formation family ("Shotgun")
    /// and its sets ("4WR", "2RB 3WR"...) hang off PBST.SETL; PBFM has no SETL field, so
    /// UpdateFormationPositions (which looks for PBFM.SETL) can't find any SETP rows.
    /// </summary>
    public PlaybookOperationResult UpdateSetPositions(int entryIndex, int setlId, List<SlotPositionUpdate> positions)
    {
        if (!IsAvailable)
            return new PlaybookOperationResult { Success = false, Error = "GAMEDATA.dat not found" };
        try
        {
            EnsurePlaygroundCopy();
            var entries = TerfReader.Read(WorkingPath);
            if (entryIndex < 0 || entryIndex >= entries.Count)
                return new PlaybookOperationResult { Success = false, Error = $"Entry index {entryIndex} out of range" };
            var entry = entries[entryIndex];
            if (entry.Data.Length < 2 || entry.Data[0] != 'D' || entry.Data[1] != 'B')
                return new PlaybookOperationResult { Success = false, Error = "Entry is not a valid TDB file" };
            var tempFile = Path.Combine(_tempDir, $"set_pos_{entryIndex}_{DateTime.Now.Ticks}.db");
            File.WriteAllBytes(tempFile, entry.Data);
            try
            {
                var (updated, setg, error) = UpdateSetPositionsInDb(tempFile, setlId, positions);
                if (error != null)
                    return new PlaybookOperationResult { Success = false, Error = error };
                entries[entryIndex] = entry with { Data = File.ReadAllBytes(tempFile) };
                TerfWriter.Write(WorkingPath, entries, _originalSourcePath);
                ClearCache();
                return new PlaybookOperationResult
                {
                    Success = updated > 0,
                    Message = $"Updated {updated} slot position(s) in set {setlId} ({setg} on-field position row(s))",
                    Error = updated > 0 ? null : $"No matching slots in set {setlId}"
                };
            }
            finally { try { File.Delete(tempFile); } catch { } }
        }
        catch (Exception ex)
        {
            return new PlaybookOperationResult { Success = false, Error = ex.Message };
        }
    }

    /// <summary>Half the field width in yards (53.33 / 2); SETG x is yards from the ball.</summary>
    public const float FieldHalfWidthYards = 26.67f;

    /// <summary>
    /// Set-level position update on an extracted TDB file. Slot = SETP.tabo - 1.
    /// All moves are checked first; if any would leave the diagram range (art x 0..180, y 0..255) or put a
    /// SETG variant off the field (|x| > 26.67 yd), nothing is written and the error names the slot/variant.
    /// </summary>
    internal static (int updated, int setg, string? error) UpdateSetPositionsInDb(string dbPath, int setlId, List<SlotPositionUpdate> positions)
    {
        lock (Playbook.TdbGate.Lock) return UpdateSetPositionsInDbUnlocked(dbPath, setlId, positions);
    }

    static (int updated, int setg, string? error) UpdateSetPositionsInDbUnlocked(string dbPath, int setlId, List<SlotPositionUpdate> positions)
    {
        int updated = 0, setg = 0;
        using var api = MaddenAPI.Open(dbPath);
        bool offense = IsOffensiveFormation(api, setlId);
        var setp = api.GetTableRecords("SETP");
        List<Dictionary<string, object>> setgRows;
        try { setgRows = api.GetTableRecords("SETG"); } catch { setgRows = []; }
        var targets = new List<(int index, SlotPositionUpdate pos)>();
        for (int i = 0; i < setp.Count; i++)
        {
            if (Convert.ToInt32(setp[i].GetValueOrDefault("SETL", -1)) != setlId) continue;
            int slot = Convert.ToInt32(setp[i].GetValueOrDefault("tabo", 1)) - 1;
            var pos = positions.FirstOrDefault(p => p.Slot == slot);
            if (pos == null) continue;
            if (pos.X is < 0 or > 180 || pos.Y is < 0 or > 255)
                return (0, 0, $"slot {slot}: diagram position ({pos.X}, {pos.Y}) is outside the playbook art area (x 0-180).");
            float dxYards = (pos.X - Convert.ToInt32(setp[i]["artx"])) * Playbook.FormationShift.YardsPerArtX;
            int setpId = Convert.ToInt32(setp[i].GetValueOrDefault("SETP", -1));
            foreach (var g in setgRows.Where(g => Convert.ToInt32(g.GetValueOrDefault("SETP", -2)) == setpId))
            {
                float x = BitConverter.Int32BitsToSingle(Convert.ToInt32(g["x___"])) + dxYards;
                if (Math.Abs(x) > FieldHalfWidthYards)
                    return (0, 0, $"slot {slot}: this move puts the player at {x:0.0} yd in formation variant {g.GetValueOrDefault("SGF_")} (personnel group), off the field (max ±{FieldHalfWidthYards} yd). Move less.");
            }
            targets.Add((i, pos));
        }
        foreach (var (i, pos) in targets)
        {
            setg += ApplyFormationDelta(api, i, pos.X, pos.Y, offense);
            updated++;
        }
        if (updated > 0) api.CompactAndSave();
        api.Close();
        return (updated, setg, null);
    }

    /// <summary>Formation families (PBFM) with their sets (PBST -> SETL) and slot positions.</summary>
    public List<FormationFamilyInfo> GetFormationSets(int entryIndex)
    {
        if (!IsAvailable) return [];
        var entries = GetCachedEntries();
        if (entryIndex < 0 || entryIndex >= entries.Count) return [];
        var tmp = Path.Combine(_tempDir, $"sets_{entryIndex}_{DateTime.Now.Ticks}.db");
        File.WriteAllBytes(tmp, entries[entryIndex].Data);
        try { return GetFormationSetsFromDb(tmp); }
        finally { try { File.Delete(tmp); } catch { } }
    }

    internal static List<FormationFamilyInfo> GetFormationSetsFromDb(string dbPath)
    {
        lock (Playbook.TdbGate.Lock) return GetFormationSetsFromDbUnlocked(dbPath);
    }

    static List<FormationFamilyInfo> GetFormationSetsFromDbUnlocked(string dbPath)
    {
        using var api = MaddenAPI.Open(dbPath);
        int I(Dictionary<string, object> r, string f) => Convert.ToInt32(r.GetValueOrDefault(f, -1));
        var pbfm = api.GetTableRecords("PBFM");
        var pbst = api.GetTableRecords("PBST");
        var setl = api.GetTableRecords("SETL").GroupBy(r => I(r, "SETL")).ToDictionary(g => g.Key, g => g.First());
        var setp = api.GetTableRecords("SETP");
        var playsBySetl = api.GetTableRecords("PLYL").GroupBy(r => I(r, "SETL")).ToDictionary(g => g.Key, g => g.Count());
        return pbfm.OrderBy(f => I(f, "ord_")).Select(f => new FormationFamilyInfo
        {
            FormationId = I(f, "PBFM"),
            Name = f.GetValueOrDefault("name")?.ToString() ?? "",
            Sets = pbst.Where(st => I(st, "PBFM") == I(f, "PBFM")).OrderBy(st => I(st, "ord_")).Select(st =>
            {
                int id = I(st, "SETL");
                return new FormationSetInfo
                {
                    SetlId = id,
                    Name = setl.TryGetValue(id, out var sl) ? sl.GetValueOrDefault("name")?.ToString() ?? "" : "",
                    PlayCount = playsBySetl.GetValueOrDefault(id, 0),
                    Positions = setp.Where(p => I(p, "SETL") == id).OrderBy(p => I(p, "tabo")).Select(p => new SlotPositionInfo
                    {
                        Slot = I(p, "tabo") - 1,
                        X = I(p, "artx"),
                        Y = I(p, "arty"),
                        Epos = I(p, "EPos"),
                        Dpos = I(p, "DPos")
                    }).ToList()
                };
            }).ToList()
        }).ToList();
    }

    public PlaybookOperationResult UpdateFormationPositions(int entryIndex, int formationId, List<SlotPositionUpdate> positions)
    {
        if (!IsAvailable)
            return new PlaybookOperationResult { Success = false, Error = "GAMEDATA.dat not found" };

        try
        {
            EnsurePlaygroundCopy();
            var entries = TerfReader.Read(WorkingPath);

            if (entryIndex < 0 || entryIndex >= entries.Count)
                return new PlaybookOperationResult { Success = false, Error = $"Entry index {entryIndex} out of range" };

            var entry = entries[entryIndex];
            if (entry.Data.Length < 2 || entry.Data[0] != 'D' || entry.Data[1] != 'B')
                return new PlaybookOperationResult { Success = false, Error = "Entry is not a valid TDB file" };

            var tempFile = Path.Combine(_tempDir, $"formation_pos_{entryIndex}_{DateTime.Now.Ticks}.db");
            File.WriteAllBytes(tempFile, entry.Data);

            int updatedCount = 0, setgCount = 0;
            bool? offense = null;
            try
            {
                using var api = MaddenAPI.Open(tempFile);

                // Find the SETL ID for this formation
                var formations = api.GetTableRecords("PBFM");
                int setlId = -1;
                foreach (var fm in formations)
                {
                    var formId = Convert.ToInt32(fm.GetValueOrDefault("PBFM", fm.GetValueOrDefault("pbfm", 0)));
                    if (formId == formationId)
                    {
                        setlId = Convert.ToInt32(fm.GetValueOrDefault("SETL", fm.GetValueOrDefault("setl", 0)));
                        break;
                    }
                }

                if (setlId < 0)
                    return new PlaybookOperationResult { Success = false, Error = $"Formation {formationId} not found" };

                // Find and update SETP records for this SETL
                var setpRecords = api.GetTableRecords("SETP");
                for (int i = 0; i < setpRecords.Count; i++)
                {
                    var recordSetlId = Convert.ToInt32(setpRecords[i].GetValueOrDefault("SETL", setpRecords[i].GetValueOrDefault("setl", 0)));
                    if (recordSetlId != setlId) continue;

                    var tabo = Convert.ToInt32(setpRecords[i].GetValueOrDefault("tabo", setpRecords[i].GetValueOrDefault("TABO", 1)));
                    var slot = tabo - 1;  // Convert to 0-indexed

                    // Find matching position update
                    var posUpdate = positions.FirstOrDefault(p => p.Slot == slot);
                    if (posUpdate != null)
                    {
                        offense ??= IsOffensiveFormation(api, setlId);
                        setgCount += ApplyFormationDelta(api, i, posUpdate.X, posUpdate.Y, offense.Value);
                        updatedCount++;
                    }
                }

                api.CompactAndSave();
                api.Close();

                // Read back and update entry
                var modifiedData = File.ReadAllBytes(tempFile);
                entries[entryIndex] = entry with { Data = modifiedData };
                TerfWriter.Write(WorkingPath, entries, _originalSourcePath);
                ClearCache();

                return new PlaybookOperationResult
                {
                    Success = true,
                    Message = $"Updated {updatedCount} slot position(s) for formation {formationId} ({setgCount} on-field position row(s))"
                };
            }
            finally
            {
                try { File.Delete(tempFile); } catch { }
            }
        }
        catch (Exception ex)
        {
            return new PlaybookOperationResult { Success = false, Error = ex.Message };
        }
    }

    /// <summary>
    /// Reassigns plays to use a different formation.
    /// Updates the PBFM reference in PLYL records.
    /// </summary>
    public PlaybookOperationResult ReassignPlaysToFormation(int entryIndex, List<int> playIds, int newFormationId)
    {
        if (!IsAvailable)
            return new PlaybookOperationResult { Success = false, Error = "GAMEDATA.dat not found" };

        if (playIds.Count == 0)
            return new PlaybookOperationResult { Success = true, Message = "No plays to reassign" };

        try
        {
            EnsurePlaygroundCopy();
            var entries = TerfReader.Read(WorkingPath);

            if (entryIndex < 0 || entryIndex >= entries.Count)
                return new PlaybookOperationResult { Success = false, Error = $"Entry index {entryIndex} out of range" };

            var entry = entries[entryIndex];
            if (entry.Data.Length < 2 || entry.Data[0] != 'D' || entry.Data[1] != 'B')
                return new PlaybookOperationResult { Success = false, Error = "Entry is not a valid TDB file" };

            var tempFile = Path.Combine(_tempDir, $"play_reassign_{entryIndex}_{DateTime.Now.Ticks}.db");
            File.WriteAllBytes(tempFile, entry.Data);

            int updatedCount = 0;
            try
            {
                using var api = MaddenAPI.Open(tempFile);

                // Verify formation exists
                var formations = api.GetTableRecords("PBFM");
                bool formationExists = formations.Any(fm =>
                    Convert.ToInt32(fm.GetValueOrDefault("PBFM", fm.GetValueOrDefault("pbfm", 0))) == newFormationId);

                if (!formationExists)
                    return new PlaybookOperationResult { Success = false, Error = $"Formation {newFormationId} not found" };

                // Update plays
                var plays = api.GetTableRecords("PLYL");
                var playIdSet = new HashSet<int>(playIds);

                for (int i = 0; i < plays.Count; i++)
                {
                    var playId = Convert.ToInt32(plays[i].GetValueOrDefault("PLYL", plays[i].GetValueOrDefault("plyl", 0)));
                    if (playIdSet.Contains(playId))
                    {
                        api.SetFieldValue("PLYL", "PBFM", i, newFormationId);
                        updatedCount++;
                    }
                }

                api.CompactAndSave();
                api.Close();

                var modifiedData = File.ReadAllBytes(tempFile);
                entries[entryIndex] = entry with { Data = modifiedData };
                TerfWriter.Write(WorkingPath, entries, _originalSourcePath);
                ClearCache();

                return new PlaybookOperationResult
                {
                    Success = true,
                    Message = $"Reassigned {updatedCount} play(s) to formation {newFormationId}"
                };
            }
            finally
            {
                try { File.Delete(tempFile); } catch { }
            }
        }
        catch (Exception ex)
        {
            return new PlaybookOperationResult { Success = false, Error = ex.Message };
        }
    }

    /// <summary>
    /// Updates multiple routes in a playbook at once.
    /// Uses session copy for edits (copy-on-write pattern).
    /// </summary>
    public RouteUpdateResult UpdateRoutes(int entryIndex, List<RouteChange> changes, bool artlOnly = false)
    {
        if (!IsAvailable)
            return new RouteUpdateResult { Success = false, Error = "GAMEDATA.dat not found" };

        if (changes.Count == 0)
            return new RouteUpdateResult { Success = true, Message = "No changes to apply" };

        try
        {
            // Ensure we have a session copy for editing
            EnsureSessionCopy();

            // Read TERF archive from working path (session copy)
            var entries = TerfReader.Read(WorkingPath);

            if (entryIndex < 0 || entryIndex >= entries.Count)
                return new RouteUpdateResult { Success = false, Error = $"Entry {entryIndex} not found" };

            var entry = entries[entryIndex];

            if (entry.Data.Length < 2 || entry.Data[0] != 'D' || entry.Data[1] != 'B')
                return new RouteUpdateResult { Success = false, Error = "Entry is not valid TDB data" };

            var tempFile = Path.Combine(_tempDir, $"playbook_edit_{entryIndex}_{DateTime.Now.Ticks}.db");
            File.WriteAllBytes(tempFile, entry.Data);

            int updatedCount = 0;
            int clonedArtlCount = 0;
            int clonedPsalCount = 0;
            try
            {
                using var api = MaddenAPI.Open(tempFile);

                // Get PLYS, ARTL, PSAL, and PLYL records
                var plysRecords = api.GetTableRecords("PLYS");
                var artlRecords = api.GetTableRecords("ARTL");
                var psalRecords = api.GetTableRecords("PSAL");
                var plylRecords = api.GetTableRecords("PLYL");

                // Build PLYS lookup maps: (playId, slot) -> ARTL ID and PSAL ID
                var plysArtlLookup = new Dictionary<(int playId, int slot), int>();
                var plysPsalLookup = new Dictionary<(int playId, int slot), int>();
                foreach (var plys in plysRecords)
                {
                    var plylId = Convert.ToInt32(plys.GetValueOrDefault("PLYL", -1));
                    var poso = Convert.ToInt32(plys.GetValueOrDefault("poso", -1));
                    var artlId = Convert.ToInt32(plys.GetValueOrDefault("ARTL", -1));
                    var psalId = Convert.ToInt32(plys.GetValueOrDefault("PSAL", -1));
                    if (plylId >= 0 && poso >= 0)
                    {
                        if (artlId >= 0)
                            plysArtlLookup[(plylId, poso)] = artlId;
                        if (psalId >= 0)
                            plysPsalLookup[(plylId, poso)] = psalId;
                    }
                }

                // Build ARTL index lookup: ARTL ID -> record index
                var artlIndexLookup = new Dictionary<int, int>();
                int maxArtlId = 0;
                for (int i = 0; i < artlRecords.Count; i++)
                {
                    var artlId = Convert.ToInt32(artlRecords[i].GetValueOrDefault("ARTL", -1));
                    if (artlId >= 0)
                    {
                        artlIndexLookup[artlId] = i;
                        if (artlId > maxArtlId) maxArtlId = artlId;
                    }
                }

                // Build PSAL index lookup: PSAL ID -> list of record indices (multi-step)
                var psalIndexLookup = new Dictionary<int, List<int>>();
                int maxPsalId = 0;
                for (int i = 0; i < psalRecords.Count; i++)
                {
                    var psalId = Convert.ToInt32(psalRecords[i].GetValueOrDefault("PSAL", -1));
                    if (psalId >= 0)
                    {
                        if (!psalIndexLookup.ContainsKey(psalId))
                            psalIndexLookup[psalId] = new List<int>();
                        psalIndexLookup[psalId].Add(i);
                        if (psalId > maxPsalId) maxPsalId = psalId;
                    }
                }

                // Count references per ARTL ID (across different plays)
                var artlRefPlays = new Dictionary<int, HashSet<int>>();
                foreach (var plys in plysRecords)
                {
                    var plylId = Convert.ToInt32(plys.GetValueOrDefault("PLYL", -1));
                    var artlId = Convert.ToInt32(plys.GetValueOrDefault("ARTL", -1));
                    if (artlId > 0 && plylId >= 0)
                    {
                        if (!artlRefPlays.ContainsKey(artlId))
                            artlRefPlays[artlId] = new HashSet<int>();
                        artlRefPlays[artlId].Add(plylId);
                    }
                }

                // Count references per PSAL ID (across different plays)
                var psalRefPlays = new Dictionary<int, HashSet<int>>();
                foreach (var plys in plysRecords)
                {
                    var plylId = Convert.ToInt32(plys.GetValueOrDefault("PLYL", -1));
                    var psalId = Convert.ToInt32(plys.GetValueOrDefault("PSAL", -1));
                    if (psalId > 0 && plylId >= 0)
                    {
                        if (!psalRefPlays.ContainsKey(psalId))
                            psalRefPlays[psalId] = new HashSet<int>();
                        psalRefPlays[psalId].Add(plylId);
                    }
                }

                // Get field names for cloning
                var artlFieldNames = api.GetFieldSchemas("ARTL").Select(f => f.Name).ToList();
                var psalFieldNames = api.GetFieldSchemas("PSAL").Select(f => f.Name).ToList();

                // Build play type lookup: PLYL ID -> PLYT (play type)
                // Run plays (PLYT=12,13,14,15,19) need code=47; pass plays (PLYT=3,4) need code=19
                var playTypeLookup = new Dictionary<int, int>();
                foreach (var plyl in plylRecords)
                {
                    var plylId = Convert.ToInt32(plyl.GetValueOrDefault("PLYL", -1));
                    var plyt = Convert.ToInt32(plyl.GetValueOrDefault("PLYT", 0));
                    if (plylId >= 0)
                        playTypeLookup[plylId] = plyt;
                }

                // Apply each change — modify BOTH ARTL (visual) AND PSAL (execution)
                var routeErrors = new List<string>();
                var rejectedSlots = new List<RouteSlotRef>();
                foreach (var change in changes)
                {
                    if (!plysArtlLookup.TryGetValue((change.PlayId, change.SlotIndex), out var artlId))
                        continue;

                    if (!artlIndexLookup.TryGetValue(artlId, out var artlRecordIndex))
                        continue;

                    // ARTL value ranges (ay/av/at are signed bytes in the game): reject before writing.
                    var rangeError = Playbook.RouteStepBuilder.ArtlRangeError(Playbook.RouteStepBuilder.ToAbsolute(change.RoutePoints));
                    if (rangeError != null)
                    {
                        routeErrors.Add($"Play {change.PlayId} slot {change.SlotIndex}: {rangeError}.");
                        rejectedSlots.Add(new RouteSlotRef(change.PlayId, change.SlotIndex));
                        continue;
                    }

                    // Work out the PSAL steps first: a route the game can't hold is rejected
                    // before anything (ARTL or PSAL) is written for it.
                    List<PsalStep>? plannedSteps = null;
                    if (!artlOnly && plysPsalLookup.TryGetValue((change.PlayId, change.SlotIndex), out var plannedPsalId) && plannedPsalId > 0)
                    {
                        int plannedPlyt = playTypeLookup.GetValueOrDefault(change.PlayId, 3);
                        bool plannedRun = plannedPlyt >= 12 && plannedPlyt <= 19;
                        var derived = DeriveExecutionSteps(change.RoutePoints, plannedRun);
                        int preserved = plannedRun ? CountPreservedPreSnapSteps(api, psalIndexLookup, plannedPsalId) : 0;
                        plannedSteps = Playbook.RouteStepBuilder.FitToGameLimit(preserved, derived);
                        if (plannedSteps == null)
                        {
                            int needed = preserved + derived.Count;
                            routeErrors.Add($"Play {change.PlayId} slot {change.SlotIndex}: route needs {needed} game steps; " +
                                            $"Madden reads at most {Playbook.RouteStepBuilder.MaxSteps}. Remove {needed - Playbook.RouteStepBuilder.MaxSteps} point(s).");
                            rejectedSlots.Add(new RouteSlotRef(change.PlayId, change.SlotIndex));
                            continue;
                        }
                    }

                    // --- ARTL cloning (visual diagram data) ---
                    bool artlShared = artlRefPlays.TryGetValue(artlId, out var artlRefSet) && artlRefSet.Count > 1;
                    if (artlShared)
                    {
                        int newRecordIndex = api.AddRecord("ARTL");
                        int newArtlId = ++maxArtlId;

                        CopyTableRecord(api, "ARTL", artlFieldNames, artlRecordIndex, newRecordIndex);
                        api.SetFieldValue("ARTL", "ARTL", newRecordIndex, newArtlId);

                        UpdatePlysField(api, plysRecords, change.PlayId, change.SlotIndex, "ARTL", newArtlId);

                        artlRecordIndex = newRecordIndex;
                        artlIndexLookup[newArtlId] = newRecordIndex;
                        clonedArtlCount++;
                    }

                    // Update ARTL fields — support up to 10 route nodes
                    int segmentCount = Math.Min(change.RoutePoints.Count, 10);
                    api.SetFieldValue("ARTL", "acnt", artlRecordIndex, segmentCount);

                    // The UI sends relative steps; ARTL stores positions from the player's start.
                    var artlPoints = Playbook.RouteStepBuilder.ToAbsolute(change.RoutePoints);
                    for (int i = 0; i < 10; i++)
                    {
                        var suffix = (i + 1).ToString("D2");
                        if (i < artlPoints.Count)
                        {
                            var pt = artlPoints[i];
                            api.SetFieldValue("ARTL", $"ax{suffix}", artlRecordIndex, pt.XOffset);
                            api.SetFieldValue("ARTL", $"ay{suffix}", artlRecordIndex, pt.YOffset);
                            api.SetFieldValue("ARTL", $"sp{suffix}", artlRecordIndex, 15);  // 15 = normal route drawing
                            api.SetFieldValue("ARTL", $"au{suffix}", artlRecordIndex, pt.ControlU);
                            api.SetFieldValue("ARTL", $"av{suffix}", artlRecordIndex, pt.ControlV);
                            // ct: 0=intermediate continue, 2=final endpoint with arrow
                            int ctValue = (i == change.RoutePoints.Count - 1) ? 2 : 0;
                            api.SetFieldValue("ARTL", $"ct{suffix}", artlRecordIndex, ctValue);
                            api.SetFieldValue("ARTL", $"at{suffix}", artlRecordIndex, pt.CurveType);
                            api.SetFieldValue("ARTL", $"lt{suffix}", artlRecordIndex, pt.LookType);
                            api.SetFieldValue("ARTL", $"ls{suffix}", artlRecordIndex, 0);  // 0 = primary route
                        }
                        else
                        {
                            api.SetFieldValue("ARTL", $"ax{suffix}", artlRecordIndex, 0);
                            api.SetFieldValue("ARTL", $"ay{suffix}", artlRecordIndex, 0);
                            api.SetFieldValue("ARTL", $"sp{suffix}", artlRecordIndex, 0);
                            api.SetFieldValue("ARTL", $"au{suffix}", artlRecordIndex, 0);
                            api.SetFieldValue("ARTL", $"av{suffix}", artlRecordIndex, 0);
                            api.SetFieldValue("ARTL", $"ct{suffix}", artlRecordIndex, 0);
                            api.SetFieldValue("ARTL", $"at{suffix}", artlRecordIndex, 0);
                            api.SetFieldValue("ARTL", $"lt{suffix}", artlRecordIndex, 0);
                            api.SetFieldValue("ARTL", $"ls{suffix}", artlRecordIndex, 0);
                        }
                    }

                    // --- PSAL modification (execution data) ---
                    // Skip PSAL when artlOnly=true (preserves original handoff/motion codes for run plays)
                    if (!artlOnly && plysPsalLookup.TryGetValue((change.PlayId, change.SlotIndex), out var psalId) && psalId > 0)
                    {
                        // Clone shared PSAL records before modifying
                        bool psalShared = psalRefPlays.TryGetValue(psalId, out var psalRefSet) && psalRefSet.Count > 1;
                        int newPsalId = psalId;

                        if (psalShared)
                        {
                            newPsalId = ++maxPsalId;
                            // Clone all existing steps for this PSAL ID
                            if (psalIndexLookup.TryGetValue(psalId, out var existingStepIndices))
                            {
                                var newStepIndices = new List<int>();
                                foreach (var srcIdx in existingStepIndices)
                                {
                                    int newIdx = api.AddRecord("PSAL");
                                    CopyTableRecord(api, "PSAL", psalFieldNames, srcIdx, newIdx);
                                    api.SetFieldValue("PSAL", "PSAL", newIdx, newPsalId);
                                    newStepIndices.Add(newIdx);
                                }
                                psalIndexLookup[newPsalId] = newStepIndices;
                            }

                            UpdatePlysField(api, plysRecords, change.PlayId, change.SlotIndex, "PSAL", newPsalId);
                            clonedPsalCount++;
                        }

                        // Derive PSAL execution steps from RoutePoints
                        // Run plays (PLYT 12-19) use code=47; pass plays use code=19
                        int plyt = playTypeLookup.GetValueOrDefault(change.PlayId, 3);
                        bool isRunPlay = plyt >= 12 && plyt <= 19;
                        var executionSteps = plannedSteps ?? DeriveExecutionSteps(change.RoutePoints, isRunPlay);

                        // Get the record indices for this PSAL ID
                        if (psalIndexLookup.TryGetValue(newPsalId, out var stepIndices))
                        {
                            // Sort step indices by their step number for ordered access
                            var sortedSteps = stepIndices
                                .Select(idx => (Index: idx, Step: Convert.ToInt32(api.GetFieldValue("PSAL", "step", idx))))
                                .OrderBy(x => x.Step)
                                .ToList();

                            // For run plays, identify pre-snap codes that must be preserved.
                            // Codes 52 (shift/motion), 27 (pre-snap alignment), and similar
                            // position the ball carrier for the handoff — destroying these breaks the play.
                            // We keep all pre-snap steps, then replace from the first post-snap step onward.
                            // Pre-snap codes: 52, 27. Post-snap codes: 1, 47, 3, 33, 255, etc.
                            int preserveCount = 0;
                            if (isRunPlay)
                            {
                                var preSnapCodes = new HashSet<int> { 52, 27 };
                                for (int i = 0; i < sortedSteps.Count; i++)
                                {
                                    int code = Convert.ToInt32(api.GetFieldValue("PSAL", "code", sortedSteps[i].Index));
                                    if (preSnapCodes.Contains(code))
                                        preserveCount = i + 1;
                                    else
                                        break; // First non-pre-snap code = start replacing here
                                }
                            }

                            // Write: preserved pre-snap steps + new execution steps
                            int totalSteps = preserveCount + executionSteps.Count;
                            for (int i = 0; i < totalSteps; i++)
                            {
                                int recordIdx;
                                if (i < sortedSteps.Count)
                                {
                                    recordIdx = sortedSteps[i].Index;
                                }
                                else
                                {
                                    // Need more records — add new ones
                                    recordIdx = api.AddRecord("PSAL");
                                    api.SetFieldValue("PSAL", "PSAL", recordIdx, newPsalId);
                                }

                                if (i < preserveCount)
                                {
                                    // Keep this pre-snap step as-is, just ensure step number is correct
                                    api.SetFieldValue("PSAL", "step", recordIdx, i);
                                    // Update direction angle on pre-snap codes to match new route
                                    int existingCode = Convert.ToInt32(api.GetFieldValue("PSAL", "code", recordIdx));
                                    var newAngle = Playbook.RouteStepBuilder.FirstMoveAngle(executionSteps);
                                    if ((existingCode == 52 || existingCode == 27) && newAngle.HasValue)
                                        api.SetFieldValue("PSAL", "val2", recordIdx, newAngle.Value);
                                }
                                else
                                {
                                    // Write new execution step
                                    var step = executionSteps[i - preserveCount];
                                    api.SetFieldValue("PSAL", "step", recordIdx, i);
                                    api.SetFieldValue("PSAL", "code", recordIdx, step.Code);
                                    api.SetFieldValue("PSAL", "val1", recordIdx, step.Val1);
                                    api.SetFieldValue("PSAL", "val2", recordIdx, step.Val2);
                                    api.SetFieldValue("PSAL", "val3", recordIdx, step.Val3);
                                }
                            }

                            // Zero out excess steps if original had more steps than we need
                            for (int i = totalSteps; i < sortedSteps.Count; i++)
                            {
                                // Write a terminator to unused slots
                                api.SetFieldValue("PSAL", "step", sortedSteps[i].Index, i);
                                api.SetFieldValue("PSAL", "code", sortedSteps[i].Index, 255);
                                api.SetFieldValue("PSAL", "val1", sortedSteps[i].Index, 0);
                                api.SetFieldValue("PSAL", "val2", sortedSteps[i].Index, 0);
                                api.SetFieldValue("PSAL", "val3", sortedSteps[i].Index, 0);
                            }

                            Console.WriteLine($"[UpdateRoutes] Play {change.PlayId} slot {change.SlotIndex}: " +
                                $"preserved {preserveCount} pre-snap steps, wrote {executionSteps.Count} execution steps " +
                                $"(PSAL ID={newPsalId})");
                        }
                    }

                    // Record this modification for tracking
                    _sessionModifications.Add(new ModificationRecord
                    {
                        EntryIndex = entryIndex,
                        PlaybookName = GetPlaybookNameForEntry(entryIndex),
                        PlayId = change.PlayId,
                        PlayName = GetPlayNameById(change.PlayId, plylRecords),
                        SlotIndex = change.SlotIndex,
                        Timestamp = DateTime.Now
                    });

                    updatedCount++;
                }

                api.CompactAndSave();
                api.Close();

                var modifiedData = File.ReadAllBytes(tempFile);
                entries[entryIndex] = entry with { Data = modifiedData };

                // Write to session copy (not original)
                TerfWriter.Write(WorkingPath, entries, _originalSourcePath);
                _cachedEntries = null;

                var parts = new List<string> { $"Updated {updatedCount} route(s)" };
                if (clonedArtlCount > 0) parts.Add($"cloned {clonedArtlCount} shared ARTL record(s)");
                if (clonedPsalCount > 0) parts.Add($"cloned {clonedPsalCount} shared PSAL record(s)");

                if (routeErrors.Count > 0) parts.Add($"rejected {routeErrors.Count} route(s)");

                return new RouteUpdateResult
                {
                    Success = updatedCount > 0 || routeErrors.Count == 0,
                    Message = string.Join(", ", parts),
                    Error = routeErrors.Count > 0 ? string.Join(" ", routeErrors) : null,
                    UpdatedCount = updatedCount,
                    Errors = routeErrors,
                    RejectedSlots = rejectedSlots
                };
            }
            finally
            {
                try { File.Delete(tempFile); } catch { }
            }
        }
        catch (Exception ex)
        {
            return new RouteUpdateResult { Success = false, Error = ex.Message };
        }
    }

    /// <summary>
    /// Derives PSAL execution steps from ARTL RoutePoints.
    /// Maps visual route data to AI execution commands the game engine processes.
    /// PSAL encoding (verified against Bears Offensive entry 40 — hundreds of ARTL↔PSAL pairs):
    ///   code=19 (receiver route move): val1=distance, val2=angle (0=hard RIGHT, 32=straight, 64=hard LEFT), val3=254
    ///   code=47 (rush/carry move):     val1=distance, val2=angle (same scale as code 19), val3=254
    ///   code=20 (cut/break):           val1=direction (1=right, 2=left), val2=sharpness, val3=0
    ///   code=21 (look for ball):       all zeros — pass plays only
    ///   code=33 (block/hold):          all zeros — used as run play terminator
    ///   code=255 (terminator):         all zeros
    /// Run plays use code=47 for ball carrier movement; code=19 is for pass receivers only.
    /// </summary>
    /// <summary>
    /// Moves one formation slot (SETP row) to a new diagram position and carries the move into
    /// the game's other position sets: SETP fmtx/fmty and every SETG variant row (on-field yards).
    /// Returns the number of SETG rows changed.
    /// </summary>
    /// <summary>
    /// True when a formation (SETL) is offensive: its players line up behind the ball, so the average SETG
    /// y (yards, negative = backfield) is below zero. The game decides this from play context
    /// (RouteEdit_IsOffensivePlay); the data is equivalent and available to the editor.
    /// </summary>
    internal static bool IsOffensiveFormation(MaddenAPI api, int setl)
    {
        var setpIds = new HashSet<int>();
        var setp = api.GetTableRecords("SETP");
        foreach (var r in setp)
            if (Convert.ToInt32(r.GetValueOrDefault("SETL", -1)) == setl)
                setpIds.Add(Convert.ToInt32(r.GetValueOrDefault("SETP", -1)));
        double sum = 0; int n = 0;
        try
        {
            foreach (var g in api.GetTableRecords("SETG"))
                if (setpIds.Contains(Convert.ToInt32(g.GetValueOrDefault("SETP", -1))))
                {
                    sum += BitConverter.Int32BitsToSingle(Convert.ToInt32(g["y___"])); n++;
                }
        }
        catch { }
        return n == 0 || sum / n < 0;
    }

    internal static int ApplyFormationDelta(MaddenAPI api, int setpIndex, int newArtX, int newArtY, bool offense = true)
    {
        int dx = newArtX - api.GetFieldValue("SETP", "artx", setpIndex);
        int dy = newArtY - api.GetFieldValue("SETP", "arty", setpIndex);
        if (dx == 0 && dy == 0) return 0;

        api.SetFieldValue("SETP", "artx", setpIndex, newArtX);
        api.SetFieldValue("SETP", "arty", setpIndex, newArtY);

        int setpId = api.GetFieldValue("SETP", "SETP", setpIndex);
        int changed = 0, sub0 = -1, sub0Sgf = int.MaxValue, sub0X = 0, sub0Y = 0;
        List<Dictionary<string, object>> setg;
        try { setg = api.GetTableRecords("SETG"); } catch { setg = []; }
        for (int g = 0; g < setg.Count; g++)
        {
            if (Convert.ToInt32(setg[g].GetValueOrDefault("SETP", -1)) != setpId) continue;
            var (x, y, fx, fy) = Playbook.FormationShift.ShiftSetg(
                api.GetFieldValue("SETG", "x___", g), api.GetFieldValue("SETG", "y___", g),
                api.GetFieldValue("SETG", "fx__", g), api.GetFieldValue("SETG", "fy__", g), dx, dy);
            api.SetFieldValue("SETG", "x___", g, x);
            api.SetFieldValue("SETG", "y___", g, y);
            api.SetFieldValue("SETG", "fx__", g, fx);
            api.SetFieldValue("SETG", "fy__", g, fy);
            int sgf = Convert.ToInt32(setg[g].GetValueOrDefault("SGF_", int.MaxValue));
            if (sub0 < 0 || sgf < sub0Sgf) { sub0 = g; sub0Sgf = sgf; sub0X = x; sub0Y = y; }
            changed++;
        }

        // fmtx/fmty: the game derives them from sub-formation 0 (lowest SGF_) with its own formulas.
        if (sub0 >= 0)
        {
            var (fmtx, fmty) = Playbook.FormationShift.FmFromYards(
                BitConverter.Int32BitsToSingle(sub0X), BitConverter.Int32BitsToSingle(sub0Y), offense);
            api.SetFieldValue("SETP", "fmtx", setpIndex, fmtx);
            api.SetFieldValue("SETP", "fmty", setpIndex, fmty);
        }
        else
        {
            // no SETG rows: fall back to scaling the drag
            api.SetFieldValue("SETP", "fmtx", setpIndex,
                Playbook.FormationShift.ShiftFmt(api.GetFieldValue("SETP", "fmtx", setpIndex), dx, Playbook.FormationShift.FmtPerArtX));
            api.SetFieldValue("SETP", "fmty", setpIndex,
                Playbook.FormationShift.ShiftFmt(api.GetFieldValue("SETP", "fmty", setpIndex), dy, Playbook.FormationShift.FmtPerArtY));
        }
        return changed;
    }

    /// <summary>
    /// Number of leading pre-snap steps (codes 52, 27) in a PSAL script that UpdateRoutes keeps.
    /// </summary>
    private static int CountPreservedPreSnapSteps(MaddenAPI api, Dictionary<int, List<int>> psalIndexLookup, int psalId)
    {
        if (!psalIndexLookup.TryGetValue(psalId, out var indices)) return 0;
        int count = 0;
        foreach (var idx in indices.OrderBy(i => Convert.ToInt32(api.GetFieldValue("PSAL", "step", i))))
        {
            int code = Convert.ToInt32(api.GetFieldValue("PSAL", "code", idx));
            if (code != 52 && code != 27) break;
            count++;
        }
        return count;
    }

    private static List<PsalStep> DeriveExecutionSteps(List<RoutePoint> routePoints, bool isRunPlay = false)
        => Playbook.RouteStepBuilder.Build(routePoints, isRunPlay);

    /// <summary>
    /// Copies all fields from one record to another within a table (for cloning shared records).
    /// </summary>
    private static void CopyTableRecord(MaddenAPI api, string tableName, List<string> fieldNames, int sourceIndex, int destIndex)
    {
        foreach (var fieldName in fieldNames)
        {
            try
            {
                int value = api.GetFieldValue(tableName, fieldName, sourceIndex);
                api.SetFieldValue(tableName, fieldName, destIndex, value);
            }
            catch
            {
                // Skip fields that can't be read/written (e.g. string fields if any)
            }
        }
    }

    /// <summary>
    /// Updates a field in the PLYS record for a specific play+slot.
    /// Used for repointing ARTL or PSAL references after cloning.
    /// </summary>
    private static void UpdatePlysField(MaddenAPI api, List<Dictionary<string, object>> plysRecords,
        int playId, int slotIndex, string fieldName, int newValue)
    {
        for (int i = 0; i < plysRecords.Count; i++)
        {
            var plylId = Convert.ToInt32(plysRecords[i].GetValueOrDefault("PLYL", -1));
            var poso = Convert.ToInt32(plysRecords[i].GetValueOrDefault("poso", -1));
            if (plylId == playId && poso == slotIndex)
            {
                api.SetFieldValue("PLYS", fieldName, i, newValue);
                return;
            }
        }
    }

    /// <summary>
    /// Updates play fields (name, type) in a playbook entry.
    /// Follows the same EnsureSessionCopy → extract → edit → write-back pattern as UpdateRoutes.
    /// </summary>
    public PlaybookOperationResult UpdatePlayFields(int entryIndex, List<PlayFieldChange> changes)
    {
        if (!IsAvailable)
            return new PlaybookOperationResult { Success = false, Error = "GAMEDATA.dat not found" };

        if (changes.Count == 0)
            return new PlaybookOperationResult { Success = true, Message = "No changes to apply" };

        try
        {
            EnsureSessionCopy();
            var entries = TerfReader.Read(WorkingPath);

            if (entryIndex < 0 || entryIndex >= entries.Count)
                return new PlaybookOperationResult { Success = false, Error = $"Entry {entryIndex} not found" };

            var entry = entries[entryIndex];
            if (entry.Data.Length < 2 || entry.Data[0] != 'D' || entry.Data[1] != 'B')
                return new PlaybookOperationResult { Success = false, Error = "Entry is not valid TDB data" };

            var tempFile = Path.Combine(_tempDir, $"play_fields_{entryIndex}_{DateTime.Now.Ticks}.db");
            File.WriteAllBytes(tempFile, entry.Data);

            int updatedCount = 0;
            try
            {
                using var api = MaddenAPI.Open(tempFile);
                var plylRecords = api.GetTableRecords("PLYL");

                // Build PLYL ID -> record index lookup
                var plylIndexById = new Dictionary<int, int>();
                for (int i = 0; i < plylRecords.Count; i++)
                {
                    var id = Convert.ToInt32(plylRecords[i].GetValueOrDefault("PLYL", plylRecords[i].GetValueOrDefault("plyl", -1)));
                    if (id >= 0)
                        plylIndexById[id] = i;
                }

                // Build PBPL PLYL -> record index lookup (PBPL.name is what the game displays)
                var pbplRecords = api.GetTableRecords("PBPL");
                var pbplIndexByPlyl = new Dictionary<int, List<int>>();
                for (int i = 0; i < pbplRecords.Count; i++)
                {
                    var plylId = Convert.ToInt32(pbplRecords[i].GetValueOrDefault("PLYL", -1));
                    if (plylId >= 0)
                    {
                        if (!pbplIndexByPlyl.ContainsKey(plylId))
                            pbplIndexByPlyl[plylId] = new List<int>();
                        pbplIndexByPlyl[plylId].Add(i);
                    }
                }

                foreach (var change in changes)
                {
                    if (!plylIndexById.TryGetValue(change.PlayId, out var recordIndex))
                        continue;

                    if (change.Name != null)
                    {
                        // Update both PLYL.name (internal) and PBPL.name (game display)
                        api.SetFieldValue("PLYL", "name", recordIndex, change.Name);
                        if (pbplIndexByPlyl.TryGetValue(change.PlayId, out var pbplIndices))
                        {
                            foreach (var pbplIdx in pbplIndices)
                                api.SetFieldValue("PBPL", "name", pbplIdx, change.Name);
                        }
                        updatedCount++;
                    }

                    if (change.PlayType.HasValue)
                    {
                        api.SetFieldValue("PLYL", "PLYT", recordIndex, change.PlayType.Value);
                        updatedCount++;
                    }
                }

                api.CompactAndSave();
                api.Close();

                var modifiedData = File.ReadAllBytes(tempFile);
                entries[entryIndex] = entry with { Data = modifiedData };
                TerfWriter.Write(WorkingPath, entries, _originalSourcePath);
                ClearCache();

                return new PlaybookOperationResult
                {
                    Success = true,
                    Message = $"Updated {updatedCount} play field(s)"
                };
            }
            finally
            {
                try { File.Delete(tempFile); } catch { }
            }
        }
        catch (Exception ex)
        {
            return new PlaybookOperationResult { Success = false, Error = ex.Message };
        }
    }

    /// <summary>
    /// Updates formation fields (name) in a playbook entry.
    /// Follows the same EnsureSessionCopy → extract → edit → write-back pattern as UpdateRoutes.
    /// </summary>
    public PlaybookOperationResult UpdateFormationFields(int entryIndex, List<FormationFieldChange> changes)
    {
        if (!IsAvailable)
            return new PlaybookOperationResult { Success = false, Error = "GAMEDATA.dat not found" };

        if (changes.Count == 0)
            return new PlaybookOperationResult { Success = true, Message = "No changes to apply" };

        try
        {
            EnsureSessionCopy();
            var entries = TerfReader.Read(WorkingPath);

            if (entryIndex < 0 || entryIndex >= entries.Count)
                return new PlaybookOperationResult { Success = false, Error = $"Entry {entryIndex} not found" };

            var entry = entries[entryIndex];
            if (entry.Data.Length < 2 || entry.Data[0] != 'D' || entry.Data[1] != 'B')
                return new PlaybookOperationResult { Success = false, Error = "Entry is not valid TDB data" };

            var tempFile = Path.Combine(_tempDir, $"formation_fields_{entryIndex}_{DateTime.Now.Ticks}.db");
            File.WriteAllBytes(tempFile, entry.Data);

            int updatedCount = 0;
            try
            {
                using var api = MaddenAPI.Open(tempFile);
                var pbfmRecords = api.GetTableRecords("PBFM");

                // Build PBFM ID -> record index lookup
                var pbfmIndexById = new Dictionary<int, int>();
                for (int i = 0; i < pbfmRecords.Count; i++)
                {
                    var id = Convert.ToInt32(pbfmRecords[i].GetValueOrDefault("PBFM", pbfmRecords[i].GetValueOrDefault("pbfm", -1)));
                    if (id >= 0)
                        pbfmIndexById[id] = i;
                }

                foreach (var change in changes)
                {
                    if (!pbfmIndexById.TryGetValue(change.FormationId, out var recordIndex))
                        continue;

                    if (change.Name != null)
                    {
                        api.SetFieldValue("PBFM", "name", recordIndex, change.Name);
                        updatedCount++;
                    }
                }

                api.CompactAndSave();
                api.Close();

                var modifiedData = File.ReadAllBytes(tempFile);
                entries[entryIndex] = entry with { Data = modifiedData };
                TerfWriter.Write(WorkingPath, entries, _originalSourcePath);
                ClearCache();

                return new PlaybookOperationResult
                {
                    Success = true,
                    Message = $"Updated {updatedCount} formation field(s)"
                };
            }
            finally
            {
                try { File.Delete(tempFile); } catch { }
            }
        }
        catch (Exception ex)
        {
            return new PlaybookOperationResult { Success = false, Error = ex.Message };
        }
    }

    /// <summary>
    /// Validates a playbook entry for cross-reference integrity, range validity, and structural correctness.
    /// Does not modify the file — read-only analysis.
    /// </summary>
    public PlaybookValidationResult ValidatePlaybook(int entryIndex)
    {
        if (!IsAvailable)
            return new PlaybookValidationResult { Issues = [new ValidationIssue { Severity = "error", Category = "structure", Message = "GAMEDATA.dat not found" }] };

        try
        {
            var entries = GetCachedEntries();
            if (entryIndex < 0 || entryIndex >= entries.Count)
                return new PlaybookValidationResult { Issues = [new ValidationIssue { Severity = "error", Category = "structure", Message = $"Entry {entryIndex} out of range" }] };

            var entry = entries[entryIndex];
            if (entry.Data.Length < 2 || entry.Data[0] != 'D' || entry.Data[1] != 'B')
                return new PlaybookValidationResult { Issues = [new ValidationIssue { Severity = "error", Category = "structure", Message = "Entry is not valid TDB data" }] };

            var tempFile = Path.Combine(_tempDir, $"validate_{entryIndex}_{DateTime.Now.Ticks}.db");
            File.WriteAllBytes(tempFile, entry.Data);

            try
            {
                using var api = MaddenAPI.Open(tempFile);
                var tables = api.GetTables();
                var tableNames = tables.Select(t => t.Name.ToUpperInvariant()).ToHashSet();
                var issues = new List<ValidationIssue>();

                // --- Structure checks ---
                var requiredTables = new[] { "PLYL", "ARTL", "PBFM", "PBPL", "PBST", "PLYS", "SETL", "SETP", "FORM",
                                             "PBAI", "PBAU", "PLCM", "PLRD", "SGF", "SETG", "SPKF", "SPKG", "PLPD", "PSAL" };

                foreach (var required in requiredTables)
                {
                    if (!tableNames.Contains(required))
                        issues.Add(new ValidationIssue { Severity = "error", Category = "structure", Table = required, Message = $"Required table {required} is missing" });
                }

                if (tables.Count != 19)
                    issues.Add(new ValidationIssue { Severity = "warning", Category = "structure", Message = $"Expected 19 tables, found {tables.Count}" });

                // Load all needed records (safe: skip tables not present)
                List<Dictionary<string, object>> plylRecords = [], artlRecords = [], pbfmRecords = [],
                    pbplRecords = [], pbstRecords = [], plysRecords = [], pbaiRecords = [], pbauRecords = [];

                if (tableNames.Contains("PLYL")) plylRecords = api.GetTableRecords("PLYL");
                if (tableNames.Contains("ARTL")) artlRecords = api.GetTableRecords("ARTL");
                if (tableNames.Contains("PBFM")) pbfmRecords = api.GetTableRecords("PBFM");
                if (tableNames.Contains("PBPL")) pbplRecords = api.GetTableRecords("PBPL");
                if (tableNames.Contains("PBST")) pbstRecords = api.GetTableRecords("PBST");
                if (tableNames.Contains("PLYS")) plysRecords = api.GetTableRecords("PLYS");
                if (tableNames.Contains("PBAI")) pbaiRecords = api.GetTableRecords("PBAI");
                if (tableNames.Contains("PBAU")) pbauRecords = api.GetTableRecords("PBAU");

                // Build ID sets
                var plylIds = new HashSet<int>(plylRecords.Select(r => Convert.ToInt32(r.GetValueOrDefault("PLYL", r.GetValueOrDefault("plyl", -1)))));
                var artlIds = new HashSet<int>(artlRecords.Select(r => Convert.ToInt32(r.GetValueOrDefault("ARTL", r.GetValueOrDefault("artl", -1)))));
                var pbfmIds = new HashSet<int>(pbfmRecords.Select(r => Convert.ToInt32(r.GetValueOrDefault("PBFM", r.GetValueOrDefault("pbfm", -1)))));
                var pbplIds = new HashSet<int>(pbplRecords.Select(r => Convert.ToInt32(r.GetValueOrDefault("PBPL", r.GetValueOrDefault("pbpl", -1)))));
                var pbstIds = new HashSet<int>(pbstRecords.Select(r => Convert.ToInt32(r.GetValueOrDefault("PBST", r.GetValueOrDefault("pbst", -1)))));

                // --- Cross-reference checks ---

                // PBPL.PLYL -> valid PLYL.PLYL
                for (int i = 0; i < pbplRecords.Count; i++)
                {
                    var plylRef = Convert.ToInt32(pbplRecords[i].GetValueOrDefault("PLYL", pbplRecords[i].GetValueOrDefault("plyl", -1)));
                    if (plylRef >= 0 && !plylIds.Contains(plylRef))
                        issues.Add(new ValidationIssue { Severity = "error", Category = "cross-reference", Table = "PBPL", RecordIndex = i, Message = $"PBPL[{i}].PLYL={plylRef} references non-existent PLYL record" });
                }

                // PBPL.PBST -> valid PBST.PBST
                for (int i = 0; i < pbplRecords.Count; i++)
                {
                    var pbstRef = Convert.ToInt32(pbplRecords[i].GetValueOrDefault("PBST", pbplRecords[i].GetValueOrDefault("pbst", -1)));
                    if (pbstRef >= 0 && !pbstIds.Contains(pbstRef))
                        issues.Add(new ValidationIssue { Severity = "error", Category = "cross-reference", Table = "PBPL", RecordIndex = i, Message = $"PBPL[{i}].PBST={pbstRef} references non-existent PBST record" });
                }

                // PBST.PBFM -> valid PBFM.PBFM
                for (int i = 0; i < pbstRecords.Count; i++)
                {
                    var pbfmRef = Convert.ToInt32(pbstRecords[i].GetValueOrDefault("PBFM", pbstRecords[i].GetValueOrDefault("pbfm", -1)));
                    if (pbfmRef >= 0 && !pbfmIds.Contains(pbfmRef))
                        issues.Add(new ValidationIssue { Severity = "error", Category = "cross-reference", Table = "PBST", RecordIndex = i, Message = $"PBST[{i}].PBFM={pbfmRef} references non-existent PBFM record" });
                }

                // PLYS.PLYL -> valid PLYL.PLYL
                for (int i = 0; i < plysRecords.Count; i++)
                {
                    var plylRef = Convert.ToInt32(plysRecords[i].GetValueOrDefault("PLYL", plysRecords[i].GetValueOrDefault("plyl", -1)));
                    if (plylRef >= 0 && !plylIds.Contains(plylRef))
                        issues.Add(new ValidationIssue { Severity = "error", Category = "cross-reference", Table = "PLYS", RecordIndex = i, Message = $"PLYS[{i}].PLYL={plylRef} references non-existent PLYL record" });
                }

                // PLYS.ARTL -> valid ARTL.ARTL (or 0)
                for (int i = 0; i < plysRecords.Count; i++)
                {
                    var artlRef = Convert.ToInt32(plysRecords[i].GetValueOrDefault("ARTL", plysRecords[i].GetValueOrDefault("artl", -1)));
                    if (artlRef > 0 && !artlIds.Contains(artlRef))
                        issues.Add(new ValidationIssue { Severity = "error", Category = "cross-reference", Table = "PLYS", RecordIndex = i, Message = $"PLYS[{i}].ARTL={artlRef} references non-existent ARTL record" });
                }

                // PBAI.PBPL -> valid PBPL.PBPL
                for (int i = 0; i < pbaiRecords.Count; i++)
                {
                    var pbplRef = Convert.ToInt32(pbaiRecords[i].GetValueOrDefault("PBPL", pbaiRecords[i].GetValueOrDefault("pbpl", -1)));
                    if (pbplRef >= 0 && !pbplIds.Contains(pbplRef))
                        issues.Add(new ValidationIssue { Severity = "warning", Category = "cross-reference", Table = "PBAI", RecordIndex = i, Message = $"PBAI[{i}].PBPL={pbplRef} references non-existent PBPL record" });
                }

                // PBAU.PBPL -> valid PBPL.PBPL
                for (int i = 0; i < pbauRecords.Count; i++)
                {
                    var pbplRef = Convert.ToInt32(pbauRecords[i].GetValueOrDefault("PBPL", pbauRecords[i].GetValueOrDefault("pbpl", -1)));
                    if (pbplRef >= 0 && !pbplIds.Contains(pbplRef))
                        issues.Add(new ValidationIssue { Severity = "warning", Category = "cross-reference", Table = "PBAU", RecordIndex = i, Message = $"PBAU[{i}].PBPL={pbplRef} references non-existent PBPL record" });
                }

                // --- Range checks ---

                // ARTL.acnt: 0-10
                for (int i = 0; i < artlRecords.Count; i++)
                {
                    var acnt = Convert.ToInt32(artlRecords[i].GetValueOrDefault("acnt", artlRecords[i].GetValueOrDefault("ACNT", 0)));
                    if (acnt < 0 || acnt > 10)
                        issues.Add(new ValidationIssue { Severity = "error", Category = "range", Table = "ARTL", RecordIndex = i, Message = $"ARTL[{i}].acnt={acnt} out of range (0-10)" });
                }

                // PBAI.prct: 0-100
                for (int i = 0; i < pbaiRecords.Count; i++)
                {
                    var prct = Convert.ToInt32(pbaiRecords[i].GetValueOrDefault("prct", pbaiRecords[i].GetValueOrDefault("PRCT", 0)));
                    if (prct < 0 || prct > 100)
                        issues.Add(new ValidationIssue { Severity = "warning", Category = "range", Table = "PBAI", RecordIndex = i, Message = $"PBAI[{i}].prct={prct} out of range (0-100)" });
                }

                // PBFM.FTYP: valid values (1/2/3 offense, 11/12/13 defense)
                var validFtyp = new HashSet<int> { 1, 2, 3, 4, 11, 12, 13 };
                for (int i = 0; i < pbfmRecords.Count; i++)
                {
                    var ftyp = Convert.ToInt32(pbfmRecords[i].GetValueOrDefault("FTYP", pbfmRecords[i].GetValueOrDefault("ftyp", 0)));
                    if (ftyp != 0 && !validFtyp.Contains(ftyp))
                        issues.Add(new ValidationIssue { Severity = "warning", Category = "range", Table = "PBFM", RecordIndex = i, Message = $"PBFM[{i}].FTYP={ftyp} is not a standard value (1-3 off, 11-13 def)" });
                }

                // --- Structure consistency ---

                // PLYL count should match PBPL count
                if (plylRecords.Count != pbplRecords.Count)
                    issues.Add(new ValidationIssue { Severity = "warning", Category = "structure", Message = $"PLYL count ({plylRecords.Count}) differs from PBPL count ({pbplRecords.Count})" });

                // PBAU should have exactly 15 records (5 audibles x 3 situations)
                if (pbauRecords.Count != 15 && pbauRecords.Count != 0)
                    issues.Add(new ValidationIssue { Severity = "info", Category = "structure", Table = "PBAU", Message = $"PBAU has {pbauRecords.Count} records (standard is 15)" });

                var errorCount = issues.Count(i => i.Severity == "error");
                var warningCount = issues.Count(i => i.Severity == "warning");

                return new PlaybookValidationResult
                {
                    IsValid = errorCount == 0,
                    ErrorCount = errorCount,
                    WarningCount = warningCount,
                    Issues = issues
                };
            }
            finally
            {
                try { File.Delete(tempFile); } catch { }
            }
        }
        catch (Exception ex)
        {
            return new PlaybookValidationResult
            {
                Issues = [new ValidationIssue { Severity = "error", Category = "structure", Message = $"Validation failed: {ex.Message}" }]
            };
        }
    }

    /// <summary>
    /// Gets a descriptive name for a GAMEDATA.dat entry based on index.
    /// </summary>
    private string GetPlaybookNameForEntry(int entryIndex)
    {
        // Entries 0-31 are team defensive, 32-37 are generic defensive
        // Entries 48-79 are offensive (team + generic)
        if (entryIndex >= 0 && entryIndex <= 31)
        {
            if (entryIndex < TeamNames.Length)
                return $"{TeamNames[entryIndex]} Defensive";
            return $"Defensive Playbook (Entry {entryIndex})";
        }
        else if (entryIndex >= 32 && entryIndex <= 37)
        {
            var genIndex = entryIndex - 32;
            if (genIndex < GenericDefensive.Length)
                return $"{GenericDefensive[genIndex]} (Generic Defensive)";
            return $"Generic Defensive (Entry {entryIndex})";
        }
        else if (entryIndex >= 48 && entryIndex <= 79)
        {
            var teamIndex = entryIndex - 48;
            if (teamIndex < TeamNames.Length)
                return $"{TeamNames[teamIndex]} Offensive";
            var genIndex = teamIndex - TeamNames.Length;
            if (genIndex >= 0 && genIndex < GenericOffensive.Length)
                return $"{GenericOffensive[genIndex]} (Generic Offensive)";
            return $"Offensive Playbook (Entry {entryIndex})";
        }
        return $"Unknown (Entry {entryIndex})";
    }

    /// <summary>
    /// Gets the play name from PLYL records by play ID.
    /// </summary>
    private static string GetPlayNameById(int playId, List<Dictionary<string, object>> plylRecords)
    {
        var play = plylRecords.FirstOrDefault(p =>
            Convert.ToInt32(p.GetValueOrDefault("PLYL", p.GetValueOrDefault("plyl", -1))) == playId);
        if (play != null && play.TryGetValue("name", out var name))
            return name?.ToString() ?? $"Play {playId}";
        return $"Play {playId}";
    }

}

/// <summary>
/// A single route point for ARTL data.
/// </summary>
public record RoutePoint
{
    public int XOffset { get; init; }     // ARTL: ax (endpoint X)
    public int YOffset { get; init; }     // ARTL: ay (endpoint Y)
    public int Command { get; init; }     // PSAL only: action code (19=run, 20=cut). NOT written to ARTL.
    public int ControlU { get; init; }    // ARTL: au (bezier control X)
    public int ControlV { get; init; }    // ARTL: av (bezier control Y)
    public int ControlType { get; init; } // ARTL: ct (0=continue, 2=endpoint) — auto-set by UpdateRoutes
    public int CurveType { get; init; }   // ARTL: at (0=straight, 1=curve)
    public int LookType { get; init; }    // ARTL: lt (0=solid, 2=dashed)
}

/// <summary>
/// A single PSAL execution step derived from RoutePoints.
/// Encodes AI behavior commands for the game engine.
/// </summary>
public record PsalStep
{
    public int Code { get; init; }  // 19=receiver route, 47=rush/carry, 20=cut, 21=look for ball, 33=block, 255=terminate
    public int Val1 { get; init; }  // distance (code 19/47) or direction (code 20: 1=right, 2=left)
    public int Val2 { get; init; }  // angle (code 19/47: 0=hard RIGHT, 32=straight, 64=hard LEFT) or sharpness (code 20)
    public int Val3 { get; init; }  // 254 for moves, 0 otherwise
}

/// <summary>
/// A route change to apply.
/// </summary>
public record RouteChange
{
    public int PlayId { get; init; }
    public int SlotIndex { get; init; }
    public List<RoutePoint> RoutePoints { get; init; } = [];
}

/// <summary>
/// Result of a route update operation.
/// </summary>
public record RouteUpdateResult
{
    public bool Success { get; init; }
    public string? Message { get; init; }
    public string? Error { get; init; }
    public int? ArtlId { get; init; }
    public int? ArtlRecordIndex { get; init; }
    public int UpdatedCount { get; init; }
    /// <summary>Changes that were rejected (e.g. route exceeds Madden's 10-step limit).</summary>
    public List<string> Errors { get; init; } = [];
    /// <summary>The (play, slot) pairs whose changes were rejected and not written.</summary>
    public List<RouteSlotRef> RejectedSlots { get; init; } = [];
}

public record RouteSlotRef(int PlayId, int SlotIndex);

public record FormationFamilyInfo
{
    public int FormationId { get; init; }
    public string Name { get; init; } = "";
    public List<FormationSetInfo> Sets { get; init; } = [];
}

public record FormationSetInfo
{
    public int SetlId { get; init; }
    public string Name { get; init; } = "";
    public int PlayCount { get; init; }
    public List<SlotPositionInfo> Positions { get; init; } = [];
}

public record InstallResult
{
    public bool Success { get; init; }
    public string? Target { get; init; }
    public string? BackupPath { get; init; }
    public string? Error { get; init; }
}

public record PlaybookInfo
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Type { get; init; } = "";
    public int EntryIndex { get; init; }
    public bool IsGeneric { get; init; }
    /// <summary>PLAB.BGID (playbook id used by COCH.CPID/CDID).</summary>
    public int Bgid { get; init; } = -1;
    /// <summary>Head coaches whose teams use this playbook in games ("Name (TEAM)").</summary>
    public List<string> HeadCoaches { get; init; } = [];
}

public record PlaybookData
{
    public int EntryIndex { get; init; }
    public bool IsValid { get; init; }
    public string? ErrorMessage { get; init; }
    public int FileSize { get; init; }
    public List<TableSummary> Tables { get; init; } = [];
    public List<Dictionary<string, object>> Plays { get; init; } = [];
    public List<Dictionary<string, object>> Formations { get; init; } = [];
    public List<Dictionary<string, object>> RouteArt { get; init; } = [];
    public List<Dictionary<string, object>> PlayLinks { get; init; } = [];
    public List<Dictionary<string, object>> SubStacks { get; init; } = [];
    public List<Dictionary<string, object>> SetList { get; init; } = [];      // SETL - formation sets
    public List<Dictionary<string, object>> SetPlayers { get; init; } = [];   // SETP - player positions
    public List<Dictionary<string, object>> PlaySlots { get; init; } = [];    // PLYS - links routes to players
    public List<Dictionary<string, object>> SetGroups { get; init; } = [];    // SETG - set groups
}

public record TableSummary
{
    public string Name { get; init; } = "";
    public int RecordCount { get; init; }
    public int FieldCount { get; init; }
}

/// <summary>
/// Information about a single GAMEDATA.dat entry.
/// </summary>
public record PlaybookEntryInfo
{
    public int Index { get; init; }
    public int Size { get; init; }
    public bool IsValid { get; init; }
    public string ContentType { get; init; } = "";  // TDB, MMAP, Empty, Unknown
    public string Type { get; init; } = "";  // Defensive, Offensive, Texture, etc.
    public string Name { get; init; } = "";
    public bool IsGenericSlot { get; init; }      // entries 32-37 (def), 72-78 (off) — safe for import
    public bool IsTeamSpecific { get; init; }     // entries 0-31 (def), 40-71 (off) — may crash if replaced
    public string SafetyWarning { get; init; } = "";
    public int CompressionAlgo { get; init; }           // 0=none, 5=RefPack
    public bool DecompressedSuccessfully { get; init; }  // Did we get valid TDB/MMAP data?
    public string CompressionStatus { get; init; } = ""; // "Uncompressed", "RefPack (OK)", "RefPack (QuickBMS fallback)", "RefPack (failed)"
}

/// <summary>
/// Result of a playbook operation (import, copy, reset).
/// </summary>
public record PlaybookOperationResult
{
    public bool Success { get; init; }
    public string? Message { get; init; }
    public string? Error { get; init; }
}

/// <summary>
/// Information about a formation within a playbook.
/// </summary>
public record FormationInfo
{
    public int FormationId { get; init; }
    public string Name { get; init; } = "";
    public int Type { get; init; }
    public int PlayCount { get; init; }
    public List<SlotPositionInfo> Positions { get; init; } = [];
}

/// <summary>
/// Position information for a formation slot.
/// </summary>
public record SlotPositionInfo
{
    public int Slot { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public int Epos { get; init; }
    public int Dpos { get; init; }
}

/// <summary>
/// Request to duplicate a formation.
/// </summary>
public record DuplicateFormationRequest
{
    public int SourceFormationId { get; init; }
    public string NewName { get; init; } = "";
}

/// <summary>
/// Result of a formation duplication.
/// </summary>
public record DuplicateFormationResult
{
    public bool Success { get; init; }
    public string? Message { get; init; }
    public string? Error { get; init; }
    public int NewFormationId { get; init; }
}

/// <summary>
/// Request to update formation positions.
/// </summary>
public record UpdatePositionsRequest
{
    public List<SlotPositionUpdate> Positions { get; init; } = [];
}

/// <summary>
/// A single position update for a slot.
/// </summary>
public record SlotPositionUpdate
{
    public int Slot { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
}

/// <summary>
/// Request to reassign plays to a different formation.
/// </summary>
public record ReassignPlaysRequest
{
    public List<int> PlayIds { get; init; } = [];
    public int NewFormationId { get; init; }
}

/// <summary>
/// Information about a file in the playground directory.
/// </summary>
public record PlaygroundFileInfo
{
    public string FileName { get; init; } = "";
    public string FullPath { get; init; } = "";
    public long Size { get; init; }
    public DateTime LastModified { get; init; }
    public bool IsCurrentSession { get; init; }
}

/// <summary>
/// Result of a playground cleanup operation.
/// </summary>
public record PlaygroundCleanupResult
{
    public List<string> DeletedFiles { get; init; } = [];
    public List<string> KeptFiles { get; init; } = [];
    public long FreedBytes { get; init; }
}

/// <summary>
/// Result of playbook validation.
/// </summary>
public record PlaybookValidationResult
{
    public bool IsValid { get; init; }
    public int ErrorCount { get; init; }
    public int WarningCount { get; init; }
    public List<ValidationIssue> Issues { get; init; } = [];
}

/// <summary>
/// A single validation issue found in a playbook.
/// </summary>
public record ValidationIssue
{
    public string Severity { get; init; } = "";  // "error", "warning", "info"
    public string Category { get; init; } = "";  // "cross-reference", "range", "structure"
    public string Table { get; init; } = "";
    public int? RecordIndex { get; init; }
    public string Message { get; init; } = "";
}

/// <summary>
/// A change to apply to a play's fields (name, type).
/// </summary>
public record PlayFieldChange
{
    public int PlayId { get; init; }
    public string? Name { get; init; }
    public int? PlayType { get; init; }
}

/// <summary>
/// A change to apply to a formation's fields (name).
/// </summary>
public record FormationFieldChange
{
    public int FormationId { get; init; }
    public string? Name { get; init; }
}

/// <summary>
/// Record of a modification made during a session.
/// </summary>
public record ModificationRecord
{
    public int EntryIndex { get; init; }
    public string PlaybookName { get; init; } = "";
    public int PlayId { get; init; }
    public string PlayName { get; init; } = "";
    public int SlotIndex { get; init; }
    public DateTime Timestamp { get; init; }
}

/// <summary>
/// Result of analyzing a TERF archive file.
/// </summary>
public record TerfAnalysisResult
{
    public string FilePath { get; init; } = "";
    public string FileName { get; init; } = "";
    public long FileSize { get; init; }
    public int EntryCount { get; init; }
    public List<EntryAnalysis> Entries { get; init; } = [];

    // Summary counts computed from entries
    public int TdbCount => Entries.Count(e => e.ContentType == "TDB");
    public int MmapCount => Entries.Count(e => e.ContentType == "MMAP");
    public int TerfCount => Entries.Count(e => e.ContentType == "TERF");
    public int EmptyCount => Entries.Count(e => e.ContentType == "Empty");
    public int UnknownCount => Entries.Count(e => e.ContentType == "Unknown");
    public int CompressedCount => Entries.Count(e => e.IsCompressed);
}

/// <summary>
/// Analysis of a single entry within a TERF archive.
/// </summary>
public record EntryAnalysis
{
    public int Index { get; init; }
    public int Size { get; init; }
    public string ContentType { get; init; } = "";  // TDB, MMAP, TERF, Empty, Unknown
    public string FirstBytes { get; init; } = "";   // First 8 bytes as hex for debugging
    public bool IsCompressed { get; init; }
}
