using Madden08.API.Domain;
using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TeamsController : ControllerBase
{
    private readonly MaddenService _maddenService;

    public TeamsController(MaddenService maddenService)
    {
        _maddenService = maddenService;
    }

    [HttpGet]
    public IActionResult GetTeams()
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try 
        {
            var teams = _maddenService.Execute(api => api.Teams);
            return Ok(teams);
        }
        catch(Exception ex)
        {
            Console.WriteLine($"Error getting teams: {ex}");
            return StatusCode(500, ex.Message);
        }
    }

    [HttpGet("fantasy")]
    public IActionResult GetFantasyTeams()
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try 
        {
            var teams = _maddenService.Execute(api => api.Teams
                .Where(t => t.Type != TeamType.Current && t.Type != TeamType.FA)
                .ToList());
            return Ok(teams);
        }
        catch(Exception ex)
        {
            Console.WriteLine($"Error getting fantasy teams: {ex}");
            return StatusCode(500, ex.Message);
        }
    }

    [HttpGet("{id}/roster")]
    public IActionResult GetTeamRoster(int id)
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try
        {
            var roster = _maddenService.Execute(api => api.Players
                .Where(p => p.TeamId == id)
                .OrderByDescending(p => p.Attributes.OVR)
                .ToList());
            return Ok(roster);
        }
        catch(Exception ex)
        {
            Console.WriteLine($"Error getting team roster: {ex}");
            return StatusCode(500, ex.Message);
        }
    }

    [HttpGet("{id}/summary")]
    public IActionResult GetTeamSummary(int id)
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try
        {
            var summary = _maddenService.Execute(api =>
            {
                var team = api.Teams.FirstOrDefault(t => t.Id == id);
                if (team == null) return null;

                var roster = api.Players.Where(p => p.TeamId == id).ToList();
                var topPlayers = roster.OrderByDescending(p => p.Attributes.OVR).Take(5).ToList();
                var starters = roster.OrderByDescending(p => p.Attributes.OVR).Take(22).ToList();
                var teamOverall = starters.Count > 0 ? (int)starters.Average(p => p.Attributes.OVR) : 0;

                var positionBreakdown = roster
                    .Where(p => !p.Position.IsDepthChartOnly())
                    .GroupBy(p => p.Position.PositionGroup())
                    .ToDictionary(
                        g => g.Key,
                        g => g.Count()
                    );

                return new TeamSummary
                {
                    Team = team,
                    PositionBreakdown = positionBreakdown,
                    TopPlayers = topPlayers,
                    TeamOverall = teamOverall,
                    TotalPlayers = roster.Count
                };
            });

            if (summary == null) return NotFound();
            return Ok(summary);
        }
        catch(Exception ex)
        {
            Console.WriteLine($"Error getting team summary: {ex}");
            return StatusCode(500, ex.Message);
        }
    }

    [HttpPut]
    public IActionResult UpdateTeam([FromBody] Team team)
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try
        {
            _maddenService.UpdateTeam(team);
            return Ok();
        }
        catch(Exception ex)
        {
            Console.WriteLine($"Error updating team: {ex}");
            return BadRequest(ex.Message);
        }
    }
}

public record TeamSummary
{
    public Team Team { get; init; } = null!;
    public Dictionary<PlayerPositionGroup, int> PositionBreakdown { get; init; } = new();
    public List<Player> TopPlayers { get; init; } = new();
    public int TeamOverall { get; init; }
    public int TotalPlayers { get; init; }
}
