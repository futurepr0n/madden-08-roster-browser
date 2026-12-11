using Madden08.Server.Services;

namespace Madden08.Server.Tests;

[TestClass]
public class MaddenServiceReloadTests
{
    // Read-only source: the original JINX roster. Tests only ever touch a temp copy.
    const string Legacy = @"L:\Development\fatboy-football\Legacy FILES\2025JINXROSTER V9.50.ros";

    [TestMethod, TestCategory("Data")]
    public void Reload_DiscardsUnsavedEdits_FileUnchanged()
    {
        if (!File.Exists(Legacy)) { Assert.Inconclusive("legacy roster not found"); return; }
        var tmp = Path.Combine(Path.GetTempPath(), $"reload_{Guid.NewGuid():N}.ros");
        File.Copy(Legacy, tmp);
        var before = File.ReadAllBytes(tmp);
        var svc = new MaddenService();
        try
        {
            svc.Open(tmp);
            var team = svc.Execute(a => a.Teams.First());
            svc.UpdateTeam(team with { Name = "ZZ TEST" });
            Assert.AreEqual("ZZ TEST", svc.Execute(a => a.Teams.First(t => t.Id == team.Id).Name), "edit staged");
            svc.Reload();
            Assert.AreEqual(team.Name, svc.Execute(a => a.Teams.First(t => t.Id == team.Id).Name), "edit discarded");
            svc.Close();
            CollectionAssert.AreEqual(before, File.ReadAllBytes(tmp), "file never written");
        }
        finally { svc.Dispose(); File.Delete(tmp); }
    }

    [TestMethod, TestCategory("Data")]
    public void SaveIfDirty_UneditedRoster_FileUnchanged_EditedSaved()
    {
        if (!File.Exists(Legacy)) { Assert.Inconclusive("legacy roster not found"); return; }
        var tmp = Path.Combine(Path.GetTempPath(), $"dirty_{Guid.NewGuid():N}.ros");
        File.Copy(Legacy, tmp);
        var before = File.ReadAllBytes(tmp);
        var svc = new MaddenService();
        try
        {
            svc.Open(tmp);
            Assert.IsFalse(svc.IsDirty);
            Assert.IsFalse(svc.SaveIfDirty());
            CollectionAssert.AreEqual(before, File.ReadAllBytes(tmp), "clean roster not rewritten");
            var team = svc.Execute(a => a.Teams.First());
            svc.UpdateTeam(team with { Name = "ZZ TEST" });
            Assert.IsTrue(svc.IsDirty);
            Assert.IsTrue(svc.SaveIfDirty());
            Assert.IsFalse(svc.IsDirty);
        }
        finally { svc.Dispose(); File.Delete(tmp); }
    }
}
