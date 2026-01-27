using System;
using Madden08.API.IO;

class Diagnostics
{
    static void Main()
    {
        var originalPath = @"C:\Users\Mark\Development\madden-08-roster-browser\UIS_LIB_TEAM_LOGOS.dat";
        var editedPath = @"C:\Users\Mark\Development\madden-08-roster-browser\UIS_LIB_TEAM_LOGOS_edit.dat";

        Console.WriteLine("\n=== ORIGINAL FILE ===");
        AnalyzeFile(originalPath);

        Console.WriteLine("\n=== EDITED FILE ===");
        AnalyzeFile(editedPath);
    }

    static void AnalyzeFile(string filePath)
    {
        var fileInfo = new FileInfo(filePath);
        Console.WriteLine($"File: {Path.GetFileName(filePath)}");
        Console.WriteLine($"Size: {fileInfo.Length:N0} bytes");

        var entries = TerfReader.Read(filePath);
        Console.WriteLine($"Total entries: {entries.Count}");

        int compressed = entries.Count(e => e.Algo != 0);
        int uncompressed = entries.Count(e => e.Algo == 0);
        Console.WriteLine($"Compressed (algo=5): {compressed}");
        Console.WriteLine($"Uncompressed (algo=0): {uncompressed}");

        Console.WriteLine("\nFirst 5 entries:");
        for (int i = 0; i < Math.Min(5, entries.Count); i++)
        {
            var entry = entries[i];
            string magic = entry.Data.Length >= 4 ?
                System.Text.Encoding.ASCII.GetString(entry.Data, 0, 4) : "N/A";
            Console.WriteLine($"  Entry {i}: size={entry.Data.Length:N0}, algo={entry.Algo}, magic={magic}");
        }

        Console.WriteLine("\nTesting MMAP parsing on first 10 entries:");
        int validMMAP = 0;
        for (int i = 0; i < Math.Min(10, entries.Count); i++)
        {
            var entry = entries[i];
            if (entry.Data.Length >= 4)
            {
                string magic = System.Text.Encoding.ASCII.GetString(entry.Data, 0, 4);
                if (magic == "MMAP")
                {
                    var result = MMAPReader.Parse(entry.Data);
                    if (result.IsValid)
                        validMMAP++;
                    else
                        Console.WriteLine($"  Entry {i}: MMAP parse FAILED - {result.ErrorMessage}");
                }
            }
        }
        Console.WriteLine($"  Valid MMAP entries: {validMMAP}/10");
    }
}
