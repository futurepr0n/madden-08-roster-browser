using Madden08.Server.Services;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class WorkspaceBaselineTests
{
    static string Dir()
    {
        var d = Path.Combine(Path.GetTempPath(), "ws_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d); return d;
    }

    [TestMethod]
    public void ChangedFiles_DetectsModifiedOnly()
    {
        var d = Dir();
        File.WriteAllText(Path.Combine(d, "a.dat"), "A"); File.WriteAllText(Path.Combine(d, "b.dat"), "B");
        var m = new WorkspaceManifest { SourceHashes = WorkspaceBaseline.HashFolder(d) };
        File.WriteAllText(Path.Combine(d, "b.dat"), "B2");
        CollectionAssert.AreEqual(new[] { "b.dat" }, WorkspaceBaseline.ChangedFiles(d, m).ToArray());
    }

    [TestMethod]
    public void ChangedFiles_IgnoresExtractedFolderAndManifest()
    {
        var d = Dir();
        File.WriteAllText(Path.Combine(d, "a.dat"), "A");
        var m = new WorkspaceManifest { SourceHashes = WorkspaceBaseline.HashFolder(d) };
        Directory.CreateDirectory(Path.Combine(d, "_extracted"));
        File.WriteAllText(Path.Combine(d, "_extracted", "roster_entry5.ros"), "X");
        File.WriteAllText(Path.Combine(d, "workspace.json"), "{}");
        Assert.AreEqual(0, WorkspaceBaseline.ChangedFiles(d, m).Count);
    }

    [TestMethod]
    public void HashFolder_ExcludesManifest()
    {
        var d = Dir();
        File.WriteAllText(Path.Combine(d, "workspace.json"), "{}");
        File.WriteAllText(Path.Combine(d, "a.dat"), "A");
        CollectionAssert.AreEquivalent(new[] { "a.dat" }, WorkspaceBaseline.HashFolder(d).Keys.ToArray());
    }

    [TestMethod, TestCategory("Data")]
    public void ExtractedRoster_OpenedButUnedited_NotChanged_EditedChanged()
    {
        var dbt = Environment.GetEnvironmentVariable("MADDEN_DBT");
        if (string.IsNullOrEmpty(dbt) || !File.Exists(dbt)) { Assert.Inconclusive("MADDEN_DBT not set"); return; }
        var d = Dir();
        File.Copy(dbt, Path.Combine(d, "DB_TEMPLATES.dat"));
        var m = new WorkspaceManifest { SourceHashes = WorkspaceBaseline.HashFolder(d) };
        Directory.CreateDirectory(Path.Combine(d, "_extracted"));
        var ros = Path.Combine(d, "_extracted", "roster_entry5.ros");
        File.WriteAllBytes(ros, Madden08.API.IO.TerfReader.ReadEntry(Path.Combine(d, "DB_TEMPLATES.dat"), 5).Data);
        Assert.IsFalse(WorkspaceBaseline.ExtractedRosterChanged(d, m));
        var bytes = File.ReadAllBytes(ros); bytes[^1] ^= 0xFF; File.WriteAllBytes(ros, bytes);
        Assert.IsTrue(WorkspaceBaseline.ExtractedRosterChanged(d, m));
    }

    [TestMethod]
    public void EnsureBaseline_OldWorkspace_ComputedLateAndSaved()
    {
        var d = Dir();
        File.WriteAllText(Path.Combine(d, "a.dat"), "A");
        var m = new WorkspaceManifest { Id = "old" };
        WorkspaceService.EnsureBaseline(d, m);
        Assert.IsTrue(m.BaselineComputedLate);
        Assert.AreEqual(1, m.SourceHashes.Count);
        Assert.IsTrue(WorkspaceService.ReadManifest(d).BaselineComputedLate, "saved to workspace.json");
    }
}
