using Madden08.API;
using Madden08.Server.Services;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class PackApplierTests
{
    const string Legacy = @"L:\Development\fatboy-football\Legacy FILES\2025JINXROSTER V9.50.ros";
    const string LegacyFra = @"L:\Development\fatboy-football\Legacy FILES\SFL.fra";
    const string Pristine = @"E:\MaddenPC\EA SPORTS\Madden\data0\GAMEDATA-pristine-backup.dat";
    string root = "";

    [TestInitialize] public void Init() { root = Path.Combine(Path.GetTempPath(), $"pap_{Guid.NewGuid():N}"); Directory.CreateDirectory(root); }
    [TestCleanup] public void Clean() { if (Directory.Exists(root)) Directory.Delete(root, true); }

    string Ws(string name, params (string N, string From)[] files)
    {
        var d = Path.Combine(root, name); Directory.CreateDirectory(d);
        foreach (var (n, f) in files) File.Copy(f, Path.Combine(d, n));
        return d;
    }

    static int Coach19(MaddenAPI api, string field)
    {
        var c = api.GetTableRecords("COCH");
        return Convert.ToInt32(c.First(r => Convert.ToInt32(r["TGID"]) == 19 && Convert.ToInt32(r["COPS"]) == 0)[field]);
    }

    /// <summary>Pack whose only change is the DET head coach's CDID → value (old = legacy value).</summary>
    ModPack CoachPack(int value)
    {
        var a = Path.Combine(root, $"base_{value}.ros"); var b = Path.Combine(root, $"edit_{value}.ros");
        File.Copy(Legacy, a); File.Copy(Legacy, b);
        using (var api = MaddenAPI.Open(b))
        {
            var c = api.GetTableRecords("COCH");
            int row = Enumerable.Range(0, c.Count).First(i => Convert.ToInt32(c[i]["TGID"]) == 19 && Convert.ToInt32(c[i]["COPS"]) == 0);
            api.SetFieldValue("COCH", "CDID", row, value);
            api.SetFieldValue("TEAM", "TDNA", Enumerable.Range(0, api.GetTableRecords("TEAM").Count).First(i => Convert.ToInt32(api.GetTableRecords("TEAM")[i]["TGID"]) == 1), $"Pack{value}");
            api.CompactAndSave();
        }
        return new ModPack { Meta = new("p", "a", "1", ""), RosterChanges = TdbDiff.Diff(a, b).Changes };
    }

    [TestMethod, TestCategory("Data")]
    public void ApplyToWorkspace_ReproducesCreatorWorkspace()
    {
        if (!File.Exists(Legacy)) { Assert.Inconclusive("legacy roster not found"); return; }
        var p = CoachPack(18);
        var ws = Ws("b", ("jinx.ros", Legacy));
        var r = PackApplier.ApplyToWorkspace(p, ws, _ => false, dryRun: false);
        Assert.IsTrue(r.Success, r.Error);
        Assert.AreEqual(2, r.Applied);
        Assert.AreEqual(0, TdbDiff.Diff(Path.Combine(root, "edit_18.ros"), Path.Combine(ws, "jinx.ros")).Changes.Count);
    }

    [TestMethod, TestCategory("Data")]
    public void ApplyTwice_SecondIsNoOp()
    {
        if (!File.Exists(Legacy)) { Assert.Inconclusive("legacy roster not found"); return; }
        var p = CoachPack(18);
        var ws = Ws("b", ("jinx.ros", Legacy));
        PackApplier.ApplyToWorkspace(p, ws, _ => false, false);
        var r = PackApplier.ApplyToWorkspace(p, ws, _ => false, false);
        Assert.AreEqual((0, 2, 0), (r.Applied, r.AlreadyApplied, r.Conflicts.Count));
    }

    [TestMethod, TestCategory("Data")]
    public void TwoPacksSameField_SecondConflicts()
    {
        if (!File.Exists(Legacy)) { Assert.Inconclusive("legacy roster not found"); return; }
        var p1 = CoachPack(18); var p2 = CoachPack(5);
        var ws = Ws("b", ("jinx.ros", Legacy));
        PackApplier.ApplyToWorkspace(p1, ws, _ => false, false);
        var r = PackApplier.ApplyToWorkspace(p2, ws, _ => false, false);
        Assert.AreEqual(2, r.Conflicts.Count);
        Assert.IsTrue(r.Conflicts.Any(c => c.Field == "CDID" && Convert.ToInt32(c.New) == 5));
        using var api = MaddenAPI.Open(Path.Combine(ws, "jinx.ros"));
        Assert.AreEqual(18, Coach19(api, "CDID"), "kept the first pack's value");
    }

    [TestMethod, TestCategory("Data")]
    public void UnknownEntryIndex_ErrorNothingWritten()
    {
        if (!File.Exists(Legacy) || !File.Exists(Pristine)) { Assert.Inconclusive("data not found"); return; }
        var p = CoachPack(18); p.GamedataEntries[500] = [1, 2, 3];
        var ws = Ws("b", ("jinx.ros", Legacy), ("GAMEDATA.dat", Pristine));
        var before = WorkspaceBaseline.HashFolder(ws);
        var r = PackApplier.ApplyToWorkspace(p, ws, _ => false, false);
        Assert.IsFalse(r.Success);
        StringAssert.Contains(r.Error, "500");
        CollectionAssert.AreEquivalent(before.ToList(), WorkspaceBaseline.HashFolder(ws).ToList());
    }

    [TestMethod, TestCategory("Data")]
    public void DryRun_WritesNothing()
    {
        if (!File.Exists(Legacy)) { Assert.Inconclusive("legacy roster not found"); return; }
        var p = CoachPack(18); p.Files["extra.txt"] = [65];
        var ws = Ws("b", ("jinx.ros", Legacy));
        var before = WorkspaceBaseline.HashFolder(ws);
        var r = PackApplier.ApplyToWorkspace(p, ws, _ => false, dryRun: true);
        Assert.IsTrue(r.Success, r.Error);
        Assert.AreEqual(2, r.Applied);
        CollectionAssert.Contains(r.FilesReplaced, "extra.txt");
        CollectionAssert.AreEquivalent(before.ToList(), WorkspaceBaseline.HashFolder(ws).ToList());
    }

    [TestMethod, TestCategory("Data")]
    public void ApplyToRoster_FranchiseCopy_BacksUpAndApplies()
    {
        if (!File.Exists(LegacyFra)) { Assert.Inconclusive("legacy franchise not found"); return; }
        var fra = Path.Combine(root, "SFL.fra"); File.Copy(LegacyFra, fra);
        int ccid, cdid;
        using (var api = MaddenAPI.Open(fra))
        {
            var row = api.GetTableRecords("COCH").First(r => Convert.ToInt32(r["TGID"]) == 19 && Convert.ToInt32(r["COPS"]) == 0);
            ccid = Convert.ToInt32(row["CCID"]); cdid = Convert.ToInt32(row["CDID"]);
        }
        int target = cdid == 18 ? 17 : 18;
        var p = new ModPack { RosterChanges = [new FieldChange("COCH", new() { ["CCID"] = ccid }, "CDID", cdid, target)] };
        var r = PackApplier.ApplyToRoster(p, fra, _ => false, dryRun: false);
        Assert.IsTrue(r.Success, r.Error);
        Assert.AreEqual(1, r.Applied);
        Assert.IsTrue(Directory.GetFiles(root, "SFL.fra.before_pack_*").Length == 1, "backup made");
        using var check = MaddenAPI.Open(fra);
        Assert.AreEqual(target, Coach19(check, "CDID"));
    }

    [TestMethod, TestCategory("Data")]
    public void WholeGamedataPlusEntries_Rejected()
    {
        if (!File.Exists(Legacy)) { Assert.Inconclusive("legacy roster not found"); return; }
        var ws = Ws("b", ("jinx.ros", Legacy));
        var p = new ModPack { Files = new() { ["GAMEDATA.dat"] = [1] }, GamedataEntries = new() { [40] = [2] } };
        var r = PackApplier.ApplyToWorkspace(p, ws, _ => false, false);
        Assert.IsFalse(r.Success); StringAssert.Contains(r.Error, "GAMEDATA.dat");
        Assert.IsFalse(File.Exists(Path.Combine(ws, "GAMEDATA.dat")));
    }

    [TestMethod, TestCategory("Data")]
    public void WholeDbTemplatesPlusRosterChanges_Rejected()
    {
        if (!File.Exists(Legacy)) { Assert.Inconclusive("legacy roster not found"); return; }
        var p = CoachPack(18); p.Files["DB_TEMPLATES.dat"] = [1];
        var r = PackApplier.ApplyToWorkspace(p, Ws("b", ("jinx.ros", Legacy)), _ => false, false);
        Assert.IsFalse(r.Success); StringAssert.Contains(r.Error, "DB_TEMPLATES.dat");
    }

    [TestMethod, TestCategory("Data")]
    public void Apply_LeavesNoStagingFiles()
    {
        if (!File.Exists(Legacy) || !File.Exists(Pristine)) { Assert.Inconclusive("data not found"); return; }
        var ws = Ws("b", ("jinx.ros", Legacy), ("GAMEDATA.dat", Pristine));
        var p = CoachPack(18); p.Files["extra.txt"] = [65];
        p.GamedataEntries[41] = Madden08.API.IO.TerfReader.Read(Path.Combine(ws, "GAMEDATA.dat"))[40].Data;
        Assert.IsTrue(PackApplier.ApplyToWorkspace(p, ws, _ => false, false).Success);
        Assert.AreEqual(0, Directory.GetFiles(ws, "*.packtmp").Length + Directory.GetFiles(ws, "*.writing").Length);
        CollectionAssert.AreEqual(p.GamedataEntries[41], Madden08.API.IO.TerfReader.Read(Path.Combine(ws, "GAMEDATA.dat"))[41].Data);
    }

    [TestMethod, TestCategory("Data")]
    public void RosterTarget_Ros_UsedEvenWhenWorkspaceHasDbTemplates()
    {
        var dbt = Environment.GetEnvironmentVariable("MADDEN_DBT");
        if (!File.Exists(Legacy) || string.IsNullOrEmpty(dbt) || !File.Exists(dbt)) { Assert.Inconclusive("data not found"); return; }
        var p = CoachPack(18); p.RosterTarget = "jinx.ros";
        var ws = Ws("b", ("jinx.ros", Legacy), ("DB_TEMPLATES.dat", dbt));
        var dbtHash = WorkspaceBaseline.Sha256(Path.Combine(ws, "DB_TEMPLATES.dat"));
        var r = PackApplier.ApplyToWorkspace(p, ws, _ => false, false);
        Assert.AreEqual(2, r.Applied, r.Error);
        Assert.AreEqual(dbtHash, WorkspaceBaseline.Sha256(Path.Combine(ws, "DB_TEMPLATES.dat")), "DB_TEMPLATES untouched");
        using var api = MaddenAPI.Open(Path.Combine(ws, "jinx.ros"));
        Assert.AreEqual(18, Coach19(api, "CDID"));
    }
}
