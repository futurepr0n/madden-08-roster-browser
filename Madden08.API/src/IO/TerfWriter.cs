using System.Text;

namespace Madden08.API.IO;

/// <summary>
/// Writes TERF format archives used in Madden 08.
/// </summary>
public class TerfWriter
{
    /// <summary>
    /// Writes entries to a TERF archive file.
    /// </summary>
    public static void Write(string path, List<TerfReader.FileEntry> entries)
    {
        using var fs = File.Create(path);
        using var writer = new BinaryWriter(fs);

        int fileCount = entries.Count;

        // Prepare entries - preserve compression for unmodified entries
        // RefPackCompressor currently just copies bytes, so we keep existing compression
        var processedEntries = new List<(byte[] Data, int Algo, int DecompSize)>();
        foreach (var entry in entries)
        {
            // Preserve original compression algorithm and decompressed size
            processedEntries.Add((entry.Data, entry.Algo, entry.DecompressedSize));
        }

        // Calculate sizes
        int terfHeaderSize = 16;  // TERF(4) + size(4) + TERF(4) + dummy(2) + count(2)
        int dir1Size = 8 + fileCount * 8;  // DIR1(4) + size(4) + entries
        int compSize = 8 + fileCount * 8;  // COMP(4) + size(4) + entries
        int dataContentSize = processedEntries.Sum(e => e.Data.Length);
        int dataSize = 8 + dataContentSize;  // DATA(4) + size(4) + content

        int totalSize = terfHeaderSize + dir1Size + compSize + dataSize;

        // === TERF Header ===
        writer.Write(Encoding.ASCII.GetBytes("TERF"));
        writer.Write(terfHeaderSize);  // Size of TERF chunk only, NOT total file size
        writer.Write(Encoding.ASCII.GetBytes("TERF"));  // Embedded magic
        writer.Write((short)0);  // Dummy
        writer.Write((short)fileCount);

        // === DIR1 Section ===
        writer.Write(Encoding.ASCII.GetBytes("DIR1"));
        writer.Write(dir1Size);

        // Calculate data offsets (relative to DATA chunk start, after DATA header)
        // Offsets are relative to DATA chunk start, so we just skip the DATA header (8 bytes)
        int dataOffset = 8;  // Start after DATA header (4 bytes magic + 4 bytes size)
        foreach (var entry in processedEntries)
        {
            writer.Write(dataOffset);
            writer.Write(entry.Data.Length);
            dataOffset += entry.Data.Length;  // Next entry starts after this one's data
        }

        // === COMP Section ===
        writer.Write(Encoding.ASCII.GetBytes("COMP"));
        writer.Write(compSize);
        foreach (var entry in processedEntries)
        {
            writer.Write(entry.Algo);
            writer.Write(entry.DecompSize);
        }

        // === DATA Section ===
        writer.Write(Encoding.ASCII.GetBytes("DATA"));
        writer.Write(dataSize);
        foreach (var entry in processedEntries)
        {
            writer.Write(entry.Data);
        }
    }
}
