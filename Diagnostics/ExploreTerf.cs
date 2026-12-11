// Quick TERF explorer for .dat archives
// Run with: dotnet run -- terf [filepath|scan]

using System.Text;
using Madden08.API.IO;

public static class ExploreTerf
{
    public static void Run(string? filePath = null)
    {
        // Special mode: scan all .dat files for playbook signatures
        if (filePath?.Equals("scan", StringComparison.OrdinalIgnoreCase) == true)
        {
            ScanAllDatFiles();
            return;
        }

        var datPath = filePath ?? @"C:\Users\Mark\Development\fatboy-football\orig\pc\data0\PLADATA.dat";

        Console.WriteLine("=================================================");
        Console.WriteLine($"TERF Archive Explorer");
        Console.WriteLine("=================================================");
        Console.WriteLine($"File: {datPath}\n");

        if (!File.Exists(datPath))
        {
            Console.WriteLine("File not found!");
            return;
        }

        var entries = TerfReader.Read(datPath);
        Console.WriteLine($"Found {entries.Count} embedded files\n");

        foreach (var entry in entries)
        {
            var size = entry.Data.Length;
            var header = size >= 4 ? Encoding.ASCII.GetString(entry.Data, 0, Math.Min(4, size)) : "N/A";
            // Clean non-printable chars
            header = new string(header.Select(c => c >= 32 && c < 127 ? c : '.').ToArray());

            var algo = entry.Algo == 0 ? "None" : entry.Algo == 5 ? "RefPack" : $"Algo{entry.Algo}";

            // Search for playbook table signatures
            var foundSigs = FindPlaybookSignatures(entry.Data);

            // Only show detailed output for entries with playbook signatures or first few entries
            if (foundSigs.Count > 0 || entry.Index < 3)
            {
                Console.WriteLine($"--- Entry {entry.Index} ---");
                Console.WriteLine($"  Size: {size:N0} bytes ({size / 1024.0:F1} KB)");
                Console.WriteLine($"  Compression: {algo}, Decompressed: {entry.DecompressedSize:N0}");
                Console.WriteLine($"  Header: '{header}'");

                if (foundSigs.Count > 0)
                {
                    Console.WriteLine($"  ** PLAYBOOK TABLES FOUND: {string.Join(", ", foundSigs)}");
                }

                // Hex dump first 128 bytes
                Console.WriteLine("  Hex dump (first 128 bytes):");
                for (int i = 0; i < Math.Min(128, size); i += 16)
                {
                    var hex = new StringBuilder();
                    var ascii = new StringBuilder();
                    for (int j = 0; j < 16 && i + j < size; j++)
                    {
                        var b = entry.Data[i + j];
                        hex.Append($"{b:X2} ");
                        ascii.Append(b >= 32 && b < 127 ? (char)b : '.');
                    }
                    Console.WriteLine($"    {i:X4}: {hex,-48} {ascii}");
                }
                Console.WriteLine();
            }
        }

        // Extract Entry 0 if it has playbook data
        var entry0Sigs = entries.Count > 0 ? FindPlaybookSignatures(entries[0].Data) : new List<string>();
        if (entry0Sigs.Count > 0)
        {
            var outPath = Path.Combine(
                Path.GetDirectoryName(datPath) ?? ".",
                Path.GetFileNameWithoutExtension(datPath) + "_entry0.tdb");
            File.WriteAllBytes(outPath, entries[0].Data);
            Console.WriteLine($"Extracted Entry 0 to: {outPath}");
        }

        Console.WriteLine("=================================================");
    }

    private static void ScanAllDatFiles()
    {
        Console.WriteLine("=================================================");
        Console.WriteLine("Scanning ALL .dat files for playbook signatures");
        Console.WriteLine("=================================================\n");

        var basePath = @"C:\Users\Mark\Development\fatboy-football\orig\pc";
        var datFiles = Directory.GetFiles(basePath, "*.dat", SearchOption.AllDirectories);

        Console.WriteLine($"Found {datFiles.Length} .dat files to scan\n");

        var results = new List<(string File, int Entry, List<string> Sigs, int Size)>();

        foreach (var datFile in datFiles)
        {
            try
            {
                var entries = TerfReader.Read(datFile);
                foreach (var entry in entries)
                {
                    var sigs = FindPlaybookSignatures(entry.Data);
                    if (sigs.Count > 0)
                    {
                        results.Add((datFile, entry.Index, sigs, entry.Data.Length));
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  Error reading {Path.GetFileName(datFile)}: {ex.Message}");
            }
        }

        Console.WriteLine("\n=================================================");
        Console.WriteLine("PLAYBOOK SIGNATURES FOUND:");
        Console.WriteLine("=================================================\n");

        foreach (var (file, entryIdx, sigs, size) in results)
        {
            var relPath = Path.GetRelativePath(basePath, file);
            Console.WriteLine($"  {relPath} Entry {entryIdx}: {string.Join(", ", sigs)} ({size:N0} bytes)");
        }

        Console.WriteLine($"\nTotal: {results.Count} entries with playbook signatures");
    }

    public static void ExtractEntry(string datFile, int entryIndex, string outputPath)
    {
        Console.WriteLine($"Extracting Entry {entryIndex} from {datFile}...");
        var entries = TerfReader.Read(datFile);

        if (entryIndex >= entries.Count)
        {
            Console.WriteLine($"Entry {entryIndex} not found. File has {entries.Count} entries.");
            return;
        }

        var entry = entries[entryIndex];
        File.WriteAllBytes(outputPath, entry.Data);
        Console.WriteLine($"Extracted {entry.Data.Length:N0} bytes to {outputPath}");

        // Show signatures found
        var sigs = FindPlaybookSignatures(entry.Data);
        if (sigs.Count > 0)
        {
            Console.WriteLine($"Signatures found: {string.Join(", ", sigs)}");
        }

        // Hex dump first 256 bytes
        Console.WriteLine("\nFirst 256 bytes:");
        for (int i = 0; i < Math.Min(256, entry.Data.Length); i += 16)
        {
            var hex = new StringBuilder();
            var ascii = new StringBuilder();
            for (int j = 0; j < 16 && i + j < entry.Data.Length; j++)
            {
                var b = entry.Data[i + j];
                hex.Append($"{b:X2} ");
                ascii.Append(b >= 32 && b < 127 ? (char)b : '.');
            }
            Console.WriteLine($"  {i:X4}: {hex,-48} {ascii}");
        }
    }

    private static List<string> FindPlaybookSignatures(byte[] data)
    {
        var signatures = new[] { "PBFM", "PLYL", "PTES", "PBT1", "PBD2", "MFBP", "TSBP", "LPBP", "LTES", "SETL", "ARTL", "PBAI", "PBAU" };
        var foundSigs = new List<string>();
        foreach (var sig in signatures)
        {
            var sigBytes = Encoding.ASCII.GetBytes(sig);
            if (FindPattern(data, sigBytes) >= 0)
                foundSigs.Add(sig);
        }
        return foundSigs;
    }

    private static int FindPattern(byte[] data, byte[] pattern)
    {
        for (int i = 0; i <= data.Length - pattern.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < pattern.Length; j++)
            {
                if (data[i + j] != pattern[j]) { match = false; break; }
            }
            if (match) return i;
        }
        return -1;
    }
}
