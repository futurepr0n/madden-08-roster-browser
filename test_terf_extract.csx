#r "Madden08.API/bin/Release/net8.0/Madden08.API.dll"
using Madden08.API.IO;
using System.Text;

var path = @"C:\Users\Mark\Development\fatboy-football\orig\pc\data0\DB_TEMPLATES.dat";
Console.WriteLine($"Reading: {path}");

var entries = TerfReader.Read(path);
Console.WriteLine($"Found {entries.Count} entries\n");

foreach (var entry in entries)
{
    var header = entry.Data.Length >= 4 ? Encoding.ASCII.GetString(entry.Data, 0, 4) : "N/A";
    Console.WriteLine($"Entry {entry.Index}: Size={entry.Data.Length}, Algo={entry.Algo}, Header={header}");
    
    // Check for TDB signature or playbook tables
    var dataStr = Encoding.ASCII.GetString(entry.Data.Take(256).ToArray());
    if (dataStr.Contains("PBFM") || dataStr.Contains("PLYL") || dataStr.Contains("PBT1") || dataStr.Contains("PBD2"))
    {
        Console.WriteLine("  ** Contains playbook data!");
    }
}
