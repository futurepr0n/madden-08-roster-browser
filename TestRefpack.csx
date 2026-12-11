#r "Madden08.API/bin/Release/net8.0/Madden08.API.dll"

using Madden08.API.IO;

// Test with the Gold copy GAMEDATA.dat
var goldPath = @"C:\Users\Mark\Development\fatboy-football\orig\pc\data0\GAMEDATA.dat";
if (!File.Exists(goldPath))
{
    Console.WriteLine($"File not found: {goldPath}");
    return;
}

Console.WriteLine($"Testing Gold copy: {goldPath}");
Console.WriteLine();

try 
{
    var entries = TerfReader.Read(goldPath);
    Console.WriteLine($"Total entries: {entries.Count}");
    
    int validTdb = 0;
    int validMmap = 0;
    int invalid = 0;
    
    foreach (var entry in entries)
    {
        if (entry.Data.Length >= 2 && entry.Data[0] == 'D' && entry.Data[1] == 'B')
            validTdb++;
        else if (entry.Data.Length >= 4 && entry.Data[0] == 'M' && entry.Data[1] == 'M' && entry.Data[2] == 'A' && entry.Data[3] == 'P')
            validMmap++;
        else
            invalid++;
    }
    
    Console.WriteLine($"Valid TDB entries: {validTdb}");
    Console.WriteLine($"Valid MMAP entries: {validMmap}");
    Console.WriteLine($"Invalid entries: {invalid}");
    
    if (invalid == 0)
        Console.WriteLine("\n*** SUCCESS: All entries decompressed correctly! ***");
    else
        Console.WriteLine("\n*** FAILURE: Some entries failed to decompress ***");
}
catch (Exception ex)
{
    Console.WriteLine($"ERROR: {ex.Message}");
    Console.WriteLine(ex.StackTrace);
}
