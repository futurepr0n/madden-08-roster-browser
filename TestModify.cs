// Quick test to verify TerfWriter fix
using Madden08.API.IO;

var inputPath = @"C:\Users\Mark\Development\fatboy-football\tools\madden-08-roster-browser\Madden08.Server\samples\GAMEDATA-modded-good.dat";
var outputPath = @"C:\Users\Mark\Development\fatboy-football\tools\madden-08-roster-browser\Madden08.Server\samples\GAMEDATA-test-fix.dat";

Console.WriteLine($"Reading: {inputPath}");
var inputInfo = new FileInfo(inputPath);
Console.WriteLine($"Input file size: {inputInfo.Length} bytes");

// Read the TERF file
var entries = TerfReader.Read(inputPath);
Console.WriteLine($"Read {entries.Count} entries");

// Show entry info
for (int i = 0; i < Math.Min(5, entries.Count); i++)
{
    var e = entries[i];
    Console.WriteLine($"  Entry {i}: Size={e.Size}, Algo={e.Algo}, DecompSize={e.DecompressedSize}, DataLen={e.Data.Length}");
}

// Make a tiny modification to entry 0 (first playbook) - change one byte
if (entries.Count > 0 && entries[0].Data.Length > 100)
{
    var data = entries[0].Data;
    var originalByte = data[100];
    // Toggle a bit that won't break the file structure
    // Just increment by 1 (or wrap to 0)
    data[100] = (byte)((originalByte + 1) % 256);
    Console.WriteLine($"Modified byte at position 100: {originalByte} -> {data[100]}");
    entries[0] = entries[0] with { Data = data };
}

// Write the modified file
Console.WriteLine($"Writing: {outputPath}");
TerfWriter.Write(outputPath, entries);

var outputInfo = new FileInfo(outputPath);
Console.WriteLine($"Output file size: {outputInfo.Length} bytes");
Console.WriteLine($"Size difference: {outputInfo.Length - inputInfo.Length} bytes");

// Verify by re-reading
Console.WriteLine("\nVerifying by re-reading...");
var verifyEntries = TerfReader.Read(outputPath);
Console.WriteLine($"Re-read {verifyEntries.Count} entries");
for (int i = 0; i < Math.Min(5, verifyEntries.Count); i++)
{
    var e = verifyEntries[i];
    Console.WriteLine($"  Entry {i}: Size={e.Size}, Algo={e.Algo}, DecompSize={e.DecompressedSize}, DataLen={e.Data.Length}");
}

Console.WriteLine("\nDone!");
