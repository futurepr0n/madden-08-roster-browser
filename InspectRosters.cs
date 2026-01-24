
using Madden08.API.Domain;
using Madden08.API.Services;
using Madden08.API.TDB;

var filePath = @"c:\Users\Mark\Development\madden-08-roster-browser\2025JINXROSTER V9.50.ros";

if (!File.Exists(filePath))
{
    Console.WriteLine($"File not found: {filePath}");
    return;
}

try 
{
    var service = new MaddenService();
    service.Open(filePath);

    var api = service.Api;
    var teams = api.Teams.Where(t => t.Type != TeamType.Current && t.Type != TeamType.FA).ToList();

    Console.WriteLine($"Found {teams.Count} non-NFL/FA teams.");
    Console.WriteLine("--------------------------------------------------");
    Console.WriteLine("{0,-25} | {1,-15} | {2,-10}", "Team Name", "Type", "Players");
    Console.WriteLine("--------------------------------------------------");

    foreach (var team in teams)
    {
        var playerCount = api.Players.Count(p => p.TeamId == team.Id);
        Console.WriteLine("{0,-25} | {1,-15} | {2,-10}", $"{team.Name} {team.NickName}", team.Type, playerCount);
    }
}
catch (Exception ex)
{
    Console.WriteLine($"Error: {ex.Message}");
}
