using Madden08.API.Domain.Coach;
using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CoachesController : ControllerBase
{
    private readonly MaddenService _maddenService;
    private readonly WorkspaceService _workspaces;

    public CoachesController(MaddenService maddenService, WorkspaceService workspaces)
    {
        _workspaces = workspaces;
        _maddenService = maddenService;
    }

    [HttpGet]
    public IActionResult GetCoaches()
    {
        if (!_maddenService.IsOpen)
            return BadRequest("No file open");

        try
        {
            return Ok(_maddenService.Execute(api => api.Coaches));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error getting coaches: {ex}");
            return StatusCode(500, ex.Message);
        }
    }

    [HttpPut]
    public IActionResult UpdateCoach([FromBody] Coach coach)
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try
        {
            _maddenService.Update(coach);
            return Ok();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error updating coach: {ex}");
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("metadata")]
    public IActionResult GetMetadata()
    {
        // Playbooks by their in-game names (PLAB) from the workspace's DB_TEMPLATES, else Documents; enum labels otherwise.
        var dbt = _workspaces.HasActiveWorkspace && System.IO.File.Exists(Path.Combine(_workspaces.WorkspaceDirectory!, "DB_TEMPLATES.dat"))
            ? Path.Combine(_workspaces.WorkspaceDirectory!, "DB_TEMPLATES.dat") : PlaybookService.DefaultDbTemplatesPath;
        var catalog = Madden08.Server.Services.Playbook.PlaybookCatalog.LoadCached(dbt);
        (Dictionary<string, int> Offense, Dictionary<string, int> Defense)? playbookOptions =
            catalog == null ? null : Madden08.Server.Services.Playbook.CoachPlaybookOptions.FromCatalog(catalog);
        return Ok(new CoachMetadata
        {
            OffensivePlaybooks = playbookOptions?.Offense ?? GetEnumDisplayNames<OffensivePlaybook>(),
            DefensivePlaybooks = playbookOptions?.Defense ?? GetEnumDisplayNames<DefensivePlaybook>(),
            CoachPositions = GetEnumDisplayNames<CoachPosition>(),
            DefenseBaseFormations = GetEnumDisplayNames<DefenseBaseFormation>()
        });
    }

    private static Dictionary<string, int> GetEnumDisplayNames<T>() where T : struct, Enum
    {
        return Enum.GetValues<T>()
            .ToDictionary(
                e => FormatEnumName(e.ToString()),
                e => Convert.ToInt32(e)
            );
    }

    private static string FormatEnumName(string name)
    {
        return name switch
        {
            "FortyNiners" => "49ers",
            "ThreeFour" => "3-4",
            "FourThree" => "4-3",
            "FortySix" => "46",
            "BalancedD" => "Balanced",
            "RunBalanced" => "Run Balanced",
            "RunNGun" => "Run-n-Gun",
            "WestCoast" => "West Coast",
            "PassBalanced" => "Pass Balanced",
            "TrickPlays" => "Trick Plays",
            "Cover2" => "Cover 2",
            "QBContain" => "QB Contain",
            "RunHeavy" => "Run Heavy",
            _ => System.Text.RegularExpressions.Regex.Replace(name, "(?<!^)([A-Z])", " $1").Trim()
        };
    }
}

public record CoachMetadata
{
    public Dictionary<string, int> OffensivePlaybooks { get; init; } = new();
    public Dictionary<string, int> DefensivePlaybooks { get; init; } = new();
    public Dictionary<string, int> CoachPositions { get; init; } = new();
    public Dictionary<string, int> DefenseBaseFormations { get; init; } = new();
}
