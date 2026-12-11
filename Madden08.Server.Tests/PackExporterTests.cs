using Madden08.API;
using Madden08.API.IO;
using Madden08.Server.Services;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class PackExporterTests
{
    const string Legacy = @"L:\Development\fatboy-football\Legacy FILES\2025JINXROSTER V9.50.ros";
    const string Pristine = @"E:\MaddenPC\EA SPORTS\Madden\data0\GAMEDATA-pristine-backup.dat";
    static readonly PackMeta Meta = new("T", "A", "1", "d");

    /// <summary>Source folder + workspace copy with a baseline manifest; returns (src, ws, manifest, root).</summary>
    static (string Src, string Ws, WorkspaceManifest M, string Root) Make(params (string Name, string From)[] files)
    {
        var root = Path.Combine(Path.GetTempPath(), $"pex_{Guid.NewGuid():N}");
        var src = Path.Combine(root, "src"); var ws = Path.Combine(root, "ws");
        Directory.CreateDirectory(src); Directory.CreateDirectory(ws);
        foreach (var (n, f) in files) { File.Copy(f, Path.Combine(src, n)); File.Copy(f, Path.Combine(ws, n)); }
        var m = new WorkspaceManifest { Id = "t", SourceDirectory = src, CopiedFiles = files.Select(f => f.Name).ToList(), SourceHashes = new(WorkspaceBaseline.HashFolder(src), StringComparer.OrdinalIgnoreCase) };
        return (src, ws, m, root);
    }

    static void EditCoach(string ros, int cdid)
    {
        using var api = MaddenAPI.Open(ros);
        var coch = api.GetTableRecords("COCH");
        int c = Enumerable.Range(0, coch.Count).First(i => Convert.ToInt32(coch[i]["TGID"]) == 19 && Convert.ToInt32(coch[i]["COPS"]) == 0);
        api.SetFieldValue("COCH", "CDID", c, cdid);
        api.CompactAndSave();
    }

    [TestMethod, TestCategory("Data")]
    public void Export_RosterCoachEdit_OneChange()
    {
        if (!File.Exists(Legacy)) { Assert.Inconclusive("legacy roster not found"); return; }
        var (_, ws, m, root) = Make(("jinx.ros", Legacy));
        try
        {
            EditCoach(Path.Combine(ws, "jinx.ros"), 18);
            var outp = Path.Combine(root, "p.m08pack");
            var r = PackExporter.Export(ws, m, Meta, outp, wholeFiles: false);
            Assert.IsTrue(r.Success, r.Error);
            var p = ModPack.Read(outp);
            Assert.AreEqual(1, p.RosterChanges.Count);
            Assert.AreEqual(("COCH", "CDID", 18), (p.RosterChanges[0].Table, p.RosterChanges[0].Field, Convert.ToInt32(p.RosterChanges[0].New)));
            Assert.AreEqual(0, p.Files.Count, "roster travels as changes, not as a file");
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod, TestCategory("Data")]
    public void Export_GamedataEntryChanged_OnlyThatEntry()
    {
        if (!File.Exists(Pristine)) { Assert.Inconclusive("pristine GAMEDATA not found"); return; }
        var (_, ws, m, root) = Make(("GAMEDATA.dat", Pristine));
        try
        {
            var gd = Path.Combine(ws, "GAMEDATA.dat");
            var e40 = TerfReader.Read(gd)[40].Data;
            TerfEntryWriter.ReplaceEntry(gd, 41, e40, gd);
            var outp = Path.Combine(root, "p.m08pack");
            var r = PackExporter.Export(ws, m, Meta, outp, wholeFiles: false);
            Assert.IsTrue(r.Success, r.Error);
            var p = ModPack.Read(outp);
            CollectionAssert.AreEqual(new[] { 41 }, p.GamedataEntries.Keys.ToArray());
            CollectionAssert.AreEqual(e40, p.GamedataEntries[41]);
            Assert.AreEqual(0, p.Files.Count);
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod, TestCategory("Data")]
    public void Export_SourceChanged_RefusesFieldLevel_WholeFilesWorks()
    {
        if (!File.Exists(Legacy)) { Assert.Inconclusive("legacy roster not found"); return; }
        var (src, ws, m, root) = Make(("jinx.ros", Legacy));
        try
        {
            EditCoach(Path.Combine(ws, "jinx.ros"), 18);
            EditCoach(Path.Combine(src, "jinx.ros"), 5);      // source moved on since the workspace was made
            var r = PackExporter.Export(ws, m, Meta, Path.Combine(root, "a.m08pack"), wholeFiles: false);
            Assert.IsFalse(r.Success);
            StringAssert.Contains(r.Error, "jinx.ros");
            var w = PackExporter.Export(ws, m, Meta, Path.Combine(root, "b.m08pack"), wholeFiles: true);
            Assert.IsTrue(w.Success, w.Error);
            Assert.IsTrue(ModPack.Read(Path.Combine(root, "b.m08pack")).Files.ContainsKey("jinx.ros"));
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod, TestCategory("Data")]
    public void Export_NoChanges_EmptyPackWarning()
    {
        if (!File.Exists(Legacy)) { Assert.Inconclusive("legacy roster not found"); return; }
        var (_, ws, m, root) = Make(("jinx.ros", Legacy));
        try
        {
            var r = PackExporter.Export(ws, m, Meta, Path.Combine(root, "p.m08pack"), wholeFiles: false);
            Assert.IsTrue(r.Success, r.Error);
            Assert.IsTrue(r.Warnings.Any(x => x.Contains("no changes", StringComparison.OrdinalIgnoreCase)));
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod, TestCategory("Data")]
    public void Export_RecordsRosterTarget()
    {
        if (!File.Exists(Legacy)) { Assert.Inconclusive("legacy roster not found"); return; }
        var (_, ws, m, root) = Make(("jinx.ros", Legacy));
        try
        {
            EditCoach(Path.Combine(ws, "jinx.ros"), 18);
            var outp = Path.Combine(root, "p.m08pack");
            Assert.IsTrue(PackExporter.Export(ws, m, Meta, outp, false).Success);
            Assert.AreEqual("jinx.ros", ModPack.Read(outp).RosterTarget);
        }
        finally { Directory.Delete(root, true); }
    }
}
