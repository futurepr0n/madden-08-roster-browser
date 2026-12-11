using Madden08.API.Domain.Coach;
using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CoachesController : ControllerBase
{
    private readonly MaddenService _maddenService;

    public CoachesController(MaddenService maddenService)
    {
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
        return Ok(new CoachMetadata
        {
            OffensivePlaybooks = GetEnumDisplayNames<OffensivePlaybook>(),
            DefensivePlaybooks = GetEnumDisplayNames<DefensivePlaybook>(),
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
