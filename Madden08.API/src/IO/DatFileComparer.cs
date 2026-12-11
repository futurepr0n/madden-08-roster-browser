using System.Text;

namespace Madden08.API.IO;

/// <summary>
/// Compares TERF/DAT files to identify structural differences.
/// Used for debugging save file incompatibility issues.
/// </summary>
public static class DatFileComparer
{
    /// <summary>
    /// Detailed structure info for a TERF file.
    /// </summary>
    public record TerfStructure
    {
        public string FilePath { get; init; } = "";
        public long FileSize { get; init; }

        // Raw header bytes
        public byte[] TerfHeader { get; init; } = Array.Empty<byte>();
        public byte[] Dir1Header { get; init; } = Array.Empty<byte>();
        public byte[] CompHeader { get; init; } = Array.Empty<byte>();
        public byte[] DataHeader { get; init; } = Array.Empty<byte>();

        // Parsed values
        public int FileCount { get; init; }
        public int TerfChunkSize { get; init; }
        public int Dir1ChunkSize { get; init; }
        public int CompChunkSize { get; init; }
        public int DataChunkSize { get; init; }

        // Section offsets
        public long TerfOffset { get; init; }
        public long Dir1Offset { get; init; }
        public long CompOffset { get; init; }
        public long DataOffset { get; init; }

        // Entry details
        public List<EntryInfo> Entries { get; init; } = new();

        // Trailing bytes after DATA section
        public int TrailingBytes { get; init; }
        public byte[] TrailingData { get; init; } = Array.Empty<byte>();
    }

    public record EntryInfo
    {
        public int Index { get; init; }
        public int Offset { get; init; }
        public int CompressedSize { get; init; }
        public int Algo { get; init; }
        public int DecompressedSize { get; init; }
        public byte[] FirstBytes { get; init; } = Array.Empty<byte>();  // First 32 bytes of compressed data
        public uint Crc32 { get; init; }  // CRC of entire compressed data
    }

    /// <summary>
    /// Reads raw TERF structure without decompressing data.
    /// </summary>
    public static TerfStructure ReadRawStructure(string path)
    {
        using var fs = File.OpenRead(path);
        using var reader = new BinaryReader(fs);

        var structure = new TerfStructure
        {
            FilePath = path,
            FileSize = fs.Length
        };

        var entries = new List<EntryInfo>();
        int fileCount = 0;

        long terfOffset = 0, dir1Offset = 0, compOffset = 0, dataOffset = 0;
        int terfSize = 0, dir1Size = 0, compSize = 0, dataSize = 0;
        byte[] terfHeader = Array.Empty<byte>(), dir1Header = Array.Empty<byte>();
        byte[] compHeader = Array.Empty<byte>(), dataHeader = Array.Empty<byte>();

        // Temporary storage for DIR1 entries (offset, size)
        var dirEntries = new List<(int offset, int size)>();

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
                    terfOffset = chunkStart;
                    terfSize = size;
                    reader.BaseStream.Seek(chunkStart, SeekOrigin.Begin);
                    terfHeader = reader.ReadBytes(Math.Min(size, 64));  // Read full header
                    reader.BaseStream.Seek(chunkStart + 8, SeekOrigin.Begin);
                    reader.ReadBytes(6);  // Skip inner magic + dummy
                    fileCount = reader.ReadInt16();
                    break;

                case "DIR1":
                    dir1Offset = chunkStart;
                    dir1Size = size;
                    reader.BaseStream.Seek(chunkStart, SeekOrigin.Begin);
                    dir1Header = reader.ReadBytes(8);  // Just the chunk header
                    reader.BaseStream.Seek(chunkStart + 8, SeekOrigin.Begin);

                    for (int i = 0; i < fileCount; i++)
                    {
                        var offset = reader.ReadInt32();
                        var entrySize = reader.ReadInt32();
                        dirEntries.Add((offset, entrySize));
                    }
                    break;

                case "COMP":
                    compOffset = chunkStart;
                    compSize = size;
                    reader.BaseStream.Seek(chunkStart, SeekOrigin.Begin);
                    compHeader = reader.ReadBytes(8);
                    reader.BaseStream.Seek(chunkStart + 8, SeekOrigin.Begin);

                    for (int i = 0; i < fileCount; i++)
                    {
                        var algo = reader.ReadInt32();
                        var decompSize = reader.ReadInt32();

                        if (i < dirEntries.Count)
                        {
                            entries.Add(new EntryInfo
                            {
                                Index = i,
                                Offset = dirEntries[i].offset,
                                CompressedSize = dirEntries[i].size,
                                Algo = algo,
                                DecompressedSize = decompSize
                            });
                        }
                    }
                    break;

                case "DATA":
                    dataOffset = chunkStart;
                    dataSize = size;
                    reader.BaseStream.Seek(chunkStart, SeekOrigin.Begin);
                    dataHeader = reader.ReadBytes(8);

                    // Read first bytes and compute CRC for each entry
                    for (int i = 0; i < entries.Count; i++)
                    {
                        var entry = entries[i];
                        var absoluteOffset = chunkStart + entry.Offset;
                        reader.BaseStream.Seek(absoluteOffset, SeekOrigin.Begin);

                        var data = reader.ReadBytes(entry.CompressedSize);
                        var firstBytes = data.Take(32).ToArray();
                        var crc = ComputeCrc32(data);

                        entries[i] = entry with { FirstBytes = firstBytes, Crc32 = crc };
                    }
                    break;
            }

            reader.BaseStream.Seek(chunkStart + size, SeekOrigin.Begin);
        }

        // Check for trailing bytes
        long expectedEnd = dataOffset + dataSize;
        int trailingBytes = (int)(fs.Length - expectedEnd);
        byte[] trailingData = Array.Empty<byte>();

        if (trailingBytes > 0)
        {
            reader.BaseStream.Seek(expectedEnd, SeekOrigin.Begin);
            trailingData = reader.ReadBytes(Math.Min(trailingBytes, 64));
        }

        return structure with
        {
            FileCount = fileCount,
            TerfOffset = terfOffset,
            TerfChunkSize = terfSize,
            TerfHeader = terfHeader,
            Dir1Offset = dir1Offset,
            Dir1ChunkSize = dir1Size,
            Dir1Header = dir1Header,
            CompOffset = compOffset,
            CompChunkSize = compSize,
            CompHeader = compHeader,
            DataOffset = dataOffset,
            DataChunkSize = dataSize,
            DataHeader = dataHeader,
            Entries = entries,
            TrailingBytes = trailingBytes,
            TrailingData = trailingData
        };
    }

    /// <summary>
    /// Compares two TERF files and returns a detailed report.
    /// </summary>
    public static string Compare(string path1, string path2)
    {
        var s1 = ReadRawStructure(path1);
        var s2 = ReadRawStructure(path2);

        var sb = new StringBuilder();
        sb.AppendLine("=== TERF FILE COMPARISON ===");
        sb.AppendLine();
        sb.AppendLine($"File 1: {Path.GetFileName(path1)}");
        sb.AppendLine($"File 2: {Path.GetFileName(path2)}");
        sb.AppendLine();

        // File sizes
        sb.AppendLine("--- FILE SIZE ---");
        sb.AppendLine($"  File 1: {s1.FileSize:N0} bytes");
        sb.AppendLine($"  File 2: {s2.FileSize:N0} bytes");
        sb.AppendLine($"  Diff: {s2.FileSize - s1.FileSize:+#;-#;0} bytes");
        sb.AppendLine();

        // Entry counts
        sb.AppendLine("--- ENTRY COUNT ---");
        sb.AppendLine($"  File 1: {s1.FileCount} entries");
        sb.AppendLine($"  File 2: {s2.FileCount} entries");
        if (s1.FileCount != s2.FileCount)
            sb.AppendLine($"  *** MISMATCH ***");
        sb.AppendLine();

        // Chunk sizes
        sb.AppendLine("--- CHUNK SIZES ---");
        sb.AppendLine($"  TERF: {s1.TerfChunkSize} vs {s2.TerfChunkSize}");
        sb.AppendLine($"  DIR1: {s1.Dir1ChunkSize} vs {s2.Dir1ChunkSize}");
        sb.AppendLine($"  COMP: {s1.CompChunkSize} vs {s2.CompChunkSize}");
        sb.AppendLine($"  DATA: {s1.DataChunkSize} vs {s2.DataChunkSize}");
        sb.AppendLine();

        // Header comparison
        sb.AppendLine("--- TERF HEADER (first 16 bytes) ---");
        sb.AppendLine($"  File 1: {BitConverter.ToString(s1.TerfHeader.Take(16).ToArray())}");
        sb.AppendLine($"  File 2: {BitConverter.ToString(s2.TerfHeader.Take(16).ToArray())}");
        if (!s1.TerfHeader.Take(16).SequenceEqual(s2.TerfHeader.Take(16)))
            sb.AppendLine($"  *** HEADERS DIFFER ***");
        sb.AppendLine();

        // Section offsets
        sb.AppendLine("--- SECTION OFFSETS ---");
        sb.AppendLine($"  TERF: {s1.TerfOffset} vs {s2.TerfOffset}");
        sb.AppendLine($"  DIR1: {s1.Dir1Offset} vs {s2.Dir1Offset}");
        sb.AppendLine($"  COMP: {s1.CompOffset} vs {s2.CompOffset}");
        sb.AppendLine($"  DATA: {s1.DataOffset} vs {s2.DataOffset}");
        sb.AppendLine();

        // Trailing bytes
        sb.AppendLine("--- TRAILING BYTES ---");
        sb.AppendLine($"  File 1: {s1.TrailingBytes} bytes");
        sb.AppendLine($"  File 2: {s2.TrailingBytes} bytes");
        if (s1.TrailingBytes > 0)
            sb.AppendLine($"  File 1 trailing: {BitConverter.ToString(s1.TrailingData)}");
        if (s2.TrailingBytes > 0)
            sb.AppendLine($"  File 2 trailing: {BitConverter.ToString(s2.TrailingData)}");
        sb.AppendLine();

        // Entry-by-entry comparison
        sb.AppendLine("--- ENTRY COMPARISON ---");
        int minEntries = Math.Min(s1.Entries.Count, s2.Entries.Count);
        int differences = 0;

        for (int i = 0; i < minEntries; i++)
        {
            var e1 = s1.Entries[i];
            var e2 = s2.Entries[i];

            bool differs = e1.Algo != e2.Algo ||
                          e1.CompressedSize != e2.CompressedSize ||
                          e1.DecompressedSize != e2.DecompressedSize ||
                          e1.Crc32 != e2.Crc32;

            if (differs)
            {
                differences++;
                sb.AppendLine($"  Entry {i}: DIFFERENT");
                sb.AppendLine($"    Algo:           {e1.Algo} vs {e2.Algo}");
                sb.AppendLine($"    CompressedSize: {e1.CompressedSize} vs {e2.CompressedSize}");
                sb.AppendLine($"    DecompSize:     {e1.DecompressedSize} vs {e2.DecompressedSize}");
                sb.AppendLine($"    CRC32:          0x{e1.Crc32:X8} vs 0x{e2.Crc32:X8}");
                sb.AppendLine($"    Offset:         {e1.Offset} vs {e2.Offset}");
                sb.AppendLine($"    First bytes 1:  {BitConverter.ToString(e1.FirstBytes.Take(16).ToArray())}");
                sb.AppendLine($"    First bytes 2:  {BitConverter.ToString(e2.FirstBytes.Take(16).ToArray())}");
            }
        }

        sb.AppendLine();
        sb.AppendLine($"Total differences: {differences} / {minEntries} entries");

        // Summary of all entries with their algo values
        sb.AppendLine();
        sb.AppendLine("--- ALL ENTRIES SUMMARY ---");
        sb.AppendLine("Entry | File1 Algo | File2 Algo | File1 Size | File2 Size | Same CRC?");
        sb.AppendLine("------|------------|------------|------------|------------|----------");
        for (int i = 0; i < minEntries; i++)
        {
            var e1 = s1.Entries[i];
            var e2 = s2.Entries[i];
            var sameCrc = e1.Crc32 == e2.Crc32 ? "Yes" : "No";
            sb.AppendLine($"{i,5} | {e1.Algo,10} | {e2.Algo,10} | {e1.CompressedSize,10} | {e2.CompressedSize,10} | {sameCrc}");
        }

        return sb.ToString();
    }

    /// <summary>
    /// Three-way comparison: clean, working-modified, and broken output.
    /// </summary>
    public static string CompareThree(string cleanPath, string workingModPath, string brokenPath)
    {
        var clean = ReadRawStructure(cleanPath);
        var working = ReadRawStructure(workingModPath);
        var broken = ReadRawStructure(brokenPath);

        var sb = new StringBuilder();
        sb.AppendLine("=== THREE-WAY TERF COMPARISON ===");
        sb.AppendLine();
        sb.AppendLine($"Clean:   {Path.GetFileName(cleanPath)}");
        sb.AppendLine($"Working: {Path.GetFileName(workingModPath)}");
        sb.AppendLine($"Broken:  {Path.GetFileName(brokenPath)}");
        sb.AppendLine();

        // File sizes
        sb.AppendLine("--- FILE SIZE ---");
        sb.AppendLine($"  Clean:   {clean.FileSize:N0} bytes");
        sb.AppendLine($"  Working: {working.FileSize:N0} bytes");
        sb.AppendLine($"  Broken:  {broken.FileSize:N0} bytes");
        sb.AppendLine();

        // TERF headers
        sb.AppendLine("--- TERF HEADER (16 bytes) ---");
        sb.AppendLine($"  Clean:   {BitConverter.ToString(clean.TerfHeader.Take(16).ToArray())}");
        sb.AppendLine($"  Working: {BitConverter.ToString(working.TerfHeader.Take(16).ToArray())}");
        sb.AppendLine($"  Broken:  {BitConverter.ToString(broken.TerfHeader.Take(16).ToArray())}");

        bool workingMatchesClean = clean.TerfHeader.Take(16).SequenceEqual(working.TerfHeader.Take(16));
        bool brokenMatchesClean = clean.TerfHeader.Take(16).SequenceEqual(broken.TerfHeader.Take(16));
        sb.AppendLine($"  Working matches Clean: {workingMatchesClean}");
        sb.AppendLine($"  Broken matches Clean:  {brokenMatchesClean}");
        sb.AppendLine();

        // Section offsets
        sb.AppendLine("--- SECTION OFFSETS ---");
        sb.AppendLine($"  TERF: Clean={clean.TerfOffset}, Working={working.TerfOffset}, Broken={broken.TerfOffset}");
        sb.AppendLine($"  DIR1: Clean={clean.Dir1Offset}, Working={working.Dir1Offset}, Broken={broken.Dir1Offset}");
        sb.AppendLine($"  COMP: Clean={clean.CompOffset}, Working={working.CompOffset}, Broken={broken.CompOffset}");
        sb.AppendLine($"  DATA: Clean={clean.DataOffset}, Working={working.DataOffset}, Broken={broken.DataOffset}");
        sb.AppendLine();

        // Chunk sizes
        sb.AppendLine("--- CHUNK SIZES ---");
        sb.AppendLine($"  TERF: Clean={clean.TerfChunkSize}, Working={working.TerfChunkSize}, Broken={broken.TerfChunkSize}");
        sb.AppendLine($"  DIR1: Clean={clean.Dir1ChunkSize}, Working={working.Dir1ChunkSize}, Broken={broken.Dir1ChunkSize}");
        sb.AppendLine($"  COMP: Clean={clean.CompChunkSize}, Working={working.CompChunkSize}, Broken={broken.CompChunkSize}");
        sb.AppendLine($"  DATA: Clean={clean.DataChunkSize}, Working={working.DataChunkSize}, Broken={broken.DataChunkSize}");
        sb.AppendLine();

        // Trailing bytes
        sb.AppendLine("--- TRAILING BYTES ---");
        sb.AppendLine($"  Clean:   {clean.TrailingBytes} bytes");
        sb.AppendLine($"  Working: {working.TrailingBytes} bytes");
        sb.AppendLine($"  Broken:  {broken.TrailingBytes} bytes");
        sb.AppendLine();

        // Entry-by-entry comparison
        sb.AppendLine("--- ENTRY COMPARISON ---");
        int minEntries = Math.Min(Math.Min(clean.Entries.Count, working.Entries.Count), broken.Entries.Count);

        sb.AppendLine("Entry | Clean Algo | Working Algo | Broken Algo | Working=Clean? | Broken=Clean?");
        sb.AppendLine("------|------------|--------------|-------------|----------------|---------------");

        for (int i = 0; i < minEntries; i++)
        {
            var c = clean.Entries[i];
            var w = working.Entries[i];
            var b = broken.Entries[i];

            var workingMatch = c.Crc32 == w.Crc32 ? "Yes" : "No";
            var brokenMatch = c.Crc32 == b.Crc32 ? "Yes" : "No";

            sb.AppendLine($"{i,5} | {c.Algo,10} | {w.Algo,12} | {b.Algo,11} | {workingMatch,14} | {brokenMatch}");
        }

        sb.AppendLine();

        // Highlight key differences
        sb.AppendLine("--- KEY FINDINGS ---");

        // Check if working modified file uses compression
        var workingCompressed = working.Entries.Any(e => e.Algo != 0);
        var brokenCompressed = broken.Entries.Any(e => e.Algo != 0);
        sb.AppendLine($"  Working file uses compression: {workingCompressed}");
        sb.AppendLine($"  Broken file uses compression:  {brokenCompressed}");

        // Count matching entries
        int workingMatches = 0, brokenMatches = 0;
        for (int i = 0; i < minEntries; i++)
        {
            if (clean.Entries[i].Crc32 == working.Entries[i].Crc32) workingMatches++;
            if (clean.Entries[i].Crc32 == broken.Entries[i].Crc32) brokenMatches++;
        }
        sb.AppendLine($"  Entries matching clean (CRC): Working={workingMatches}/{minEntries}, Broken={brokenMatches}/{minEntries}");

        return sb.ToString();
    }

    /// <summary>
    /// Dumps detailed info about a single file.
    /// </summary>
    public static string DumpStructure(string path)
    {
        var s = ReadRawStructure(path);
        var sb = new StringBuilder();

        sb.AppendLine($"=== TERF STRUCTURE: {Path.GetFileName(path)} ===");
        sb.AppendLine();
        sb.AppendLine($"File Size: {s.FileSize:N0} bytes");
        sb.AppendLine($"Entry Count: {s.FileCount}");
        sb.AppendLine();

        sb.AppendLine("--- SECTIONS ---");
        sb.AppendLine($"  TERF @ {s.TerfOffset}, size={s.TerfChunkSize}");
        sb.AppendLine($"  DIR1 @ {s.Dir1Offset}, size={s.Dir1ChunkSize}");
        sb.AppendLine($"  COMP @ {s.CompOffset}, size={s.CompChunkSize}");
        sb.AppendLine($"  DATA @ {s.DataOffset}, size={s.DataChunkSize}");
        sb.AppendLine();

        sb.AppendLine("--- TERF HEADER (raw) ---");
        sb.AppendLine($"  {BitConverter.ToString(s.TerfHeader)}");
        sb.AppendLine();

        sb.AppendLine("--- ENTRIES ---");
        sb.AppendLine("Index | Offset | CompSize | Algo | DecompSize | CRC32    | First 16 Bytes");
        sb.AppendLine("------|--------|----------|------|------------|----------|---------------");

        foreach (var e in s.Entries)
        {
            var firstBytes = BitConverter.ToString(e.FirstBytes.Take(16).ToArray()).Replace("-", " ");
            sb.AppendLine($"{e.Index,5} | {e.Offset,6} | {e.CompressedSize,8} | {e.Algo,4} | {e.DecompressedSize,10} | {e.Crc32:X8} | {firstBytes}");
        }

        if (s.TrailingBytes > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"--- TRAILING BYTES: {s.TrailingBytes} ---");
            sb.AppendLine($"  {BitConverter.ToString(s.TrailingData)}");
        }

        return sb.ToString();
    }

    /// <summary>
    /// Simple CRC32 computation.
    /// </summary>
    private static uint ComputeCrc32(byte[] data)
    {
        const uint polynomial = 0xEDB88320;
        uint crc = 0xFFFFFFFF;

        foreach (byte b in data)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
            {
                if ((crc & 1) != 0)
                    crc = (crc >> 1) ^ polynomial;
                else
                    crc >>= 1;
            }
        }

        return ~crc;
    }
}
