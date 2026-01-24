using System.Text;

namespace Madden08.API.IO;

public class TerfReader
{
    public record FileEntry(int Index, int Offset, int Size, int Algo = 0, int DecompressedSize = 0)
    {
        public byte[] Data { get; init; } = Array.Empty<byte>();
    }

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
                        var data = reader.ReadBytes(entry.Size);
                        reader.BaseStream.Seek(currentPos, SeekOrigin.Begin);

                        entries[i] = entry with { Data = data };
                    }
                    break;
            }

            // Move to next chunk
            reader.BaseStream.Seek(chunkStart + size, SeekOrigin.Begin);
        }

        return entries;
    }
}
