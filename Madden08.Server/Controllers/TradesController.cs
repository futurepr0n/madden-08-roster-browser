using Madden08.API.Domain;
using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TradesController : ControllerBase
{
    private readonly MaddenService _maddenService;

    public TradesController(MaddenService maddenService)
    {
        _maddenService = maddenService;
    }

    [HttpGet("filetype")]
    public IActionResult GetFileType()
    {
        return Ok(new { fileType = _maddenService.FileType.ToString() });
    }

    [HttpPost("validate")]
    public IActionResult ValidateTrade([FromBody] TradeRequest request)
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try
        {
            var result = _maddenService.Execute(api =>
            {
                var team1 = api.Teams.FirstOrDefault(t => t.Id == request.Team1Id);
                var team2 = api.Teams.FirstOrDefault(t => t.Id == request.Team2Id);

                if (team1 == null || team2 == null)
                    return new TradeValidationResult
                    {
                        IsValid = false,
                        Issues = new[] { "One or both teams not found" }
                    };

                if (team1.Id == team2.Id)
                    return new TradeValidationResult
                    {
                        IsValid = false,
                        Issues = new[] { "Cannot trade with the same team" }
                    };

                var team1Players = api.Players
                    .Where(p => request.PlayerIdsFromTeam1.Contains(p.Id))
                    .ToList();

                var team2Players = api.Players
                    .Where(p => request.PlayerIdsFromTeam2.Contains(p.Id))
                    .ToList();

                if (team1Players.Count != request.PlayerIdsFromTeam1.Length)
                    return new TradeValidationResult
                    {
                        IsValid = false,
                        Issues = new[] { "One or more players from Team 1 not found" }
                    };

                if (team2Players.Count != request.PlayerIdsFromTeam2.Length)
                    return new TradeValidationResult
                    {
                        IsValid = false,
                        Issues = new[] { "One or more players from Team 2 not found" }
                    };

                var issues = new List<string>();

                var team1CurrentRoster = api.Players.Count(p => p.TeamId == request.Team1Id);
                var team2CurrentRoster = api.Players.Count(p => p.TeamId == request.Team2Id);

                var team1NewRoster = team1CurrentRoster - request.PlayerIdsFromTeam1.Length + request.PlayerIdsFromTeam2.Length;
                var team2NewRoster = team2CurrentRoster - request.PlayerIdsFromTeam2.Length + request.PlayerIdsFromTeam1.Length;

        var isRosterFile = _maddenService.FileType == FileType.Roster;

        int team1CurrentCapSpace = 0, team2CurrentCapSpace = 0, team1CapHit = 0, team2CapHit = 0, team1NewCapSpace = 0, team2NewCapSpace = 0;

        if (!isRosterFile)
        {
            team1CurrentCapSpace = team1.SalaryCap;
            team2CurrentCapSpace = team2.SalaryCap;
            team1CapHit = team2Players.Sum(p => p.Contract.CurrentSalary.Total);
            team2CapHit = team1Players.Sum(p => p.Contract.CurrentSalary.Total);
            team1NewCapSpace = team1CurrentCapSpace - team1CapHit;
            team2NewCapSpace = team2CurrentCapSpace - team2CapHit;
        }

                if (isRosterFile)
                {
                    var msg = "Roster files (.ROS) typically contain full 53-player rosters. " +
                                  "Trades will cause roster limit violations. " +
                                  "Use a Franchise file (.FRA) for active trades.";

                    issues.Add(msg);
                }
                else
                {
                    if (team1NewRoster > 53)
                        issues.Add($"{team1.Name} {team1.NickName} will exceed roster limit (will have {team1NewRoster} players, max 53)");

                    if (team2NewRoster > 53)
                        issues.Add($"{team2.Name} {team2.NickName} will exceed roster limit (will have {team2NewRoster} players, max 53)");
                }

                if (!isRosterFile)
                {
                    if (team1NewCapSpace < 0)
                        issues.Add($"{team1.Name} {team1.NickName} will be over the salary cap by ${Math.Abs(team1NewCapSpace)}M");

                    if (team2NewCapSpace < 0)
                        issues.Add($"{team2.Name} {team2.NickName} will be over the salary cap by ${Math.Abs(team2NewCapSpace)}M");
                }

                return new TradeValidationResult
                {
                    IsValid = issues.Count == 0 || request.Force,
                    Issues = issues.ToArray(),
                    RosterChanges = new TradeRosterChanges
                    {
                        Team1Current = team1CurrentRoster,
                        Team1New = team1NewRoster,
                        Team2Current = team2CurrentRoster,
                        Team2New = team2NewRoster
                    },
                    CapChanges = new TradeCapChanges
                    {
                        Team1Current = team1CurrentCapSpace,
                        Team1New = team1NewCapSpace,
                        Team2Current = team2CurrentCapSpace,
                        Team2New = team2NewCapSpace
                    },
                    TradeSummary = new TradeSummary
                    {
                        Team1PlayerCount = request.PlayerIdsFromTeam1.Length,
                        Team2PlayerCount = request.PlayerIdsFromTeam2.Length,
                        Team1OverallSum = team1Players.Sum(p => p.Attributes.OVR),
                        Team2OverallSum = team2Players.Sum(p => p.Attributes.OVR),
                        Team1CapHit = team1CapHit,
                        Team2CapHit = team2CapHit
                    }
                };
            });

            return Ok(result);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error validating trade: {ex}");
            return StatusCode(500, ex.Message);
        }
    }

    [HttpPost("execute")]
    public IActionResult ExecuteTrade([FromBody] TradeRequest request)
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try
        {
            var validationResponse = ValidateTrade(request) as OkObjectResult;
            var validationResult = validationResponse?.Value as TradeValidationResult;

            if (validationResult == null || !validationResult.IsValid)
                return BadRequest("Trade is not valid. Please validate before executing.");

            _maddenService.Execute(api =>
            {
                var team1 = api.Teams.FirstOrDefault(t => t.Id == request.Team1Id);
                var team2 = api.Teams.FirstOrDefault(t => t.Id == request.Team2Id);

                if (team1 == null || team2 == null)
                    throw new InvalidOperationException("One or both teams not found");

                var team1Players = api.Players
                    .Where(p => request.PlayerIdsFromTeam1.Contains(p.Id))
                    .ToList();

                var team2Players = api.Players
                    .Where(p => request.PlayerIdsFromTeam2.Contains(p.Id))
                    .ToList();

                foreach (var player in team1Players)
                {
                    var updatedPlayer = player.TradedTo(request.Team2Id);
                    api.Update(updatedPlayer);
                }

                foreach (var player in team2Players)
                {
                    var updatedPlayer = player.TradedTo(request.Team1Id);
                    api.Update(updatedPlayer);
                }

                var team1CapHit = team2Players.Sum(p => p.Contract.CurrentSalary.Total);
                var team2CapHit = team1Players.Sum(p => p.Contract.CurrentSalary.Total);

                var updatedTeam1 = team1.AdjustSalaryCap(-team1CapHit);
                var updatedTeam2 = team2.AdjustSalaryCap(-team2CapHit);

                api.Update(updatedTeam1);
                api.Update(updatedTeam2);

                return true;
            });

            return Ok(new { success = true, message = "Trade executed successfully" });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error executing trade: {ex}");
            return StatusCode(500, ex.Message);
        }
    }
}

public record TradeRequest
{
    public int Team1Id { get; init; }
    public int Team2Id { get; init; }
    public int[] PlayerIdsFromTeam1 { get; init; } = Array.Empty<int>();
    public int[] PlayerIdsFromTeam2 { get; init; } = Array.Empty<int>();
    public bool Force { get; init; }
}

public record TradeValidationResult
{
    public bool IsValid { get; init; }
    public string[] Issues { get; init; } = Array.Empty<string>();
    public TradeRosterChanges? RosterChanges { get; init; }
    public TradeCapChanges? CapChanges { get; init; }
    public TradeSummary? TradeSummary { get; init; }
}

public record TradeRosterChanges
{
    public int Team1Current { get; init; }
    public int Team1New { get; init; }
    public int Team2Current { get; init; }
    public int Team2New { get; init; }
}

public record TradeCapChanges
{
    public int Team1Current { get; init; }
    public int Team1New { get; init; }
    public int Team2Current { get; init; }
    public int Team2New { get; init; }
}

public record TradeSummary
{
    public int Team1PlayerCount { get; init; }
    public int Team2PlayerCount { get; init; }
    public int Team1OverallSum { get; init; }
    public int Team2OverallSum { get; init; }
    public int Team1CapHit { get; init; }
    public int Team2CapHit { get; init; }
}
