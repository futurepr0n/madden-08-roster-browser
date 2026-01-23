using Madden08.API.Domain;
using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class StadiumsController : ControllerBase
{
    private readonly MaddenService _maddenService;

    public StadiumsController(MaddenService maddenService)
    {
        _maddenService = maddenService;
    }

    [HttpGet]
    public IActionResult GetStadiums()
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try
        {
            var stadiums = _maddenService.Execute(api => api.Stadiums);
            return Ok(stadiums);
        }
        catch(Exception ex)
        {
            Console.WriteLine($"Error getting stadiums: {ex}");
            return StatusCode(500, ex.Message);
        }
    }

    [HttpPut]
    public IActionResult UpdateStadium([FromBody] Stadium stadium)
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try
        {
            _maddenService.UpdateStadium(stadium);
            return Ok();
        }
        catch(Exception ex)
        {
            Console.WriteLine($"Error updating stadium: {ex}");
            return BadRequest(ex.Message);
        }
    }
}
