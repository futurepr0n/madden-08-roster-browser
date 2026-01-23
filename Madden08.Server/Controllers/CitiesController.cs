using Madden08.API.Domain;
using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CitiesController : ControllerBase
{
    private readonly MaddenService _maddenService;

    public CitiesController(MaddenService maddenService)
    {
        _maddenService = maddenService;
    }

    [HttpGet]
    public IActionResult GetCities()
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try
        {
            var cities = _maddenService.Execute(api => api.Cities);
            return Ok(cities);
        }
        catch(Exception ex)
        {
            Console.WriteLine($"Error getting cities: {ex}");
            return StatusCode(500, ex.Message);
        }
    }

    [HttpPut]
    public IActionResult UpdateCity([FromBody] City city)
    {
        if (!_maddenService.IsOpen || _maddenService.Api == null)
            return BadRequest("No file open");

        try
        {
            _maddenService.UpdateCity(city);
            return Ok();
        }
        catch(Exception ex)
        {
            Console.WriteLine($"Error updating city: {ex}");
            return BadRequest(ex.Message);
        }
    }
}
