using Madden08.Server.Services;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class ReviewFixTests
{
    static string Tmp() { var d = Path.Combine(Path.GetTempPath(), $"rvf_{Guid.NewGuid():N}"); Directory.CreateDirectory(d); return d; }
    static void Put(string root, string rel, string text)
    {
        var p = Path.Combine(root, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, text);
    }

    // C1: applying a pack to a franchise file in the game folder is refused (guard), not written.
    [TestMethod]
    public void PackApply_ToGameFolder_Refused()
    {
        var data = Tmp(); Put(data, @"Saved\f.fra", "orig");
        var g = new GameWriteGuard(() => new GameFolders(null, data, Tmp()));
        Assert.ThrowsException<UnauthorizedAccessException>(() => PackApplier.EnsureWritable(Path.Combine(data, @"Saved\f.fra"), g));
        Assert.AreEqual("orig", File.ReadAllText(Path.Combine(data, @"Saved\f.fra")));
    }

    // I2: saves outside a workspace/playground (e.g. a file the user picked) are refused.
    [TestMethod]
    public void Guard_RefusesPickedFileOutsideWorkspace()
    {
        var ws = Tmp(); var play = Tmp(); var other = Tmp();
        var g = new GameWriteGuard(() => new GameFolders(null, Tmp(), ws), () => [play]);
        g.Ensure(Path.Combine(ws, "w1", "Rosters", "a.ros"));
        g.Ensure(Path.Combine(play, "x.ros"));
        var ex = Assert.ThrowsException<UnauthorizedAccessException>(() => g.Ensure(Path.Combine(other, "mod.ros")));
        StringAssert.Contains(ex.Message, "workspace");
    }

    // I3: a swapped nested roster installs once, is not also pushed into roster targets, and undo restores it.
    [TestMethod]
    public void Install_SwappedNestedRoster_OnlyThatFile_UndoRestores()
    {
        var data = Tmp(); Put(data, "GAMEDATA.dat", "gd"); Put(data, @"Rosters\r1.ros", "r1"); Put(data, @"Rosters\r2.ros", "r2");
        var f = new GameFolders(null, data, Tmp()); var ws = Path.Combine(f.WorkspacesDir, "w");
        var m = WorkspaceCreator.Create(ws, "w", "game", null, null, f);
        var mod = Tmp(); Put(mod, "x.ros", "mod");
        WorkspaceFiles.Replace(ws, m, @"Rosters\r1.ros", Path.Combine(mod, "x.ros"));
        var set = InstallSetBuilder.Plan(ws, m);
        Assert.IsNull(set.RosterSource);
        var targets = new[] { Path.Combine(data, @"Rosters\r1.ros"), Path.Combine(data, @"Rosters\r2.ros") };
        var rep = ModInstaller.Install(ws, set, data, targets, () => false, "w");
        Assert.IsTrue(rep.Success, rep.Error);
        Assert.AreEqual("mod", File.ReadAllText(Path.Combine(data, @"Rosters\r1.ros")));
        Assert.AreEqual("r2", File.ReadAllText(Path.Combine(data, @"Rosters\r2.ros")));
        Assert.IsTrue(ModInstaller.UndoLast(data, () => false).Success);
        Assert.AreEqual("r1", File.ReadAllText(Path.Combine(data, @"Rosters\r1.ros")));
    }

    // I3b: duplicate relative paths in one install are written (and backed up) once.
    [TestMethod]
    public void Install_DuplicateTarget_BackupKeepsOriginal()
    {
        var data = Tmp(); Put(data, @"Rosters\r1.ros", "r1");
        var ws = Tmp(); Put(ws, @"Rosters\r1.ros", "new"); Put(ws, "src.ros", "new");
        var set = new InstallSet([@"Rosters\r1.ros"], Path.Combine(ws, "src.ros"), []);
        var rep = ModInstaller.Install(ws, set, data, [Path.Combine(data, @"Rosters\r1.ros")], () => false, "w");
        Assert.IsTrue(rep.Success, rep.Error);
        Assert.IsTrue(ModInstaller.UndoLast(data, () => false).Success);
        Assert.AreEqual("r1", File.ReadAllText(Path.Combine(data, @"Rosters\r1.ros")));
    }

    // I4: the workspaces folder may not be inside the game folders.
    [TestMethod]
    public void Settings_WorkspacesInsideGame_Rejected()
    {
        var data = Tmp(); Put(data, "GAMEDATA.dat", "g"); Put(data, "DB_TEMPLATES.dat", "d");
        var st = GameSettings.StatusOf(new GameFolders(null, data, Path.Combine(data, "ws")));
        Assert.IsFalse(st.Workspaces.Ok);
        StringAssert.Contains(st.Workspaces.Reason, "inside");
    }
}
