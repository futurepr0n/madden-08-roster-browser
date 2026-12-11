using System.Text;

namespace Madden08.API.IO;

/// <summary>
/// Writes TERF format archives used in Madden 08.
/// Uses RefPack compression for modified entries to maintain game compatibility.
/// </summary>
public class TerfWriter
{
    /// <summary>
    /// Writes entries to a TERF archive file.
    /// Preserves original compression for unchanged entries.
    /// Compresses modified entries using RefPack (algo=5).
    /// </summary>
    public static void Write(string path, List<TerfReader.FileEntry> entries, string? sourcePath = null)
    {
        using var fs = File.Create(path);
        using var writer = new BinaryWriter(fs);

        int fileCount = entries.Count;

        // Process entries - use original compressed data if unchanged,
        // compress modified entries with RefPack
        var processedEntries = new List<(byte[] Data, int Algo, int DecompSize)>();

        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];

            // Check if entry is unchanged by comparing Data against original decompressed data
            bool isUnchanged = entry.OriginalDecompressedData.Length > 0 &&
                               entry.Data.SequenceEqual(entry.OriginalDecompressedData);

            if (isUnchanged)
            {
                if (entry.Algo != 0 && entry.OriginalCompressedData.Length > 0)
                {
                    // Originally compressed and unchanged - preserve original compressed bytes
                    processedEntries.Add((entry.OriginalCompressedData, entry.Algo, entry.DecompressedSize));
                }
                else
                {
                    // Originally uncompressed and unchanged - preserve as-is
                    processedEntries.Add((entry.Data, 0, entry.Data.Length));
                }
                continue;
            }

            // Entry was modified - store uncompressed (algo=0)
            // NOTE: The game's GCMP codec 5 uses a proprietary Huffman+LZ77 format.
            // RefPackCompression is a DIFFERENT algorithm (QFS/RefPack) and produces
            // incompatible output that crashes the game. The game accepts uncompressed
            // entries (algo=0) without issue — this is verified working in-game
            // (e.g., the JINX modded GAMEDATA.dat stores entry 53 uncompressed).
            Console.WriteLine($"[TerfWriter] Entry {i} modified, stored uncompressed: {entry.Data.Length} bytes");
            processedEntries.Add((entry.Data, 0, entry.Data.Length));
        }

        // Calculate sizes using original TERF format
        // Sections are padded to 128-byte boundaries
        int terfHeaderSize = 128;

        int dir1RawSize = fileCount * 8;
        int dir1ChunkSize = RoundUp(8 + dir1RawSize, 128);
        int dir1PaddingSize = dir1ChunkSize - 8 - dir1RawSize;

        int compRawSize = fileCount * 8;
        int compChunkSize = RoundUp(8 + compRawSize, 128);
        int compPaddingSize = compChunkSize - 8 - compRawSize;

        // Calculate data offsets (relative to DATA chunk start)
        var dataOffsets = new List<int>();
        int currentOffset = 128;  // First entry at 128-byte aligned position
        for (int i = 0; i < processedEntries.Count; i++)
        {
            dataOffsets.Add(currentOffset);
            currentOffset += processedEntries[i].Data.Length;
            currentOffset = RoundUp(currentOffset, 128);
        }
        int dataChunkSize = currentOffset;

        // === TERF Header (128 bytes) ===
        writer.Write(Encoding.ASCII.GetBytes("TERF"));
        writer.Write(terfHeaderSize);
        writer.Write((byte)0x02);
        writer.Write((byte)0x02);
        writer.Write((byte)0x00);
        writer.Write((byte)0x05);
        writer.Write((byte)0x80);
        writer.Write((byte)0x00);
        writer.Write((short)fileCount);
        writer.Write(new byte[112]);

        // === DIR1 Section ===
        writer.Write(Encoding.ASCII.GetBytes("DIR1"));
        writer.Write(dir1ChunkSize);
        for (int i = 0; i < processedEntries.Count; i++)
        {
            writer.Write(dataOffsets[i]);
            writer.Write(processedEntries[i].Data.Length);
        }
        if (dir1PaddingSize > 0)
            writer.Write(new byte[dir1PaddingSize]);

        // === COMP Section ===
        writer.Write(Encoding.ASCII.GetBytes("COMP"));
        writer.Write(compChunkSize);
        foreach (var entry in processedEntries)
        {
            writer.Write(entry.Algo);
            writer.Write(entry.DecompSize);
        }
        if (compPaddingSize > 0)
            writer.Write(new byte[compPaddingSize]);

        // === DATA Section ===
        writer.Write(Encoding.ASCII.GetBytes("DATA"));
        writer.Write(dataChunkSize);
        writer.Write(new byte[120]);  // Initial padding (128 - 8 header = 120)

        // Write entries with alignment padding
        for (int i = 0; i < processedEntries.Count; i++)
        {
            writer.Write(processedEntries[i].Data);

            if (i < processedEntries.Count - 1)
            {
                int entryEnd = dataOffsets[i] + processedEntries[i].Data.Length;
                int paddingNeeded = dataOffsets[i + 1] - entryEnd;
                if (paddingNeeded > 0)
                    writer.Write(new byte[paddingNeeded]);
            }
            else
            {
                int entryEnd = dataOffsets[i] + processedEntries[i].Data.Length;
                int paddingNeeded = RoundUp(entryEnd, 128) - entryEnd;
                if (paddingNeeded > 0)
                    writer.Write(new byte[paddingNeeded]);
            }
        }

        var finalSize = writer.BaseStream.Length;
        Console.WriteLine($"[TerfWriter] Wrote {fileCount} entries, total size: {finalSize} bytes");
    }

    private static int RoundUp(int value, int alignment)
    {
        return ((value + alignment - 1) / alignment) * alignment;
    }
}
