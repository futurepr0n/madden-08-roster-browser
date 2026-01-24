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
        /// </summary>
        public byte[] Data { get; init; } = Array.Empty<byte>();
    }

    /// <summary>
    /// Reads a TERF archive and returns all contained files (decompressed).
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
                    // Offsets are relative to the start of the DATA chunk header (chunkStart)
                    foreach (var entry in entries)
                    {
                        var absoluteOffset = chunkStart + entry.Offset;
                        
                        // Save current position
                        var currentPos = reader.BaseStream.Position;
                        
                        // Seek and read
                        reader.BaseStream.Seek(absoluteOffset, SeekOrigin.Begin);
                        var data = reader.ReadBytes(entry.Size);
                        
                        // Store data (replace entry in list)
                        // Note: List<T> is not great for replacing by index if we iterate via foreach, 
                        // but here we can't modify the collection inside foreach easily if using struct/record value semantics in a List.
                        // However, we are iterating a copy or we need to be careful.
                        // Actually, let's just update the list after the loop or use a for loop.
                    }

                    // Better approach for DATA:
                    for (int i = 0; i < entries.Count; i++)
                    {
                        var entry = entries[i];
                        var absoluteOffset = chunkStart + entry.Offset;
                        
                        var currentPos = reader.BaseStream.Position;
                        reader.BaseStream.Seek(absoluteOffset, SeekOrigin.Begin);
                        var rawData = reader.ReadBytes(entry.Size);
                        reader.BaseStream.Seek(currentPos, SeekOrigin.Begin);

                        byte[] finalData = rawData;
                        if (entry.Algo != 0 && entry.DecompressedSize > 0)
                        {
                            finalData = Decompress(rawData, entry.DecompressedSize);
                        }

                        entries[i] = entry with { Data = finalData };
                    }
                    break;
            }

            // Move to next chunk
            reader.BaseStream.Seek(chunkStart + size, SeekOrigin.Begin);
        }

        return entries;
    }

    private static byte[] Decompress(byte[] input, int decompressedSize)
    {
        var output = new byte[decompressedSize];
        int inPos = 0;
        int outPos = 0;

        while (inPos < input.Length && outPos < decompressedSize)
        {
            byte b0 = input[inPos++];

            // 00..7F: 2-byte command
            if ((b0 & 0x80) == 0)
            {
                if (inPos >= input.Length) break;
                byte b1 = input[inPos++];

                int literalLen = b0 & 0x03;
                int matchLen = ((b0 & 0x1C) >> 2) + 3;
                int matchOffset = ((b0 & 0x60) << 3) + b1 + 1;

                CopyLiterals(input, output, ref inPos, ref outPos, literalLen);
                CopyMatch(output, ref outPos, matchLen, matchOffset);
            }
            // 80..BF: 3-byte command
            else if ((b0 & 0xC0) == 0x80)
            {
                if (inPos + 1 >= input.Length) break;
                byte b1 = input[inPos++];
                byte b2 = input[inPos++];

                int literalLen = b1 >> 6; // Top 2 bits of b1
                int matchLen = (b0 & 0x3F) + 4;
                int matchOffset = ((b1 & 0x3F) << 8) + b2 + 1;

                CopyLiterals(input, output, ref inPos, ref outPos, literalLen);
                CopyMatch(output, ref outPos, matchLen, matchOffset);
            }
            // C0..DF: 4-byte command
            else if ((b0 & 0xE0) == 0xC0)
            {
                if (inPos + 2 >= input.Length) break;
                byte b1 = input[inPos++];
                byte b2 = input[inPos++];
                byte b3 = input[inPos++];

                int literalLen = b0 & 0x03;
                int matchLen = ((b0 & 0x0C) << 6) + b3 + 5;
                int matchOffset = ((b0 & 0x10) << 12) + (b1 << 8) + b2 + 1;

                CopyLiterals(input, output, ref inPos, ref outPos, literalLen);
                CopyMatch(output, ref outPos, matchLen, matchOffset);
            }
            // E0..FF: 1-byte command (Literal Run)
            else
            {
                int literalLen = ((b0 & 0x1F) << 2) + 4;
                CopyLiterals(input, output, ref inPos, ref outPos, literalLen);
            }
        }

        return output;
    }

    private static void CopyLiterals(byte[] input, byte[] output, ref int inPos, ref int outPos, int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (inPos < input.Length && outPos < output.Length)
                output[outPos++] = input[inPos++];
        }
    }

    private static void CopyMatch(byte[] output, ref int outPos, int count, int offset)
    {
        for (int i = 0; i < count; i++)
        {
            if (outPos < output.Length)
            {
                int src = outPos - offset;
                // Treat invalid offset as 0 padding, common in some loose implementations, 
                // though strictly it implies corrupted data or wrong algorithm.
                if (src >= 0)
                    output[outPos++] = output[src];
                else
                    output[outPos++] = 0;
            }
        }
    }
}
