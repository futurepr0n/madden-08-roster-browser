using System.Text.Json;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class ModInstallerTests
{
    string ws = "", target = "";

    [TestInitialize]
    public void Setup()
    {
        var root = Path.Combine(Path.GetTempPath(), "mi_" + Guid.NewGuid().ToString("N"));
        ws = Path.Combine(root, "ws"); target = Path.Combine(root, "game");
        Directory.CreateDirectory(ws); Directory.CreateDirectory(Path.Combine(target, "Rosters"));
        File.WriteAllText(Path.Combine(target, "GAMEDATA.dat"), "G0");
        File.WriteAllText(Path.Combine(target, "Rosters", "my.ros"), "R0");
        File.WriteAllText(Path.Combine(ws, "GAMEDATA.dat"), "G1");
        File.WriteAllText(Path.Combine(ws, "roster.ros"), "R1");
    }

    string T(params string[] p) => File.ReadAllText(Path.Combine(new[] { target }.Concat(p).ToArray()));
    InstallSet Set(params string[] files) => new(files.ToList(), Path.Combine(ws, "roster.ros"), []);
    InstallReport Install(InstallSet s, bool running = false) =>
        ModInstaller.Install(ws, s, target, [Path.Combine(target, "Rosters", "my.ros")], () => running, "ws1");

    [TestMethod]
    public void Install_CopiesAndKeepsOriginalsOnce()
    {
        var r = Install(Set("GAMEDATA.dat"));
        Assert.IsTrue(r.Success, r.Error);
        Assert.AreEqual("G1", T("GAMEDATA.dat"));
        Assert.AreEqual("R1", T("Rosters", "my.ros"));
        Assert.AreEqual("G0", T("_modkit_originals", "GAMEDATA.dat"));
        Assert.AreEqual("R0", T("_modkit_originals", "Rosters", "my.ros"));
    }

    [TestMethod]
    public void Install_SecondTime_OriginalsUnchanged_NewInstallDir()
    {
        var a = Install(Set("GAMEDATA.dat"));
        File.WriteAllText(Path.Combine(ws, "GAMEDATA.dat"), "G2");
        var b = Install(Set("GAMEDATA.dat"));
        Assert.IsTrue(a.Success && b.Success);
        Assert.AreNotEqual(a.InstallDir, b.InstallDir);
        Assert.AreEqual("G0", T("_modkit_originals", "GAMEDATA.dat"));
        Assert.AreEqual("G2", T("GAMEDATA.dat"));
    }

    [TestMethod]
    public void UndoLast_RestoresStateBeforeLastInstall()
    {
        Install(Set("GAMEDATA.dat"));
        File.WriteAllText(Path.Combine(ws, "GAMEDATA.dat"), "G2");
        Install(Set("GAMEDATA.dat"));
        var u = ModInstaller.UndoLast(target, () => false);
        Assert.IsTrue(u.Success, u.Error);
        Assert.AreEqual("G1", T("GAMEDATA.dat"));
        var u2 = ModInstaller.UndoLast(target, () => false);
        Assert.IsTrue(u2.Success, u2.Error);
        Assert.AreEqual("G0", T("GAMEDATA.dat"));
        Assert.AreEqual("R0", T("Rosters", "my.ros"));
    }

    [TestMethod]
    public void RestoreOriginals_ReturnsFirstState()
    {
        Install(Set("GAMEDATA.dat"));
        File.WriteAllText(Path.Combine(ws, "GAMEDATA.dat"), "G2");
        Install(Set("GAMEDATA.dat"));
        var r = ModInstaller.RestoreOriginals(target, () => false);
        Assert.IsTrue(r.Success, r.Error);
        Assert.AreEqual("G0", T("GAMEDATA.dat"));
        Assert.AreEqual("R0", T("Rosters", "my.ros"));
    }

    [TestMethod]
    public void Install_MissingTargetFile_NotInstalled_OthersInstalled()
    {
        File.WriteAllText(Path.Combine(ws, "UIS_LIB_NEW.dat"), "A1");
        var r = Install(Set("GAMEDATA.dat", "UIS_LIB_NEW.dat"));
        Assert.IsTrue(r.Success, r.Error);
        CollectionAssert.Contains(r.NotInstalled, "UIS_LIB_NEW.dat");
        CollectionAssert.Contains(r.Installed, "GAMEDATA.dat");
        Assert.IsFalse(File.Exists(Path.Combine(target, "UIS_LIB_NEW.dat")));
    }

    [TestMethod]
    public void Install_Empty_NothingWritten()
    {
        var r = Install(new InstallSet([], null, []));
        Assert.IsTrue(r.Success);
        Assert.AreEqual(0, r.Installed.Count);
        Assert.IsNull(r.InstallDir);
        Assert.IsFalse(Directory.Exists(Path.Combine(target, "_modkit_installs")));
        Assert.AreEqual("G0", T("GAMEDATA.dat"));
    }

    [TestMethod]
    public void AllOps_RefuseWhileGameRuns()
    {
        Install(Set("GAMEDATA.dat"));
        Assert.IsFalse(Install(Set("GAMEDATA.dat"), running: true).Success);
        Assert.IsFalse(ModInstaller.UndoLast(target, () => true).Success);
        Assert.IsFalse(ModInstaller.RestoreOriginals(target, () => true).Success);
        Assert.AreEqual("G1", T("GAMEDATA.dat"));
    }

    [TestMethod]
    public void Install_WritesInstallJsonWithHashes()
    {
        var r = Install(Set("GAMEDATA.dat"));
        var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(r.InstallDir!, "install.json")));
        Assert.AreEqual("ws1", doc.RootElement.GetProperty("workspaceId").GetString());
        var files = doc.RootElement.GetProperty("files").EnumerateArray().ToList();
        Assert.AreEqual(2, files.Count);
        var g = files.Single(f => f.GetProperty("name").GetString() == "GAMEDATA.dat");
        Assert.AreEqual(WorkspaceBaseline.Sha256(Path.Combine(target, "GAMEDATA.dat")), g.GetProperty("newSha256").GetString());
        Assert.IsFalse(string.IsNullOrEmpty(g.GetProperty("oldSha256").GetString()));
    }

    [TestMethod]
    public void UndoLast_FileChangedSinceInstall_RefusesUnlessForced()
    {
        Install(Set("GAMEDATA.dat"));
        File.WriteAllText(Path.Combine(target, "GAMEDATA.dat"), "SOMEONE ELSE");
        var r = ModInstaller.UndoLast(target, () => false);
        Assert.IsFalse(r.Success);
        StringAssert.Contains(r.Error, "GAMEDATA.dat");
        Assert.AreEqual("SOMEONE ELSE", T("GAMEDATA.dat"), "nothing overwritten");
        var f = ModInstaller.UndoLast(target, () => false, force: true);
        Assert.IsTrue(f.Success, f.Error);
        Assert.AreEqual("G0", T("GAMEDATA.dat"));
    }

    [TestMethod]
    public void RestoreOriginals_BacksUpCurrentFilesFirst()
    {
        Install(Set("GAMEDATA.dat"));
        var r = ModInstaller.RestoreOriginals(target, () => false);
        Assert.IsTrue(r.Success, r.Error);
        var backups = Directory.GetFiles(Path.Combine(target, ModInstaller.RestoreBackupsDir), "GAMEDATA.dat", SearchOption.AllDirectories);
        Assert.AreEqual(1, backups.Length);
        Assert.AreEqual("G1", File.ReadAllText(backups[0]));
    }

    [TestMethod]
    public void UndoLast_MissingInstallRecord_ReportsError()
    {
        var r = Install(Set("GAMEDATA.dat"));
        File.Delete(Path.Combine(r.InstallDir!, "install.json"));
        var u = ModInstaller.UndoLast(target, () => false);
        Assert.IsFalse(u.Success);
        StringAssert.Contains(u.Error, "record");
    }
}
