using System.Collections.Concurrent;
using Madden08.API.IO;

namespace Madden08.Server.Services;

/// <summary>
/// Service for loading and caching player portraits from UIS_LIB_PLAYER_PORT.dat.
/// Uses lazy TERF metadata loading and an LRU cache for decoded PNG data.
/// PGID = entry index in the portrait file (verified).
/// </summary>
public class PortraitService
{
    private List<TerfReader.FileEntry>? _cachedMetadata;
    private long _dataChunkStart;
    private string? _portraitFilePath;
    private readonly object _lock = new();

    // LRU cache: PGID -> PNG bytes (max 200 entries)
    private const int MaxCacheSize = 200;
    private readonly ConcurrentDictionary<int, byte[]> _cache = new();
    private readonly ConcurrentDictionary<int, long> _accessTimes = new();
    private long _accessCounter;

    public bool IsLoaded => _portraitFilePath != null && _cachedMetadata != null;

    /// <summary>
    /// Loads portrait file metadata (lazy - does not read pixel data).
    /// </summary>
    public void LoadPortraitFile(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Portrait file not found: {path}");

        lock (_lock)
        {
            if (_portraitFilePath == path && _cachedMetadata != null)
                return; // Already loaded

            var (entries, dataChunkStart) = TerfReader.ReadMetadataOnly(path);
            _cachedMetadata = entries;
            _dataChunkStart = dataChunkStart;
            _portraitFilePath = path;
            _cache.Clear();
            _accessTimes.Clear();

            Console.WriteLine($"[PortraitService] Loaded {entries.Count} portrait entries from {Path.GetFileName(path)}");
        }
    }

    /// <summary>
    /// Unloads portrait file and clears cache.
    /// </summary>
    public void Unload()
    {
        lock (_lock)
        {
            _cachedMetadata = null;
            _portraitFilePath = null;
            _cache.Clear();
            _accessTimes.Clear();
        }
    }

    /// <summary>
    /// Gets the total number of portrait entries.
    /// </summary>
    public int GetEntryCount()
    {
        return _cachedMetadata?.Count ?? 0;
    }

    /// <summary>
    /// Gets the portrait file path.
    /// </summary>
    public string? GetFilePath() => _portraitFilePath;

    /// <summary>
    /// Gets a portrait as PNG bytes for a given PGID.
    /// Returns null if the PGID is out of range or the entry cannot be decoded.
    /// </summary>
    public byte[]? GetPortrait(int pgid)
    {
        if (!IsLoaded || _portraitFilePath == null || _cachedMetadata == null)
            return null;

        if (pgid < 0 || pgid >= _cachedMetadata.Count)
            return null;

        // Check cache
        if (_cache.TryGetValue(pgid, out var cached))
        {
            _accessTimes[pgid] = Interlocked.Increment(ref _accessCounter);
            return cached;
        }

        // Read and decode the entry
        try
        {
            var entry = TerfReader.ReadEntry(_portraitFilePath, pgid);
            if (entry.Data.Length == 0)
                return null;

            var data = entry.Data;

            // Try EA Shape format (original portraits: 00 01 02 03 header)
            if (EaShapeReader.IsEaShapeFormat(data))
            {
                var png = EaShapeReader.ToPng(data);
                if (png != null)
                {
                    CachePortrait(pgid, png);
                    return png;
                }
            }

            // Try MMAP format (modded portraits: MMAP header)
            if (data.Length > 4 && data[0] == 'M' && data[1] == 'M' && data[2] == 'A' && data[3] == 'P')
            {
                var png = DecodeMMAP(data);
                if (png != null)
                {
                    CachePortrait(pgid, png);
                    return png;
                }
            }

            return null;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PortraitService] Error reading portrait PGID {pgid}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Gets a portrait as a base64-encoded PNG string.
    /// </summary>
    public string? GetPortraitBase64(int pgid)
    {
        var png = GetPortrait(pgid);
        if (png == null) return null;
        return Convert.ToBase64String(png);
    }

    /// <summary>
    /// Gets portraits for multiple PGIDs in a single call.
    /// Returns a dictionary of PGID -> base64 PNG.
    /// </summary>
    public Dictionary<int, string> GetPortraitBatch(IEnumerable<int> pgids)
    {
        var result = new Dictionary<int, string>();

        foreach (var pgid in pgids)
        {
            var base64 = GetPortraitBase64(pgid);
            if (base64 != null)
                result[pgid] = base64;
        }

        return result;
    }

    /// <summary>
    /// Gets texture info for a portrait entry without decoding.
    /// </summary>
    public EaShapeReader.TextureInfo? GetPortraitInfo(int pgid)
    {
        if (!IsLoaded || _portraitFilePath == null || _cachedMetadata == null)
            return null;

        if (pgid < 0 || pgid >= _cachedMetadata.Count)
            return null;

        try
        {
            var entry = TerfReader.ReadEntry(_portraitFilePath, pgid);
            if (entry.Data.Length == 0)
                return null;

            return EaShapeReader.ReadInfo(entry.Data);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Decodes MMAP format data to PNG bytes.
    /// Tries MMAP→DDS→PNG conversion, falls back to direct P8 conversion.
    /// </summary>
    private static byte[]? DecodeMMAP(byte[] data)
    {
        // Try MMAP → DDS → PNG path
        var ddsData = MMAPReader.ConvertToDDS(data);
        if (ddsData != null)
        {
            var ddsResult = DDSReader.Parse(ddsData);
            if (ddsResult.IsValid && ddsResult.Image != null)
            {
                var converted = ImageConverter.ConvertDDS(ddsResult.Image);
                if (converted.Success)
                    return Convert.FromBase64String(converted.Base64PNG);
            }
        }

        // Fall back to direct MMAP P8 parsing
        var mmapResult = MMAPReader.Parse(data);
        if (mmapResult.IsValid)
        {
            var converted = ImageConverter.ConvertP8(
                mmapResult.PixelData, mmapResult.Palette,
                mmapResult.Width, mmapResult.Height,
                mmapResult.HasAlpha, swapRedBlue: true, compositeWithBlack: true);
            if (converted.Success)
                return Convert.FromBase64String(converted.Base64PNG);
        }

        return null;
    }

    private void CachePortrait(int pgid, byte[] png)
    {
        // Evict oldest if cache is full
        if (_cache.Count >= MaxCacheSize)
        {
            var oldest = _accessTimes
                .OrderBy(kv => kv.Value)
                .Take(_cache.Count - MaxCacheSize + 1)
                .Select(kv => kv.Key)
                .ToList();

            foreach (var key in oldest)
            {
                _cache.TryRemove(key, out _);
                _accessTimes.TryRemove(key, out _);
            }
        }

        _cache[pgid] = png;
        _accessTimes[pgid] = Interlocked.Increment(ref _accessCounter);
    }
}
