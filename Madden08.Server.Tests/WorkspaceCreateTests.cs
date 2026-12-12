using Madden08.Server.Services;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class WorkspaceCreateTests
{
    static string Tmp() { var d = Path.Combine(Path.GetTempPath(), $"wsc_{Guid.NewGuid():N}"); Directory.CreateDirectory(d); return d; }
    static void Put(string root, string rel, string text)
    {
        var p = Path.Combine(root, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, text);
    }
    static (GameFolders f, string data, string install) Game()
    {
        var data = Tmp(); Put(data, "GAMEDATA.dat", "game-gd"); Put(data, "DB_TEMPLATES.dat", "game-dbt"); Put(data, @"Rosters\r1.ros", "game-r1");
        var install = Tmp(); Put(install, "mainapp.exe", "x"); Put(install, @"data0\DB_TEMPLATES.dat", "install-dbt"); Put(install, @"data0\GAMEDATA.dat", "install-gd");
        return (new GameFolders(install, data, Tmp()), data, install);
    }
    static Dictionary<string, (string, DateTime)> Snap(string dir) =>
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .ToDictionary(f => f, f => (WorkspaceBaseline.Sha256(f), File.GetLastWriteTimeUtc(f)));
    static string Ws(GameFolders f) => Path.Combine(f.WorkspacesDir, Guid.NewGuid().ToString("N"));
    static string Read(string ws, string rel) => File.ReadAllText(Path.Combine(ws, rel));

    [TestMethod]
    public void CreateFromGame_CopiesWholeTree_OriginsGame()
    {
        var (f, _, _) = Game(); var ws = Ws(f);
        var m = WorkspaceCreator.Create(ws, "id1", "game", null, null, f);
        Assert.AreEqual("game-r1", Read(ws, @"Rosters\r1.ros"));
        Assert.AreEqual("game", m.Mode);
        Assert.IsTrue(m.Origins.Values.All(o => o == "game"));
        Assert.AreEqual(3, m.SourceHashes.Count);
    }

    [TestMethod]
    public void CreateFromFolder_FillsMissingFromGame()
    {
        var (f, _, _) = Game(); var mod = Tmp(); Put(mod, "DB_TEMPLATES.dat", "mod-dbt");
        var ws = Ws(f); var m = WorkspaceCreator.Create(ws, "id", "folder", mod, null, f);
        Assert.AreEqual("mod-dbt", Read(ws, "DB_TEMPLATES.dat"));
        Assert.AreEqual($"folder:{mod}", m.Origins["DB_TEMPLATES.dat"]);
        Assert.AreEqual("game", m.Origins["GAMEDATA.dat"]);
    }

    [TestMethod]
    public void CreateFromFile_ReplacesSameName()
    {
        var (f, _, _) = Game(); var other = Tmp(); Put(other, "GAMEDATA.dat", "picked");
        var picked = Path.Combine(other, "GAMEDATA.dat");
        var ws = Ws(f); var m = WorkspaceCreator.Create(ws, "id", "file", picked, null, f);
        Assert.AreEqual("picked", Read(ws, "GAMEDATA.dat"));
        Assert.AreEqual($"file:{picked}", m.Origins["GAMEDATA.dat"]);
        Assert.AreEqual("GAMEDATA.dat", m.OpenOnStart);
    }

    [TestMethod]
    public void CreateFromFile_Roster_RequiresSlot()
    {
        var (f, _, _) = Game(); var o = Tmp(); Put(o, "mod.ros", "m");
        var pv = WorkspaceCreator.Preview("file", Path.Combine(o, "mod.ros"), f);
        CollectionAssert.Contains(pv.SlotChoices, @"Rosters\r1.ros");
        CollectionAssert.Contains(pv.SlotChoices, "new");
        var ex = Assert.ThrowsException<ArgumentException>(() => WorkspaceCreator.Create(Ws(f), "id", "file", Path.Combine(o, "mod.ros"), null, f));
        StringAssert.Contains(ex.Message, "choose where this file goes");
    }

    [TestMethod]
    public void CreateFromFile_Roster_WithSlot_ReplacesThatRoster()
    {
        var (f, _, _) = Game(); var o = Tmp(); Put(o, "mod.ros", "m");
        var ws = Ws(f); var m = WorkspaceCreator.Create(ws, "id", "file", Path.Combine(o, "mod.ros"), @"Rosters\r1.ros", f);
        Assert.AreEqual("m", Read(ws, @"Rosters\r1.ros"));
        Assert.AreEqual(@"Rosters\r1.ros", m.OpenOnStart);
        var ws2 = Ws(f); var m2 = WorkspaceCreator.Create(ws2, "id2", "file", Path.Combine(o, "mod.ros"), "new", f);
        Assert.AreEqual("m", Read(ws2, @"Rosters\mod.ros"));
        Assert.AreEqual("game-r1", Read(ws2, @"Rosters\r1.ros"));
    }

    [TestMethod]
    public void CreateFromFile_PickedFileInsideGame_IsNeverWritten()
    {
        var (f, data, _) = Game(); var picked = Path.Combine(data, "GAMEDATA.dat");
        var before = Snap(data);
        var ws = Ws(f); WorkspaceCreator.Create(ws, "id", "file", picked, null, f);
        File.WriteAllText(Path.Combine(ws, "GAMEDATA.dat"), "edited in workspace");
        CollectionAssert.AreEquivalent(before.ToList(), Snap(data).ToList());
    }

    [TestMethod]
    public void Create_DataMissingCoreFile_FallsBackToInstall()
    {
        var (f, data, install) = Game(); File.Delete(Path.Combine(data, "DB_TEMPLATES.dat"));
        var pv = WorkspaceCreator.Preview("game", null, f);
        CollectionAssert.Contains(pv.Fallbacks, "DB_TEMPLATES.dat");
        var ws = Ws(f); var m = WorkspaceCreator.Create(ws, "id", "game", null, null, f);
        Assert.AreEqual("install-dbt", Read(ws, "DB_TEMPLATES.dat"));
        Assert.AreEqual("install", m.Origins["DB_TEMPLATES.dat"]);
    }

    [TestMethod]
    public void Preview_NotEnoughSpace_EnoughFalse()
    {
        var (f, _, _) = Game();
        Assert.IsFalse(WorkspaceCreator.Preview("game", null, f, _ => 100).Enough);
        Assert.IsTrue(WorkspaceCreator.Preview("game", null, f, _ => 2L << 30).Enough);
    }

    [TestMethod]
    public void Create_FailureMidCopy_DeletesPartialWorkspace()
    {
        var (f, _, _) = Game(); var ws = Ws(f); int n = 0;
        var ex = Assert.ThrowsException<IOException>(() => WorkspaceCreator.Create(ws, "id", "game", null, null, f,
            copy: (s, d) => { if (++n == 2) throw new IOException("disk full"); File.Copy(s, d); }));
        StringAssert.Contains(ex.Message, "disk full");
        Assert.IsTrue(ex.Message.Contains(".dat") || ex.Message.Contains(".ros"));
        Assert.IsFalse(Directory.Exists(ws));
    }

    [TestMethod]
    public void Create_Cancelled_DeletesPartialWorkspace()
    {
        var (f, _, _) = Game(); var ws = Ws(f);
        Assert.ThrowsException<OperationCanceledException>(() => WorkspaceCreator.Create(ws, "id", "game", null, null, f, cancelled: () => true));
        Assert.IsFalse(Directory.Exists(ws));
    }

    [TestMethod]
    public void Create_NeverWritesSource()
    {
        var (f, data, install) = Game(); var b1 = Snap(data); var b2 = Snap(install);
        WorkspaceCreator.Create(Ws(f), "id", "game", null, null, f);
        CollectionAssert.AreEquivalent(b1.ToList(), Snap(data).ToList());
        CollectionAssert.AreEquivalent(b2.ToList(), Snap(install).ToList());
    }
}
