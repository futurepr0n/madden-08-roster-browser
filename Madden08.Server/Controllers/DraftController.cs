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

        return Ok(_maddenService.Execute(api => api.DraftPicks));
    }

    [HttpPut]
    public IActionResult UpdateDraftPick([FromBody] DraftPick pick)
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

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
