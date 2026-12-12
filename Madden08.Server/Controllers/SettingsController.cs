using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/settings")]
public class SettingsController(GameSettings settings) : ControllerBase
{
    [HttpGet]
    public ActionResult<SettingsStatus> Get() => settings.Status();

    /// <summary>Saves the folders only when all three check out; otherwise 400 with what's wrong.</summary>
    [HttpPost]
    public ActionResult<SettingsStatus> Post([FromBody] GameFolders f)
    {
        var st = GameSettings.StatusOf(f);
        if (!st.Install.Ok || !st.Data.Ok || !st.Workspaces.Ok) return BadRequest(st);
        settings.Save(f);
        return st;
    }
}
