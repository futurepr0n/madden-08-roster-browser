using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Madden08.API.IO;

/// <summary>
/// Reads TERF format archives used in Madden 08.
/// </summary>
public class TerfReader
{
    /// <summary>
    /// Represents a file entry within the TERF archive.
    /// </summary>
    /// <param name="Index">The index of the file.</param>
    /// <param name="Offset">The offset of the file data (relative to the DATA chunk).</param>
    /// <param name="Size">The compressed size of the file data.</param>
    /// <param name="Algo">The compression algorithm ID (0 = None, 5 = RefPack).</param>
    /// <param name="DecompressedSize">The size of the data when decompressed.</param>
    public record FileEntry(int Index, int Offset, int Size, int Algo = 0, int DecompressedSize = 0)
    {
        /// <summary>
        /// The file content (decompressed if applicable).
        /// This may be modified by the user.
        /// </summary>
        public byte[] Data { get; init; } = Array.Empty<byte>();

        /// <summary>
        /// The original compressed data from the source file.
        /// Used to preserve exact compression when writing unchanged entries.
        /// </summary>
        public byte[] OriginalCompressedData { get; init; } = Array.Empty<byte>();

        /// <summary>
        /// The original decompressed data from the source file.
        /// Used to detect if Data has been modified (compare Data against this).
        /// </summary>
        public byte[] OriginalDecompressedData { get; init; } = Array.Empty<byte>();

        /// <summary>
        /// How this entry was decompressed: "none" (uncompressed), "internal", "quickbms", or "failed".
        /// </summary>
        public string DecompressionMethod { get; init; } = "none";
    }

    // Path to QuickBMS executable (for fallback decompression)
    private static string? _quickBmsPath;
    private static string? _quickBmsScript;

    /// <summary>
    /// Enables or disables verbose logging output (default: false).
    /// </summary>
    public static bool VerboseLogging { get; set; } = false;

    /// <summary>
    /// Whether QuickBMS paths have been configured for fallback decompression.
    /// </summary>
    public static bool IsQuickBmsConfigured => _quickBmsPath != null && _quickBmsScript != null
        && File.Exists(_quickBmsPath) && File.Exists(_quickBmsScript);

    /// <summary>
    /// Sets the path to QuickBMS and its script for fallback decompression.
    /// </summary>
    public static void SetQuickBmsPath(string exePath, string scriptPath)
    {
        _quickBmsPath = exePath;
        _quickBmsScript = scriptPath;
    }

    private static void Log(string message)
    {
        if (VerboseLogging) Console.WriteLine(message);
    }

    private static string GetFirstBytesHex(byte[] data, int count)
    {
        if (data.Length == 0) return "";
        var bytesToShow = Math.Min(count, data.Length);
        return BitConverter.ToString(data, 0, bytesToShow).Replace("-", " ");
    }

    /// <summary>
    /// Reads TERF metadata (DIR1/COMP) without loading entry data.
    /// Returns FileEntry list with offsets, sizes, and compression info but empty Data arrays.
    /// Critical for large archives (e.g., 5000+ entries, 1GB+ files).
    /// </summary>
    /// <param name="path">The path to the .dat file.</param>
    /// <returns>A list of file entries with metadata only (no data loaded).</returns>
    public static (List<FileEntry> Entries, long DataChunkStart) ReadMetadataOnly(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"File not found: {path}");

        using var fs = File.OpenRead(path);
        using var reader = new BinaryReader(fs);

        var entries = new List<FileEntry>();
        int fileCount = 0;
        long dataChunkStart = 0;

        while (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            var chunkStart = reader.BaseStream.Position;

            var typeBytes = reader.ReadBytes(4);
            if (typeBytes.Length < 4) break;

            var type = Encoding.ASCII.GetString(typeBytes);
            var size = reader.ReadInt32();

            if (size <= 0) break;

            switch (type)
            {
                case "TERF":
                    reader.ReadBytes(6);
                    fileCount = reader.ReadInt16();
                    break;

                case "DIR1":
                    for (int i = 0; i < fileCount; i++)
                    {
                        var offset = reader.ReadInt32();
                        var fileSize = reader.ReadInt32();
                        entries.Add(new FileEntry(i, offset, fileSize));
                    }
                    break;

                case "COMP":
                    for (int i = 0; i < fileCount; i++)
                    {
                        var algo = reader.ReadInt32();
                        var decompSize = reader.ReadInt32();

                        if (i < entries.Count)
                        {
                            entries[i] = entries[i] with { Algo = algo, DecompressedSize = decompSize };
                        }
                    }
                    break;

                case "DATA":
                    dataChunkStart = chunkStart;
                    // Don't read any data - just record the position
                    break;
            }

            reader.BaseStream.Seek(chunkStart + size, SeekOrigin.Begin);
        }

        return (entries, dataChunkStart);
    }

    /// <summary>
    /// Reads and decompresses a single entry from a TERF archive by index.
    /// Uses metadata to seek directly to the entry without reading the entire file.
    /// </summary>
    /// <param name="path">The path to the .dat file.</param>
    /// <param name="index">The entry index to read.</param>
    /// <returns>The file entry with decompressed data.</returns>
    public static FileEntry ReadEntry(string path, int index)
    {
        var (entries, dataChunkStart) = ReadMetadataOnly(path);

        if (index < 0 || index >= entries.Count)
            throw new ArgumentOutOfRangeException(nameof(index), $"Entry {index} out of range (0-{entries.Count - 1})");

        if (dataChunkStart == 0)
            throw new InvalidOperationException("No DATA chunk found in TERF archive");

        var entry = entries[index];

        using var fs = File.OpenRead(path);
        using var reader = new BinaryReader(fs);

        var absoluteOffset = dataChunkStart + entry.Offset;
        reader.BaseStream.Seek(absoluteOffset, SeekOrigin.Begin);
        var rawData = reader.ReadBytes(entry.Size);

        byte[] originalCompressed = (byte[])rawData.Clone();
        byte[] finalData = rawData;
        string decompressionMethod = "none";

        if (entry.Algo != 0 && entry.DecompressedSize > 0)
        {
            finalData = Decompress(rawData, entry.DecompressedSize, entry.Algo);

            bool sizeOk = finalData.Length == entry.DecompressedSize;
            bool contentOk = EAMaddenRefPack.IsTdbSignature(finalData) ||
                           EAMaddenRefPack.IsMmapSignature(finalData) ||
                           (finalData.Length > 0 && finalData[0] == 0);

            if (!sizeOk || !contentOk)
            {
                // Try QuickBMS for this single entry
                if (_quickBmsPath != null && _quickBmsScript != null)
                {
                    var quickBmsEntries = ExtractWithQuickBms(path);
                    if (quickBmsEntries != null && index < quickBmsEntries.Count)
                    {
                        finalData = quickBmsEntries[index].Data;
                        decompressionMethod = "quickbms";
                    }
                    else
                    {
                        decompressionMethod = "failed";
                    }
                }
                else
                {
                    decompressionMethod = "failed";
                }
            }
            else
            {
                decompressionMethod = "internal";
            }
        }

        return entry with
        {
            Data = finalData,
            OriginalCompressedData = originalCompressed,
            OriginalDecompressedData = finalData,
            DecompressionMethod = decompressionMethod
        };
    }

    /// <summary>
    /// Reads a TERF archive and returns all contained files (decompressed).
    /// Uses QuickBMS for decompression if internal decompression fails.
    /// </summary>
    /// <param name="path">The path to the .dat file.</param>
    /// <returns>A list of file entries with data.</returns>
    /// <exception cref="FileNotFoundException">Thrown if the file does not exist.</exception>
    public static List<FileEntry> Read(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"File not found: {path}");

        using var fs = File.OpenRead(path);
        using var reader = new BinaryReader(fs);

        var entries = new List<FileEntry>();
        int fileCount = 0;

        while (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            var chunkStart = reader.BaseStream.Position;
            
            // Chunk Header
            var typeBytes = reader.ReadBytes(4);
            if (typeBytes.Length < 4) break; 
            
            var type = Encoding.ASCII.GetString(typeBytes);
            var size = reader.ReadInt32();

            // Sanity check
            if (size <= 0) break;

            switch (type)
            {
                case "TERF":
                    reader.ReadBytes(6); // Skip DUMMY (4 bytes string + 2 bytes short)
                    fileCount = reader.ReadInt16();
                    break;

                case "DIR1":
                    for (int i = 0; i < fileCount; i++)
                    {
                        var offset = reader.ReadInt32();
                        var fileSize = reader.ReadInt32();
                        entries.Add(new FileEntry(i, offset, fileSize));
                    }
                    break;

                case "COMP":
                    // Update existing entries with compression info
                    // Assumes COMP comes after DIR1 and has same count
                    for (int i = 0; i < fileCount; i++)
                    {
                        var algo = reader.ReadInt32();
                        var decompSize = reader.ReadInt32();
                        
                        if (i < entries.Count)
                        {
                            entries[i] = entries[i] with { Algo = algo, DecompressedSize = decompSize };
                        }
                    }
                    break;

                case "DATA":
                    // Extract data for each entry
                    // Offsets in DIR1 are relative to the DATA chunk header (including "DATA" + size)

                    // First, try internal decompression
                    bool needsQuickBms = false;
                    var internalFailedIndices = new HashSet<int>();
                    for (int i = 0; i < entries.Count; i++)
                    {
                        var entry = entries[i];
                        var absoluteOffset = chunkStart + entry.Offset;

                        var currentPos = reader.BaseStream.Position;
                        reader.BaseStream.Seek(absoluteOffset, SeekOrigin.Begin);
                        var rawData = reader.ReadBytes(entry.Size);
                        reader.BaseStream.Seek(currentPos, SeekOrigin.Begin);

                        // Store original compressed data for later use
                        byte[] originalCompressed = (byte[])rawData.Clone();

                        byte[] finalData = rawData;
                        string decompressionMethod = "none";
                        if (entry.Algo != 0 && entry.DecompressedSize > 0)
                        {
                            finalData = Decompress(rawData, entry.DecompressedSize, entry.Algo);

                            // Check if decompression was successful
                            // The decompressed data should match the expected size AND have valid content
                            // EA Madden uses a complex Huffman-based LZ77 that our simple RefPack can't handle
                            bool sizeOk = finalData.Length == entry.DecompressedSize;
                            bool contentOk = EAMaddenRefPack.IsTdbSignature(finalData) ||
                                           EAMaddenRefPack.IsMmapSignature(finalData) ||
                                           (finalData.Length > 0 && finalData[0] == 0); // Empty/padding entries start with 0

                            if (!sizeOk || !contentOk)
                            {
                                needsQuickBms = true;
                                internalFailedIndices.Add(i);
                                decompressionMethod = "failed";
                                Log($"Entry {i}: size={finalData.Length}, expected={entry.DecompressedSize}, sizeOk={sizeOk}, contentOk={contentOk}, first bytes={GetFirstBytesHex(finalData, 4)}");
                            }
                            else
                            {
                                decompressionMethod = "internal";
                            }
                        }

                        entries[i] = entry with {
                            Data = finalData,
                            OriginalCompressedData = originalCompressed,
                            OriginalDecompressedData = finalData,  // Store original for modification detection
                            DecompressionMethod = decompressionMethod
                        };
                    }

                    // If internal decompression failed, try QuickBMS
                    if (needsQuickBms)
                    {
                        Log($"Internal decompression produced wrong size, attempting QuickBMS fallback...");
                        Log($"QuickBMS path set: {_quickBmsPath != null}");

                        if (_quickBmsPath != null && _quickBmsScript != null)
                        {
                            var quickBmsEntries = ExtractWithQuickBms(path);
                            if (quickBmsEntries != null && quickBmsEntries.Count == entries.Count)
                            {
                                Log($"QuickBMS extraction successful: {quickBmsEntries.Count} files");
                                // Merge QuickBMS decompressed data with existing entries
                                // This preserves OriginalCompressedData, Algo, and other metadata
                                for (int i = 0; i < entries.Count; i++)
                                {
                                    var decompressedData = quickBmsEntries[i].Data;
                                    entries[i] = entries[i] with {
                                        Data = decompressedData,
                                        OriginalDecompressedData = decompressedData,  // Store for modification detection
                                        DecompressionMethod = internalFailedIndices.Contains(i) ? "quickbms" : entries[i].DecompressionMethod
                                    };
                                }
                            }
                            else
                            {
                                Log($"QuickBMS extraction failed or count mismatch");
                            }
                        }
                    }
                    break;
            }

            // Move to next chunk
            reader.BaseStream.Seek(chunkStart + size, SeekOrigin.Begin);
        }

        return entries;
    }

    /// <summary>
    /// Decompresses data using the appropriate algorithm based on the COMP table algo field.
    /// </summary>
    /// <param name="input">The compressed input data.</param>
    /// <param name="decompressedSize">The expected decompressed size.</param>
    /// <param name="algo">The compression algorithm ID from the COMP table (0=none, 1=silence, 5=Huffman+LZ77).</param>
    /// <returns>The decompressed data, or input if already decompressed.</returns>
    private static byte[] Decompress(byte[] input, int decompressedSize, int algo = 5)
    {
        // Check if already decompressed (TDB or MMAP signature)
        if (EAMaddenRefPack.IsTdbSignature(input) || EAMaddenRefPack.IsMmapSignature(input))
        {
            return input;
        }

        switch (algo)
        {
            case 0:
                // Uncompressed
                return input;

            case 1:
                // TDCB Silence RLE
                return TdcbSilenceDecompressor.Decompress(input, decompressedSize);

            case 5:
                // Huffman+LZ77 (GCMP codec 5)
                try
                {
                    var result = HuffmanLZ77Decompressor.Decompress(input, decompressedSize);
                    if (result.Length == decompressedSize)
                        return result;
                }
                catch (Exception ex)
                {
                    Log($"HuffmanLZ77 failed: {ex.Message}, falling back to RefPack");
                }

                // Check if this is zlib compressed (not RefPack) - return as-is
                if (EAMaddenRefPack.IsZlibCompressed(input))
                    return input;

                // Fallback to EA RefPack
                return EAMaddenRefPack.Decompress(input, decompressedSize);

            default:
                Log($"Unknown compression algo {algo}, trying RefPack");
                if (EAMaddenRefPack.IsZlibCompressed(input))
                    return input;
                return EAMaddenRefPack.Decompress(input, decompressedSize);
        }
    }

    /// <summary>
    /// Extracts files using QuickBMS as a fallback for compression algorithms
    /// that the internal decompression doesn't handle.
    /// Only available on Windows (requires quickbms.exe).
    /// </summary>
    private static List<FileEntry>? ExtractWithQuickBms(string archivePath)
    {
        // Only attempt QuickBMS on Windows (requires quickbms.exe)
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Log("QuickBMS fallback not available on this platform (Windows only)");
            return null;
        }

        if (_quickBmsPath == null || _quickBmsScript == null)
            return null;

        if (!File.Exists(_quickBmsPath) || !File.Exists(_quickBmsScript))
            return null;

        try
        {
            // Create temp directory for extraction
            var tempDir = Path.Combine(Path.GetTempPath(), $"terf_extract_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                // Run QuickBMS
                var startInfo = new ProcessStartInfo
                {
                    FileName = _quickBmsPath,
                    Arguments = $"-o -N \"{_quickBmsScript}\" \"{archivePath}\" \"{tempDir}\"",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                Log($"Starting QuickBMS: {_quickBmsPath}");
                Log($"Arguments: -o -N \"{_quickBmsScript}\" \"{archivePath}\" \"{tempDir}\"");

                using var process = Process.Start(startInfo);
                if (process == null)
                {
                    Log("QuickBMS process failed to start");
                    return null;
                }

                var stdout = process.StandardOutput.ReadToEnd();
                var stderr = process.StandardError.ReadToEnd();
                process.WaitForExit(30000); // 30 second timeout

                Log($"QuickBMS exit code: {process.ExitCode}");
                if (!string.IsNullOrEmpty(stdout))
                    Log($"QuickBMS stdout: {stdout.Substring(0, Math.Min(500, stdout.Length))}");
                if (!string.IsNullOrEmpty(stderr))
                    Log($"QuickBMS stderr: {stderr}");

                if (process.ExitCode != 0)
                {
                    Log($"QuickBMS failed with exit code {process.ExitCode}");
                    return null;
                }

                // Read extracted files - QuickBMS with -N outputs numeric names without extension
                var files = Directory.GetFiles(tempDir)
                    .OrderBy(f =>
                    {
                        var name = Path.GetFileName(f);
                        // Handle both "0" and "00000000" numeric formats
                        return int.TryParse(name, out var num) ? num : int.MaxValue;
                    })
                    .ToArray();

                Log($"QuickBMS extracted {files.Length} files to {tempDir}");
                if (files.Length > 0)
                {
                    Log($"First file: {files[0]}");
                }

                var entries = new List<FileEntry>();
                for (int i = 0; i < files.Length; i++)
                {
                    var data = File.ReadAllBytes(files[i]);
                    // Check if it's a valid TDB
                    var isValidTdb = data.Length >= 2 && data[0] == 'D' && data[1] == 'B';
                    Log($"Entry {i}: {data.Length} bytes, valid TDB: {isValidTdb}");
                    entries.Add(new FileEntry(i, 0, data.Length, 0, data.Length) { Data = data });
                }

                return entries;
            }
            finally
            {
                // Cleanup temp directory
                try
                {
                    Directory.Delete(tempDir, true);
                }
                catch
                {
                    // Ignore cleanup errors
                }
            }
        }
        catch
        {
            return null;
        }
    }
}
