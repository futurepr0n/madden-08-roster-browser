using Madden08.API;
using Madden08.API.IO;
using Madden08.Server.Services;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class InstallSetBuilderTests
{
    static string Dir()
    {
        var d = Path.Combine(Path.GetTempPath(), "isb_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d); return d;
    }

    [TestMethod]
    public void Build_NoChanges_Empty()
    {
        var d = Dir(); File.WriteAllText(Path.Combine(d, "GAMEDATA.dat"), "G");
        var m = new WorkspaceManifest { SourceHashes = WorkspaceBaseline.HashFolder(d) };
        var set = InstallSetBuilder.Build(d, m);
        Assert.AreEqual(0, set.Files.Count);
        Assert.IsNull(set.RosterSource);
    }

    [TestMethod]
    public void Build_ChangedRosFile_IsRosterSource()
    {
        var d = Dir(); File.WriteAllText(Path.Combine(d, "my.ros"), "R");
        var m = new WorkspaceManifest { SourceHashes = WorkspaceBaseline.HashFolder(d) };
        File.WriteAllText(Path.Combine(d, "my.ros"), "R2");
        var set = InstallSetBuilder.Build(d, m);
        CollectionAssert.Contains(set.Files, "my.ros");
        Assert.AreEqual(Path.Combine(d, "my.ros"), set.RosterSource);
    }

    [TestMethod]
    public void Build_LateBaseline_Warns()
    {
        var d = Dir(); File.WriteAllText(Path.Combine(d, "a.dat"), "A");
        var m = new WorkspaceManifest { SourceHashes = WorkspaceBaseline.HashFolder(d), BaselineComputedLate = true };
        Assert.IsTrue(InstallSetBuilder.Build(d, m).Warnings.Any(w => w.Contains("baseline")));
    }

    [TestMethod, TestCategory("Data")]
    public void Build_RosterEdited_WritesBackAndIncludesDbTemplates()
    {
        var dbt = Environment.GetEnvironmentVariable("MADDEN_DBT");
        if (string.IsNullOrEmpty(dbt) || !File.Exists(dbt)) { Assert.Inconclusive("MADDEN_DBT not set"); return; }
        var d = Dir();
        File.Copy(dbt, Path.Combine(d, "DB_TEMPLATES.dat"));
        var m = new WorkspaceManifest { SourceHashes = WorkspaceBaseline.HashFolder(d) };
        Directory.CreateDirectory(Path.Combine(d, "_extracted"));
        var ros = Path.Combine(d, "_extracted", "roster_entry5.ros");
        File.WriteAllBytes(ros, TerfReader.ReadEntry(Path.Combine(d, "DB_TEMPLATES.dat"), 5).Data);
        int idx, newValue;
        using (var api = MaddenAPI.Open(ros))
        {
            var coch = api.GetTableRecords("COCH");
            idx = Enumerable.Range(0, coch.Count).First(i => Convert.ToInt32(coch[i]["TGID"]) == 1 && Convert.ToInt32(coch[i]["COPS"]) == 0);
            newValue = Convert.ToInt32(coch[idx]["CDID"]) == 0 ? 1 : 0;   // always a real change
            api.SetFieldValue("COCH", "CDID", idx, newValue);
            api.CompactAndSave();
        }
        var set = InstallSetBuilder.Build(d, m);
        CollectionAssert.Contains(set.Files, "DB_TEMPLATES.dat");
        Assert.AreEqual(ros, set.RosterSource);
        var e5 = Path.Combine(d, "e5check.db");
        File.WriteAllBytes(e5, TerfReader.ReadEntry(Path.Combine(d, "DB_TEMPLATES.dat"), 5).Data);
        using var check = MaddenAPI.Open(e5);
        Assert.AreEqual(newValue, check.GetFieldValue("COCH", "CDID", idx));
    }

    [TestMethod, TestCategory("Data")]
    public void Plan_ReportsPendingRosterWithoutWriting()
    {
        var dbt = Environment.GetEnvironmentVariable("MADDEN_DBT");
        if (string.IsNullOrEmpty(dbt) || !File.Exists(dbt)) { Assert.Inconclusive("MADDEN_DBT not set"); return; }
        var d = Dir();
        File.Copy(dbt, Path.Combine(d, "DB_TEMPLATES.dat"));
        var m = new WorkspaceManifest { SourceHashes = WorkspaceBaseline.HashFolder(d) };
        Directory.CreateDirectory(Path.Combine(d, "_extracted"));
        var ros = WorkspaceBaseline.ExtractedRosterPath(d);
        var bytes = TerfReader.ReadEntry(Path.Combine(d, "DB_TEMPLATES.dat"), 5).Data;
        bytes[^1] ^= 0xFF; File.WriteAllBytes(ros, bytes);
        var before = WorkspaceBaseline.Sha256(Path.Combine(d, "DB_TEMPLATES.dat"));
        var plan = InstallSetBuilder.Plan(d, m);
        CollectionAssert.Contains(plan.Files, "DB_TEMPLATES.dat");
        Assert.AreEqual(ros, plan.RosterSource);
        Assert.AreEqual(before, WorkspaceBaseline.Sha256(Path.Combine(d, "DB_TEMPLATES.dat")), "plan must not write");
    }
}
