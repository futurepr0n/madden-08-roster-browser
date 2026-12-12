using Madden08.Server.Services;

namespace Madden08.Server.Tests;

[TestClass]
public class GameSettingsTests
{
    static string Tmp() { var d = Path.Combine(Path.GetTempPath(), $"gs_{Guid.NewGuid():N}"); Directory.CreateDirectory(d); return d; }
    static string Install() { var d = Tmp(); File.WriteAllText(Path.Combine(d, "mainapp.exe"), "x"); return d; }
    static string Data() { var d = Tmp(); File.WriteAllText(Path.Combine(d, "GAMEDATA.dat"), "g"); File.WriteAllText(Path.Combine(d, "DB_TEMPLATES.dat"), "d"); return d; }

    [TestMethod]
    public void Detect_UsesRegistryAndDocuments()
    {
        var inst = Install(); var data = Data();
        var gs = new GameSettings(Path.Combine(Tmp(), "settings.json"), () => inst, data, Tmp());
        var st = gs.Status();
        Assert.IsTrue(st.Install.Ok, st.Install.Reason);
        Assert.IsTrue(st.Data.Ok, st.Data.Reason);
        Assert.AreEqual(inst, st.Folders.InstallDir);
    }

    [TestMethod]
    public void Detect_NoRegistry_InstallNotOk()
    {
        var gs = new GameSettings(Path.Combine(Tmp(), "settings.json"), () => null, Data(), Tmp());
        var st = gs.Status();
        Assert.IsFalse(st.Install.Ok);
        StringAssert.Contains(st.Install.Reason, "not found");
    }

    [TestMethod]
    public void Validate_MissingDataDir_ReportsReason()
    {
        var data = Data(); var path = Path.Combine(Tmp(), "settings.json");
        var gs = new GameSettings(path, () => Install(), data, Tmp());
        gs.Save(gs.Load());
        Directory.Delete(data, true);
        var st = new GameSettings(path, () => null, Tmp(), Tmp()).Status();
        Assert.IsFalse(st.Data.Ok);
        StringAssert.Contains(st.Data.Reason, "GAMEDATA.dat");
    }

    [TestMethod]
    public void SaveLoad_RoundTrips()
    {
        var path = Path.Combine(Tmp(), "settings.json");
        var f = new GameFolders(Install(), Data(), Tmp());
        new GameSettings(path, () => null, Tmp(), Tmp()).Save(f);
        Assert.AreEqual(f, new GameSettings(path, () => null, Tmp(), Tmp()).Load());
    }

    [TestMethod]
    public void Load_NoFile_FallsBackToDetect()
    {
        var inst = Install(); var data = Data(); var ws = Tmp();
        var f = new GameSettings(Path.Combine(Tmp(), "none", "settings.json"), () => inst, data, ws).Load();
        Assert.AreEqual(new GameFolders(inst, data, ws), f);
    }
}
