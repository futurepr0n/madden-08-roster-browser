using Madden08.Server.Services;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class WorkspaceFilesTests
{
    static string Tmp() { var d = Path.Combine(Path.GetTempPath(), $"wsf_{Guid.NewGuid():N}"); Directory.CreateDirectory(d); return d; }
    static void Put(string root, string rel, string text)
    {
        var p = Path.Combine(root, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, text);
    }
    static (string ws, WorkspaceManifest m, string data) Make()
    {
        var data = Tmp(); Put(data, "GAMEDATA.dat", "gd"); Put(data, "DB_TEMPLATES.dat", "dbt"); Put(data, @"Rosters\r1.ros", "r1");
        var f = new GameFolders(null, data, Tmp());
        var ws = Path.Combine(f.WorkspacesDir, "w");
        return (ws, WorkspaceCreator.Create(ws, "w", "game", null, null, f), data);
    }
    static string Read(string ws, string rel) => File.ReadAllText(Path.Combine(ws, rel));

    [TestMethod]
    public void List_ShowsOriginsAndEdits()
    {
        var (ws, m, _) = Make();
        File.WriteAllText(Path.Combine(ws, "GAMEDATA.dat"), "edited");
        var rows = WorkspaceFiles.List(ws, m);
        Assert.AreEqual(3, rows.Count);
        Assert.IsTrue(rows.Single(r => r.RelPath == "GAMEDATA.dat").Edited);
        Assert.IsFalse(rows.Single(r => r.RelPath == @"Rosters\r1.ros").Edited);
        Assert.IsTrue(rows.All(r => r.Origin == "game"));
    }

    [TestMethod]
    public void Replace_KeepsPrevious_UndoRestores()
    {
        var (ws, m, _) = Make(); var other = Tmp(); Put(other, "x.ros", "mod");
        var picked = Path.Combine(other, "x.ros");
        WorkspaceFiles.Replace(ws, m, @"Rosters\r1.ros", picked);
        Assert.AreEqual("mod", Read(ws, @"Rosters\r1.ros"));
        Assert.AreEqual($"swapped:{picked}", m.Origins[@"Rosters\r1.ros"]);
        Assert.IsTrue(WorkspaceFiles.List(ws, m).Single(r => r.RelPath == @"Rosters\r1.ros").CanUndoSwap);
        WorkspaceFiles.UndoSwap(ws, m, @"Rosters\r1.ros");
        Assert.AreEqual("r1", Read(ws, @"Rosters\r1.ros"));
        Assert.AreEqual("game", m.Origins[@"Rosters\r1.ros"]);
        Assert.AreEqual("game", WorkspaceService.ReadManifest(ws).Origins[@"Rosters\r1.ros"]);
    }

    [TestMethod]
    public void Replace_NeverWritesPickedFile()
    {
        var (ws, m, _) = Make(); var other = Tmp(); Put(other, "g.dat", "picked");
        var picked = Path.Combine(other, "g.dat"); var t = File.GetLastWriteTimeUtc(picked);
        WorkspaceFiles.Replace(ws, m, "GAMEDATA.dat", picked);
        File.WriteAllText(Path.Combine(ws, "GAMEDATA.dat"), "edited");
        Assert.AreEqual("picked", File.ReadAllText(picked));
        Assert.AreEqual(t, File.GetLastWriteTimeUtc(picked));
    }

    [TestMethod]
    public void Reset_SourceUnchanged_Restores()
    {
        var (ws, m, _) = Make();
        File.WriteAllText(Path.Combine(ws, "DB_TEMPLATES.dat"), "edited");
        var r = WorkspaceFiles.Reset(ws, m, "DB_TEMPLATES.dat", false);
        Assert.IsTrue(r.Done); Assert.IsFalse(r.SourceChanged);
        Assert.AreEqual("dbt", Read(ws, "DB_TEMPLATES.dat"));
    }

    [TestMethod]
    public void Reset_SourceChanged_ReportsWithoutWriting()
    {
        var (ws, m, data) = Make();
        File.WriteAllText(Path.Combine(ws, "DB_TEMPLATES.dat"), "edited");
        File.WriteAllText(Path.Combine(data, "DB_TEMPLATES.dat"), "game changed since");
        var r = WorkspaceFiles.Reset(ws, m, "DB_TEMPLATES.dat", false);
        Assert.IsFalse(r.Done); Assert.IsTrue(r.SourceChanged);
        Assert.AreEqual("edited", Read(ws, "DB_TEMPLATES.dat"));
        Assert.IsTrue(WorkspaceFiles.Reset(ws, m, "DB_TEMPLATES.dat", true).Done);
        Assert.AreEqual("game changed since", Read(ws, "DB_TEMPLATES.dat"));
    }

    [TestMethod]
    public void Install_NestedSwappedRoster_WritesOnlyThatFile()
    {
        var (ws, m, _) = Make(); var target = Tmp();
        Put(target, "GAMEDATA.dat", "gd"); Put(target, "DB_TEMPLATES.dat", "dbt"); Put(target, @"Rosters\r1.ros", "r1");
        var other = Tmp(); Put(other, "x.ros", "mod");
        WorkspaceFiles.Replace(ws, m, @"Rosters\r1.ros", Path.Combine(other, "x.ros"));
        var set = InstallSetBuilder.Plan(ws, m);
        CollectionAssert.AreEqual(new[] { @"Rosters\r1.ros" }, set.Files);
        var rep = ModInstaller.Install(ws, set, target, [], () => false, "w");
        Assert.IsTrue(rep.Success, rep.Error);
        Assert.AreEqual("mod", File.ReadAllText(Path.Combine(target, @"Rosters\r1.ros")));
        Assert.AreEqual("gd", File.ReadAllText(Path.Combine(target, "GAMEDATA.dat")));
        Assert.IsTrue(Directory.EnumerateFiles(target, "r1.ros", SearchOption.AllDirectories).Count() >= 2, "backup kept");
    }
}
