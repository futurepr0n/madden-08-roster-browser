using Madden08.Server.Services;

namespace Madden08.Server.Tests;

[TestClass]
public class InstallTests
{
    static string TempDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "inst_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d); return d;
    }

    [TestMethod]
    public void InstallFile_BacksUpThenCopies()
    {
        var d = TempDir(); var src = Path.Combine(d, "edited.dat"); var target = Path.Combine(d, "GAMEDATA.dat");
        File.WriteAllText(src, "NEW"); File.WriteAllText(target, "OLD");
        var r = PlaybookService.InstallFile(src, target, () => false);
        Assert.IsTrue(r.Success, r.Error);
        Assert.AreEqual("NEW", File.ReadAllText(target));
        Assert.IsNotNull(r.BackupPath);
        StringAssert.StartsWith(Path.GetFileName(r.BackupPath), "GAMEDATA.dat.before_install_");
        Assert.AreEqual("OLD", File.ReadAllText(r.BackupPath!));
    }

    [TestMethod]
    public void InstallFile_RefusesWhileGameRuns()
    {
        var d = TempDir(); var src = Path.Combine(d, "edited.dat"); var target = Path.Combine(d, "GAMEDATA.dat");
        File.WriteAllText(src, "NEW"); File.WriteAllText(target, "OLD");
        var r = PlaybookService.InstallFile(src, target, () => true);
        Assert.IsFalse(r.Success);
        StringAssert.Contains(r.Error, "Madden");
        Assert.AreEqual("OLD", File.ReadAllText(target));
        Assert.AreEqual(2, Directory.GetFiles(d).Length, "no backup made");
    }

    [TestMethod]
    public void InstallFile_MissingFolder_Errors()
    {
        var d = TempDir(); var src = Path.Combine(d, "edited.dat"); File.WriteAllText(src, "NEW");
        var r = PlaybookService.InstallFile(src, Path.Combine(d, "nope", "GAMEDATA.dat"), () => false);
        Assert.IsFalse(r.Success);
        StringAssert.Contains(r.Error, "nope");
    }

    [TestMethod]
    public void DefaultTarget_IsDocumentsMaddenFolder()
    {
        StringAssert.EndsWith(PlaybookService.DefaultGameDataTarget, Path.Combine("Madden NFL 08", "GAMEDATA.dat"));
        StringAssert.StartsWith(PlaybookService.DefaultGameDataTarget, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
    }
}
