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

        try
        {
            return Ok(_maddenService.Execute(api => api.Players));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error getting players: {ex}");
            return StatusCode(500, ex.Message);
        }
    }

    [HttpGet("{id}")]
    public IActionResult GetPlayer(int id)
    {
        if (!_maddenService.IsOpen)
            return BadRequest("No file open");

        try
        {
            var player = _maddenService.Execute(api => api.Players.FirstOrDefault(p => p.Id == id));
            if (player == null) return NotFound();
            return Ok(player);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error getting player: {ex}");
            return StatusCode(500, ex.Message);
        }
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
    public IActionResult GetDepthCharts(int teamId, [FromQuery] string source = "auto")
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try
        {
            var depthChart = _maddenService.Execute(api =>
            {
                var players = api.Players.Where(p => p.TeamId == teamId).ToList();
                var playerLookup = players.ToDictionary(p => p.Id);

                // Try to get depth chart from DCHT table
                var dchtEntries = api.DepthChart.Where(d => d.TeamId == teamId).ToList();
                var hasDchtData = dchtEntries.Any();

                // Determine which source to use based on query param
                var useDcht = source switch
                {
                    "dcht" => hasDchtData, // Only use DCHT if data exists
                    "roster" => false,      // Force roster/OVR-based
                    _ => hasDchtData        // "auto" - use DCHT if available
                };

                var positionGroups = new Dictionary<string, List<PlayerDepthItem>>();

                var positions = Enum.GetValues<PlayerPosition>();
                foreach (var position in positions.Where(p => !p.IsDepthChartOnly()))
                {
                    var positionName = position.ToString();
                    var positionValue = (int)position;

                    List<PlayerDepthItem> positionPlayers;

                    if (useDcht)
                    {
                        // Use DCHT table data - get entries for this position, ordered by depth
                        positionPlayers = dchtEntries
                            .Where(d => d.Position == positionValue && playerLookup.ContainsKey(d.PlayerId))
                            .OrderBy(d => d.Depth)
                            .Select(d => new PlayerDepthItem
                            {
                                Player = playerLookup[d.PlayerId],
                                Depth = d.Depth + 1, // DCHT uses 0-indexed
                                DepthLabel = GetDepthLabel(d.Depth + 1),
                                DchtRecord = d.Record
                            })
                            .ToList();
                    }
                    else
                    {
                        // Fallback: sort by OVR if no DCHT table or roster source requested
                        positionPlayers = players
                            .Where(p => p.Position == position)
                            .OrderByDescending(p => p.Attributes.OVR)
                            .Select((p, index) => new PlayerDepthItem
                            {
                                Player = p,
                                Depth = index + 1,
                                DepthLabel = GetDepthLabel(index + 1),
                                DchtRecord = null
                            })
                            .ToList();
                    }

                    if (positionPlayers.Any())
                    {
                        positionGroups[positionName] = positionPlayers;
                    }
                }

                return new DepthChartResponse
                {
                    TeamId = teamId,
                    Positions = positionGroups,
                    HasDchtData = hasDchtData,
                    Source = useDcht ? "dcht" : "roster"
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

    /// <summary>
    /// Update depth chart positions for a team at a specific position.
    /// </summary>
    [HttpPut("depth-charts/{teamId}/{position}")]
    public IActionResult UpdateDepthChart(int teamId, string position, [FromBody] UpdateDepthChartRequest request)
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try
        {
            _maddenService.Execute(api =>
            {
                // Parse position
                if (!Enum.TryParse<PlayerPosition>(position, out var positionEnum))
                {
                    throw new ArgumentException($"Invalid position: {position}");
                }

                var positionValue = (int)positionEnum;
                var dchtEntries = api.DepthChart.Where(d => d.TeamId == teamId && d.Position == positionValue).ToList();

                if (!dchtEntries.Any())
                {
                    throw new InvalidOperationException("No DCHT entries found for this team/position. Cannot reorder.");
                }

                // Build a map of playerId -> record
                var entryByPlayerId = dchtEntries.ToDictionary(e => e.PlayerId);

                // Update each entry with the new depth based on the order in the request
                var updatedEntries = new List<DepthChartEntry>();
                for (int newDepth = 0; newDepth < request.PlayerOrder.Count; newDepth++)
                {
                    var playerId = request.PlayerOrder[newDepth];
                    if (entryByPlayerId.TryGetValue(playerId, out var entry))
                    {
                        if (entry.Depth != newDepth)
                        {
                            updatedEntries.Add(entry.WithDepth(newDepth));
                        }
                    }
                }

                if (updatedEntries.Any())
                {
                    api.Update(updatedEntries);
                }

                return true;
            });

            return Ok(new { success = true, message = "Depth chart updated" });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error updating depth chart: {ex}");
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
    public bool HasDchtData { get; init; }
    public string Source { get; init; } = "roster";
}

public record PlayerDepthItem
{
    public Player Player { get; init; } = null!;
    public int Depth { get; init; }
    public string DepthLabel { get; init; } = "";
    public int? DchtRecord { get; init; }
}

public record UpdateDepthChartRequest
{
    public List<int> PlayerOrder { get; init; } = new();
}
