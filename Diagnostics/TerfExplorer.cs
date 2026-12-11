// TERF Explorer - Extracts and examines embedded files from .dat archives
using System.Text;
using Madden08.API.IO;

public static class TerfExplorer
{
    public static void Explore(string datPath)
    {
        Console.WriteLine("=================================================");
        Console.WriteLine("TERF Archive Explorer");
        Console.WriteLine("=================================================");
        Console.WriteLine($"File: {datPath}");
        Console.WriteLine();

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
            var algo = entry.Algo == 0 ? "None" : entry.Algo == 5 ? "RefPack" : $"Unknown({entry.Algo})";

            Console.WriteLine($"Entry {entry.Index}:");
            Console.WriteLine($"  Size: {size:N0} bytes ({size / 1024.0:F1} KB)");
            Console.WriteLine($"  Compression: {algo}");
            Console.WriteLine($"  Header: {header}");

            // Check for TDB/playbook signatures
            var signatures = new[] { "PBFM", "PLYL", "PTES", "PBT1", "PBD2", "MFBP", "TSBP", "TD", "DB" };
            foreach (var sig in signatures)
            {
                var sigBytes = Encoding.ASCII.GetBytes(sig);
                var pos = FindPattern(entry.Data, sigBytes);
                if (pos >= 0)
                {
                    Console.WriteLine($"  ** Found '{sig}' at offset 0x{pos:X}");
                }
            }

            // Hex dump first 64 bytes
            Console.WriteLine("  First 64 bytes:");
            HexDump(entry.Data, 64, "    ");
            Console.WriteLine();
        }
    }

    private static int FindPattern(byte[] data, byte[] pattern)
    {
        for (int i = 0; i <= data.Length - pattern.Length; i++)
        {
            bool found = true;
            for (int j = 0; j < pattern.Length; j++)
            {
                if (data[i + j] != pattern[j])
                {
                    found = false;
                    break;
                }
            }
            if (found) return i;
        }
        return -1;
    }

    private static void HexDump(byte[] data, int maxBytes, string indent)
    {
        var len = Math.Min(data.Length, maxBytes);
        for (int i = 0; i < len; i += 16)
        {
            var hex = new StringBuilder();
            var ascii = new StringBuilder();
            for (int j = 0; j < 16 && i + j < len; j++)
            {
                var b = data[i + j];
                hex.Append($"{b:X2} ");
                ascii.Append(b >= 32 && b < 127 ? (char)b : '.');
            }
            Console.WriteLine($"{indent}{i:X4}: {hex,-48} {ascii}");
        }
    }
}
