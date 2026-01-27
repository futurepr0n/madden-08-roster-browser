using Madden08.API.IO;

namespace Madden08.API.Diagnostics;

public class DatFileDiagnostics
{
    public static void Analyze(string filePath)
    {
        Console.WriteLine($"=== DAT File Diagnostics: {Path.GetFileName(filePath)} ===");
        Console.WriteLine($"File size: {new FileInfo(filePath).Length:N0} bytes");

        try
        {
            var entries = TerfReader.Read(filePath);
            Console.WriteLine($"Total entries: {entries.Count}");

            int compressedCount = entries.Count(e => e.Algo != 0);
            int uncompressedCount = entries.Count(e => e.Algo == 0);

            Console.WriteLine($"Compressed entries: {compressedCount} (algo=5)");
            Console.WriteLine($"Uncompressed entries: {uncompressedCount} (algo=0)");

            Console.WriteLine($"\n=== First 10 Entries ===");
            for (int i = 0; i < Math.Min(10, entries.Count); i++)
            {
                var entry = entries[i];
                var data = entry.Data;

                Console.WriteLine($"\nEntry {i}:");
                Console.WriteLine($"  Size: {data.Length:N0} bytes");
                Console.WriteLine($"  Algo: {entry.Algo}");
                Console.WriteLine($"  DecompSize: {entry.DecompressedSize:N0}");

                if (data.Length >= 4)
                {
                    var magic = System.Text.Encoding.ASCII.GetString(data, 0, 4);
                    Console.WriteLine($"  Magic: {magic}");

                    if (magic == "MMAP")
                    {
                        // Try to parse MMAP
                        var mmapResult = MMAPReader.Parse(data);
                        Console.WriteLine($"  MMAP Valid: {mmapResult.IsValid}");
                        if (!mmapResult.IsValid)
                        {
                            Console.WriteLine($"  MMAP Error: {mmapResult.ErrorMessage}");

                            // Check palette location
                            var ms = new System.IO.MemoryStream(data);
                            var reader = new System.IO.BinaryReader(ms);
                            reader.BaseStream.Seek(28, System.IO.SeekOrigin.Begin);
                            int paletteDescOffset = reader.ReadInt32();
                            Console.WriteLine($"  Palette descriptor offset: {paletteDescOffset}");

                            if (paletteDescOffset > 0 && paletteDescOffset + 12 <= data.Length)
                            {
                                reader.BaseStream.Seek(paletteDescOffset + 8, System.IO.SeekOrigin.Begin);
                                int paletteOffset = reader.ReadInt32();
                                Console.WriteLine($"  Palette data offset: {paletteOffset}");
                                Console.WriteLine($"  Data length: {data.Length}");
                                Console.WriteLine($"  Palette end: {paletteOffset + 1024}");
                                Console.WriteLine($"  Palette fits: {(paletteOffset + 1024 <= data.Length ? "YES" : "NO")}");
                            }
                        }
                        else
                        {
                            Console.WriteLine($"  Dimensions: {mmapResult.Width}x{mmapResult.Height}");
                        }
                    }
                    else if (magic == "DDS ")
                    {
                        var ddsResult = DDSReader.Parse(data);
                        Console.WriteLine($"  DDS Valid: {ddsResult.IsValid}");
                        if (!ddsResult.IsValid)
                        {
                            Console.WriteLine($"  DDS Error: {ddsResult.ErrorMessage}");
                        }
                    }
                    else
                    {
                        Console.WriteLine($"  Format: Unknown");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"\nERROR: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
        }

        Console.WriteLine("\n=== End Diagnostics ===");
    }
}
