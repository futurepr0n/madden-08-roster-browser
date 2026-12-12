using Madden08.Server.Services;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class WorkspaceLegacyTests
{
    static string Tmp() { var d = Path.Combine(Path.GetTempPath(), $"wsl_{Guid.NewGuid():N}"); Directory.CreateDirectory(d); return d; }
    static void Put(string root, string rel, string text)
    {
        var p = Path.Combine(root, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, text);
    }
    static (string legacy, GameFolders f) Make()
    {
        var data = Tmp(); Put(data, "GAMEDATA.dat", "game-gd"); Put(data, "DB_TEMPLATES.dat", "game-dbt"); Put(data, @"Rosters\r1.ros", "game-r1");
        var legacy = Path.Combine(Tmp(), "modded_20260101_000000");
        Put(legacy, "DB_TEMPLATES.dat", "old-ws-dbt");
        WorkspaceService.WriteManifest(legacy, new WorkspaceManifest { Id = "modded_20260101_000000", Source = "modded",
            SourceHashes = new() { ["DB_TEMPLATES.dat"] = "X" } });
        return (legacy, new GameFolders(null, data, Tmp()));
    }

    [TestMethod]
    public void IsLegacy_NoModeOrOldLocation()
    {
        Assert.IsTrue(WorkspaceLegacy.IsLegacy(new WorkspaceManifest()));
        Assert.IsFalse(WorkspaceLegacy.IsLegacy(new WorkspaceManifest { Mode = "game" }));
    }

    [TestMethod]
    public void Upgrade_FillsMissing_KeepsExisting()
    {
        var (legacy, f) = Make();
        var dest = WorkspaceLegacy.Upgrade(legacy, f);
        Assert.AreEqual(Path.Combine(f.WorkspacesDir, "modded_20260101_000000"), dest);
        Assert.IsFalse(Directory.Exists(legacy), "moved");
        Assert.AreEqual("old-ws-dbt", File.ReadAllText(Path.Combine(dest, "DB_TEMPLATES.dat")));
        Assert.AreEqual("game-r1", File.ReadAllText(Path.Combine(dest, @"Rosters\r1.ros")));
        var m = WorkspaceService.ReadManifest(dest);
        Assert.AreEqual("legacy", m.Mode);
        Assert.AreEqual("X", m.SourceHashes["DB_TEMPLATES.dat"], "existing baseline kept");
        Assert.IsTrue(m.SourceHashes.ContainsKey(@"Rosters\r1.ros"), "baseline for filled files");
    }

    [TestMethod]
    public void Upgrade_ExistingOriginsUnknown()
    {
        var (legacy, f) = Make();
        var m = WorkspaceService.ReadManifest(WorkspaceLegacy.Upgrade(legacy, f));
        Assert.AreEqual("unknown", m.Origins["DB_TEMPLATES.dat"]);
        Assert.AreEqual("game", m.Origins["GAMEDATA.dat"]);
    }
}
