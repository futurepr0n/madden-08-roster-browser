using Madden08.API.Domain;
using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class DraftController : ControllerBase
{
    private readonly MaddenService _maddenService;

    public DraftController(MaddenService maddenService)
    {
        _maddenService = maddenService;
    }

    [HttpGet]
    public IActionResult GetDraftPicks()
    {
        if (!_maddenService.IsOpen)
            return BadRequest("No file open");

        if (_maddenService.FileType == FileType.Roster)
            return Ok(new List<DraftPick>());

        try
        {
            return Ok(_maddenService.Execute(api => api.DraftPicks));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error getting draft picks: {ex}");
            return StatusCode(500, ex.Message);
        }
    }

    [HttpPut]
    public IActionResult UpdateDraftPick([FromBody] DraftPick pick)
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        if (_maddenService.FileType == FileType.Roster)
            return BadRequest("Draft picks are not supported in Roster files.");

        try
        {
            _maddenService.Update(pick);
            return Ok();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error updating draft pick: {ex}");
            return BadRequest(ex.Message);
        }
    }
}
