#r "Madden08.API/bin/Debug/net8.0/Madden08.API.dll"

using Madden08.API.IO;
using Madden08.API;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

var goldPath = @"Madden08.Server/samples/GAMEDATA.dat.backup";
var moddedPath = @"Madden08.Server/samples/GAMEDATA-modded-good.dat";

Console.WriteLine("Reading GOLD copy...");
var goldEntries = TerfReader.Read(goldPath);
var goldEntry53 = goldEntries[53];

Console.WriteLine("Reading MODDED-GOOD copy...");
var moddedEntries = TerfReader.Read(moddedPath);
var moddedEntry53 = moddedEntries[53];

Console.WriteLine();
Console.WriteLine("=== ENTRY 53 COMPARISON ===");
Console.WriteLine($"GOLD:   {goldEntry53.Data.Length:N0} bytes, First 8: {BitConverter.ToString(goldEntry53.Data.Take(8).ToArray())}");
Console.WriteLine($"MODDED: {moddedEntry53.Data.Length:N0} bytes, First 8: {BitConverter.ToString(moddedEntry53.Data.Take(8).ToArray())}");
Console.WriteLine($"Delta:  {moddedEntry53.Data.Length - goldEntry53.Data.Length:+#,0;-#,0} bytes");

// Check if gold is valid TDB
bool goldIsTdb = goldEntry53.Data.Length >= 2 && goldEntry53.Data[0] == 'D' && goldEntry53.Data[1] == 'B';
bool moddedIsTdb = moddedEntry53.Data.Length >= 2 && moddedEntry53.Data[0] == 'D' && moddedEntry53.Data[1] == 'B';

Console.WriteLine();
Console.WriteLine($"GOLD is TDB:   {goldIsTdb}");
Console.WriteLine($"MODDED is TDB: {moddedIsTdb}");

if (!goldIsTdb) {
    Console.WriteLine();
    Console.WriteLine("GOLD entry 53 failed decompression - cannot compare play contents.");
    Console.WriteLine("The original file uses RefPack compression that our decompressor doesn't handle.");
    return;
}

// If both are TDB, compare contents
var tempGold = Path.GetTempFileName() + ".db";
var tempModded = Path.GetTempFileName() + ".db";
File.WriteAllBytes(tempGold, goldEntry53.Data);
File.WriteAllBytes(tempModded, moddedEntry53.Data);

try {
    using var goldApi = MaddenAPI.Open(tempGold);
    using var moddedApi = MaddenAPI.Open(tempModded);
    
    var goldPlays = goldApi.GetTableRecords("PLYL");
    var moddedPlays = moddedApi.GetTableRecords("PLYL");
    
    var goldFormations = goldApi.GetTableRecords("PBFM");
    var moddedFormations = moddedApi.GetTableRecords("PBFM");
    
    var goldRoutes = goldApi.GetTableRecords("ARTL");
    var moddedRoutes = moddedApi.GetTableRecords("ARTL");
    
    Console.WriteLine();
    Console.WriteLine("=== CONTENT COMPARISON ===");
    Console.WriteLine($"{"Table",-12} {"GOLD",-10} {"MODDED",-10} {"Delta",-10}");
    Console.WriteLine(new string('-', 45));
    Console.WriteLine($"{"Plays",-12} {goldPlays.Count,-10} {moddedPlays.Count,-10} {moddedPlays.Count - goldPlays.Count:+#;-#;0}");
    Console.WriteLine($"{"Formations",-12} {goldFormations.Count,-10} {moddedFormations.Count,-10} {moddedFormations.Count - goldFormations.Count:+#;-#;0}");
    Console.WriteLine($"{"Routes",-12} {goldRoutes.Count,-10} {moddedRoutes.Count,-10} {moddedRoutes.Count - goldRoutes.Count:+#;-#;0}");
    
    // Find play differences
    var goldPlayNames = goldPlays.Select(p => p["name"]?.ToString() ?? "").ToHashSet();
    var moddedPlayNames = moddedPlays.Select(p => p["name"]?.ToString() ?? "").ToHashSet();
    
    var addedPlays = moddedPlayNames.Except(goldPlayNames).OrderBy(x => x).ToList();
    var removedPlays = goldPlayNames.Except(moddedPlayNames).OrderBy(x => x).ToList();
    
    if (addedPlays.Any()) {
        Console.WriteLine();
        Console.WriteLine($"ADDED PLAYS ({addedPlays.Count}):");
        foreach (var p in addedPlays.Take(30)) Console.WriteLine($"  + {p}");
        if (addedPlays.Count > 30) Console.WriteLine($"  ... and {addedPlays.Count - 30} more");
    }
    
    if (removedPlays.Any()) {
        Console.WriteLine();
        Console.WriteLine($"REMOVED PLAYS ({removedPlays.Count}):");
        foreach (var p in removedPlays.Take(30)) Console.WriteLine($"  - {p}");
        if (removedPlays.Count > 30) Console.WriteLine($"  ... and {removedPlays.Count - 30} more");
    }
    
    if (!addedPlays.Any() && !removedPlays.Any()) {
        Console.WriteLine();
        Console.WriteLine("No plays added or removed - changes may be in route data (ARTL) or other fields.");
    }
}
finally {
    try { File.Delete(tempGold); } catch {}
    try { File.Delete(tempModded); } catch {}
}
