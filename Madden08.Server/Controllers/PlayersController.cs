using Madden08.API.Domain;
using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PlayersController : ControllerBase
{
    private readonly MaddenService _maddenService;

    public PlayersController(MaddenService maddenService)
    {
        _maddenService = maddenService;
    }

    [HttpGet]
    public IActionResult GetPlayers()
    {
        if (!_maddenService.IsOpen)
            return BadRequest("No file open");

        return Ok(_maddenService.Execute(api => api.Players));
    }

    [HttpGet("{id}")]
    public IActionResult GetPlayer(int id)
    {
         if (!_maddenService.IsOpen)
            return BadRequest("No file open");
        
        var player = _maddenService.Execute(api => api.Players.FirstOrDefault(p => p.Id == id));
        if (player == null) return NotFound();
        return Ok(player);
    }
    
    [HttpPut]
    public IActionResult UpdatePlayer([FromBody] Player player)
    {
         if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

         try 
         {
             _maddenService.Update(player);
             return Ok();
         }
         catch(Exception ex)
         {
             return BadRequest(ex.Message);
         }
    }

    [HttpGet("depth-charts/{teamId}")]
    public IActionResult GetDepthCharts(int teamId)
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try
        {
            var depthChart = _maddenService.Execute(api =>
            {
                var players = api.Players.Where(p => p.TeamId == teamId).ToList();

                var positionGroups = new Dictionary<string, List<PlayerDepthItem>>();

                foreach (var player in players)
                {
                    var positionName = player.Position.ToString();
                    if (!positionGroups.ContainsKey(positionName))
                    {
                        positionGroups[positionName] = new List<PlayerDepthItem>();
                    }
                }

                var positions = Enum.GetValues<PlayerPosition>();
                foreach (var position in positions.Where(p => !p.IsDepthChartOnly()))
                {
                    var positionName = position.ToString();
                    var positionPlayers = players
                        .Where(p => p.Position == position)
                        .OrderByDescending(p => p.Attributes.OVR)
                        .Select((p, index) => new PlayerDepthItem
                        {
                            Player = p,
                            Depth = index + 1,
                            DepthLabel = GetDepthLabel(index + 1)
                        })
                        .ToList();

                    if (positionPlayers.Any())
                    {
                        positionGroups[positionName] = positionPlayers;
                    }
                }

                return new DepthChartResponse
                {
                    TeamId = teamId,
                    Positions = positionGroups
                };
            });

            return Ok(depthChart);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error getting depth charts: {ex}");
            return StatusCode(500, ex.Message);
        }
    }

    private static string GetDepthLabel(int depth) => depth switch
    {
        1 => "1st String",
        2 => "2nd String",
        3 => "3rd String",
        4 => "4th String",
        _ => $"{depth}th String"
    };
}

public record DepthChartResponse
{
    public int TeamId { get; init; }
    public Dictionary<string, List<PlayerDepthItem>> Positions { get; init; } = new();
}

public record PlayerDepthItem
{
    public Player Player { get; init; } = null!;
    public int Depth { get; init; }
    public string DepthLabel { get; init; } = "";
}
