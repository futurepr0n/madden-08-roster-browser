using Madden08.Server.Services;

namespace Madden08.Server.Tests;

[TestClass]
public class NoDirectGameWritesTests
{
    static string Tmp() { var d = Path.Combine(Path.GetTempPath(), $"ndw_{Guid.NewGuid():N}"); Directory.CreateDirectory(d); return d; }

    [TestMethod]
    public void Guard_BlocksGameFolders_AllowsOthers()
    {
        var data = Tmp(); var install = Tmp(); var ws = Tmp();
        var g = new GameWriteGuard(() => new GameFolders(install, data, ws));
        Assert.IsTrue(g.IsProtected(Path.Combine(data, "GAMEDATA.dat")));
        Assert.IsTrue(g.IsProtected(Path.Combine(data, "Rosters", "a.ros")));
        Assert.IsTrue(g.IsProtected(Path.Combine(install, "data0", "GAMEDATA.dat")));
        Assert.IsFalse(g.IsProtected(Path.Combine(ws, "w1", "GAMEDATA.dat")));
        Assert.IsFalse(g.IsProtected(Path.Combine(data + "X", "GAMEDATA.dat")), "sibling folder with same prefix");
        var ex = Assert.ThrowsException<UnauthorizedAccessException>(() => g.Ensure(Path.Combine(data, "GAMEDATA.dat")));
        StringAssert.Contains(ex.Message, "Install to Game");
    }

    [TestMethod]
    public void SaveToOriginal_DoesNotWriteSource()
    {
        var data = Tmp(); var gd = Path.Combine(data, "GAMEDATA.dat"); File.WriteAllText(gd, "orig");
        var g = new GameWriteGuard(() => new GameFolders(null, data, Tmp()));
        var ex = Assert.ThrowsException<UnauthorizedAccessException>(() => PlaybookService.CopyOverOriginal(Path.Combine(Tmp(), "p.dat"), gd, g));
        StringAssert.Contains(ex.Message, "Install to Game");
        Assert.AreEqual("orig", File.ReadAllText(gd));
    }

    [TestMethod]
    public void InstallFile_IntoGameFolder_IsRefused()
    {
        var data = Tmp(); var gd = Path.Combine(data, "GAMEDATA.dat"); File.WriteAllText(gd, "orig");
        var src = Path.Combine(Tmp(), "new.dat"); File.WriteAllText(src, "new");
        var g = new GameWriteGuard(() => new GameFolders(null, data, Tmp()));
        var r = PlaybookService.InstallFile(src, gd, () => false, g);
        Assert.IsFalse(r.Success);
        StringAssert.Contains(r.Error, "Install to Game");
        Assert.AreEqual("orig", File.ReadAllText(gd));
    }
}
