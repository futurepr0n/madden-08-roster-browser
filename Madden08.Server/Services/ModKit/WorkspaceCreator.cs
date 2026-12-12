namespace Madden08.Server.Services.ModKit;

public record CreatePreview(long TotalBytes, int FileCount, long FreeBytes, bool Enough, List<string> Skipped,
    List<string> Fallbacks, List<string> SlotChoices, string? Slot);

/// <summary>
/// Builds a full-copy workspace of the game's data folder (Documents\Madden NFL 08) in one of three ways:
/// "game" (as is), "folder" (another data folder, anything it lacks filled from the game) or "file" (one file
/// replacing the game's copy). Sources are only ever read. The workspace root mirrors the data folder.
/// </summary>
public static class WorkspaceCreator
{
    public const long SpaceMargin = 1L << 30;
    static readonly string[] CoreFiles = ["DB_TEMPLATES.dat", "GAMEDATA.dat"];

    record Item(string Rel, string Source, string Origin);

    public static long FreeBytesOf(string dir)
    {
        Directory.CreateDirectory(dir);
        return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))!).AvailableFreeSpace;
    }

    /// <summary>Where a single file goes: (slot, choices). slot null = the user must choose one of choices.</summary>
    static (string? slot, List<string> choices) SlotFor(string file, string dataDir, IEnumerable<string> gameRels)
    {
        var name = Path.GetFileName(file);
        var ext = Path.GetExtension(name);
        var rels = gameRels.ToList();
        if (!ext.Equals(".ros", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".fra", StringComparison.OrdinalIgnoreCase))
        {
            var top = rels.FirstOrDefault(r => r.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (top != null) return (top, [top]);
            return (null, [.. rels.Where(r => r.EndsWith(ext, StringComparison.OrdinalIgnoreCase)), "new"]);
        }
        return (null, [.. rels.Where(r => r.EndsWith(ext, StringComparison.OrdinalIgnoreCase)), "new"]);
    }

    static string NewSlot(string file, IEnumerable<string> gameRels)
    {
        var name = Path.GetFileName(file); var ext = Path.GetExtension(name);
        var sameExt = gameRels.FirstOrDefault(r => r.EndsWith(ext, StringComparison.OrdinalIgnoreCase) && r.Contains('\\'));
        var folder = sameExt != null ? Path.GetDirectoryName(sameExt)!
            : ext.Equals(".ros", StringComparison.OrdinalIgnoreCase) ? "Rosters"
            : ext.Equals(".fra", StringComparison.OrdinalIgnoreCase) ? "Franchise" : "";
        return folder.Length == 0 ? name : Path.Combine(folder, name);
    }

    static (List<Item> items, List<string> skipped, List<string> fallbacks, List<string> choices, string? slot)
        Gather(string mode, string? path, string? slot, GameFolders f, bool requireSlot)
    {
        if (string.IsNullOrWhiteSpace(f.DataDir) || !Directory.Exists(f.DataDir))
            throw new InvalidOperationException("The game's data folder isn't set up. Open Settings → Game folders.");
        var game = WorkspaceCopyRules.Plan(f.DataDir);
        var items = game.Files.ToDictionary(e => e.RelPath, e => new Item(e.RelPath, Path.Combine(f.DataDir, e.RelPath), "game"),
            StringComparer.OrdinalIgnoreCase);
        var skipped = new List<string>(game.Skipped);
        var choices = new List<string>(); string? chosen = null;

        switch (mode)
        {
            case "game": break;
            case "folder":
                if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) throw new ArgumentException("Folder not found.");
                var mod = WorkspaceCopyRules.Plan(path);
                foreach (var e in mod.Files) items[e.RelPath] = new Item(e.RelPath, Path.Combine(path, e.RelPath), $"folder:{path}");
                skipped.AddRange(mod.Skipped.Select(s => $"(folder) {s}"));
                break;
            case "file":
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) throw new ArgumentException("File not found.");
                var (auto, ch) = SlotFor(path, f.DataDir, items.Keys);
                choices = ch;
                chosen = auto ?? (slot == null ? null : slot == "new" ? NewSlot(path, items.Keys) : slot);
                if (chosen == null) { if (requireSlot) throw new ArgumentException("choose where this file goes"); break; }
                if (auto == null && slot != "new" && !ch.Contains(slot!, StringComparer.OrdinalIgnoreCase))
                    throw new ArgumentException($"'{slot}' is not one of the places this file can go.");
                items[chosen] = new Item(chosen, path, $"file:{path}");
                break;
            default: throw new ArgumentException($"Unknown mode '{mode}'.");
        }

        var fallbacks = new List<string>();
        foreach (var core in CoreFiles.Where(c => !items.ContainsKey(c)))
        {
            var src = string.IsNullOrWhiteSpace(f.InstallDir) ? null : Path.Combine(f.InstallDir, "data0", core);
            if (src != null && File.Exists(src)) { items[core] = new Item(core, src, "install"); fallbacks.Add(core); }
        }
        return (items.Values.OrderBy(i => i.Rel, StringComparer.OrdinalIgnoreCase).ToList(), skipped, fallbacks, choices, chosen);
    }

    public static CreatePreview Preview(string mode, string? path, GameFolders f, Func<string, long>? freeBytes = null)
    {
        var (items, skipped, fallbacks, choices, slot) = Gather(mode, path, null, f, requireSlot: false);
        var total = items.Sum(i => new FileInfo(i.Source).Length);
        var free = (freeBytes ?? FreeBytesOf)(f.WorkspacesDir);
        return new CreatePreview(total, items.Count, free, free >= total + SpaceMargin, skipped, fallbacks, choices, slot);
    }

    /// <summary>
    /// Copies synchronously into wsDir and writes the manifest. On any failure or cancel the partial workspace is
    /// deleted and the error rethrown (naming the file being copied).
    /// </summary>
    public static WorkspaceManifest Create(string wsDir, string id, string mode, string? path, string? slot, GameFolders f,
        Action<string, string>? copy = null, Func<bool>? cancelled = null, Action<string, long>? onFile = null)
    {
        var (items, skipped, _, _, chosen) = Gather(mode, path, slot, f, requireSlot: true);
        if (Directory.Exists(wsDir)) throw new IOException($"Workspace folder already exists: {wsDir}");
        copy ??= (s, d) => File.Copy(s, d);
        Directory.CreateDirectory(wsDir);
        string current = "";
        try
        {
            foreach (var it in items)
            {
                if (cancelled?.Invoke() == true) throw new OperationCanceledException("Workspace creation cancelled.");
                current = it.Rel;
                onFile?.Invoke(it.Rel, new FileInfo(it.Source).Length);
                var dest = Path.Combine(wsDir, it.Rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                copy(it.Source, dest);
            }
            Directory.CreateDirectory(Path.Combine(wsDir, "_extracted"));
            var m = new WorkspaceManifest
            {
                Id = id, Mode = mode, Source = mode == "game" ? "game" : Path.GetFileName(path ?? "") ?? mode,
                SourceDirectory = mode == "folder" ? path! : f.DataDir!, Created = DateTime.Now,
                Description = mode switch { "game" => "Copy of my game", "folder" => $"From folder {path}", _ => $"From file {path}" },
                CopiedFiles = items.Select(i => i.Rel).ToList(),
                Origins = items.ToDictionary(i => i.Rel, i => i.Origin, StringComparer.OrdinalIgnoreCase),
                OpenOnStart = mode == "file" ? chosen : null,
                Skipped = skipped,
                GameDataDir = f.DataDir, GameInstallDir = f.InstallDir,
                SourceHashes = WorkspaceBaseline.HashFolder(wsDir),
            };
            WorkspaceService.WriteManifest(wsDir, m);
            return m;
        }
        catch (Exception e)
        {
            try { Directory.Delete(wsDir, true); } catch { }
            if (e is OperationCanceledException) throw;
            throw new IOException($"Copying '{current}' failed: {e.Message}", e);
        }
    }
}
