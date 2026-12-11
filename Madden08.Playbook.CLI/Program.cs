using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Serialization;
using Madden08.API;

var rootCommand = new RootCommand("Madden 08 Playbook CLI - Read and export playbook data from .dat files");

// Info command
var infoCommand = new Command("info", "Show playbook file information");
var infoFileArg = new Argument<FileInfo>("file", "Playbook .dat file");
infoCommand.AddArgument(infoFileArg);
infoCommand.SetHandler(ShowInfo, infoFileArg);

// List command
var listCommand = new Command("list", "List formations and plays");
var listFileArg = new Argument<FileInfo>("file", "Playbook .dat file");
var listTypeOption = new Option<string>("--type", () => "all", "Type to list: formations, plays, or all");
listCommand.AddArgument(listFileArg);
listCommand.AddOption(listTypeOption);
listCommand.SetHandler(ListItems, listFileArg, listTypeOption);

// Export command
var exportCommand = new Command("export", "Export playbook data to JSON");
var exportFileArg = new Argument<FileInfo>("file", "Playbook .dat file");
var exportOutputOption = new Option<FileInfo?>("--output", "Output JSON file (defaults to stdout)");
var exportPrettyOption = new Option<bool>("--pretty", () => true, "Pretty print JSON");
exportCommand.AddArgument(exportFileArg);
exportCommand.AddOption(exportOutputOption);
exportCommand.AddOption(exportPrettyOption);
exportCommand.SetHandler(ExportJson, exportFileArg, exportOutputOption, exportPrettyOption);

rootCommand.AddCommand(infoCommand);
rootCommand.AddCommand(listCommand);
rootCommand.AddCommand(exportCommand);

return await rootCommand.InvokeAsync(args);

void ShowInfo(FileInfo file)
{
    if (!file.Exists)
    {
        Console.Error.WriteLine($"File not found: {file.FullName}");
        return;
    }

    using var api = PlaybookAPI.Open(file.FullName);

    Console.WriteLine($"Playbook: {file.Name}");
    Console.WriteLine();
    Console.WriteLine("Tables:");
    foreach (var table in api.GetTableNames())
    {
        Console.WriteLine($"  - {table}");
    }
    Console.WriteLine();

    if (api.HasTable("PBFM"))
    {
        Console.WriteLine($"Formations: {api.Formations.Count}");
    }
    if (api.HasTable("PLYL"))
    {
        Console.WriteLine($"Plays: {api.Plays.Count}");
        Console.WriteLine($"  - Pass plays: {api.GetPassPlays().Count()}");
        Console.WriteLine($"  - Run plays: {api.GetRunPlays().Count()}");
    }
    if (api.HasTable("PTES"))
    {
        Console.WriteLine($"Player slots: {api.PlayerSlots.Count}");
    }
}

void ListItems(FileInfo file, string type)
{
    if (!file.Exists)
    {
        Console.Error.WriteLine($"File not found: {file.FullName}");
        return;
    }

    using var api = PlaybookAPI.Open(file.FullName);

    if (type is "formations" or "all" && api.HasTable("PBFM"))
    {
        Console.WriteLine("=== Formations ===");
        foreach (var formation in api.Formations.OrderBy(f => f.DisplayOrder))
        {
            var slotCount = api.PlayerSlots.Count(s => s.FormationId == formation.FormationId);
            Console.WriteLine($"  [{formation.FormationId:D4}] {formation.Name,-30} (Slots: {slotCount}, Order: {formation.DisplayOrder})");
        }
        Console.WriteLine();
    }

    if (type is "plays" or "all" && api.HasTable("PLYL"))
    {
        Console.WriteLine("=== Plays ===");
        foreach (var play in api.Plays.OrderBy(p => p.FormationId).ThenBy(p => p.Name))
        {
            var formation = api.Formations.FirstOrDefault(f => f.FormationId == play.FormationId);
            var formationName = formation?.Name ?? $"Formation_{play.FormationId}";
            Console.WriteLine($"  [{play.PlayId:D4}] {play.Name,-35} ({play.Type}, {formationName})");
        }
        Console.WriteLine();
    }
}

void ExportJson(FileInfo file, FileInfo? output, bool pretty)
{
    if (!file.Exists)
    {
        Console.Error.WriteLine($"File not found: {file.FullName}");
        return;
    }

    using var api = PlaybookAPI.Open(file.FullName);

    var data = new PlaybookExport
    {
        FileName = file.Name,
        Tables = api.GetTableNames(),
        Formations = api.HasTable("PBFM") ? api.GetFormationsWithSlots() : [],
        Plays = api.HasTable("PLYL") ? api.Plays : []
    };

    var options = new JsonSerializerOptions
    {
        WriteIndented = pretty,
        Converters = { new JsonStringEnumConverter() }
    };

    var json = JsonSerializer.Serialize(data, options);

    if (output != null)
    {
        File.WriteAllText(output.FullName, json);
        Console.WriteLine($"Exported to: {output.FullName}");
    }
    else
    {
        Console.WriteLine(json);
    }
}

record PlaybookExport
{
    public required string FileName { get; init; }
    public required List<string> Tables { get; init; }
    public required List<Madden08.API.Domain.Playbook.Formation> Formations { get; init; }
    public required List<Madden08.API.Domain.Playbook.Play> Plays { get; init; }
}
