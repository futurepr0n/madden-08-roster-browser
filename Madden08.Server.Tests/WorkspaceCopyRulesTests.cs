using Madden08.Server.Services;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class WorkspaceCopyRulesTests
{
    static string Tmp() { var d = Path.Combine(Path.GetTempPath(), $"wcr_{Guid.NewGuid():N}"); Directory.CreateDirectory(d); return d; }
    static void Put(string root, string rel, string text = "x")
    {
        var p = Path.Combine(root, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, text);
    }

    [TestMethod]
    public void Plan_IncludesSubfolders()
    {
        var d = Tmp(); Put(d, @"Rosters\a.ros"); Put(d, @"Saved\x.fra"); Put(d, "GAMEDATA.dat");
        var rels = WorkspaceCopyRules.Plan(d).Files.Select(f => f.RelPath).ToList();
        CollectionAssert.AreEquivalent(new[] { @"Rosters\a.ros", @"Saved\x.fra", "GAMEDATA.dat" }, rels);
    }

    [TestMethod]
    public void Plan_ExcludesToolBackups()
    {
        var d = Tmp();
        var junk = new[] { "GAMEDATA.dat.before_install_20261211_144914", "GAMEDATA-backup-20260209-145007.dat",
            "madden.ini.bak-20261010", "DB_TEMPLATES.BKupdat", @"_modkit_installs\x", @"Rosters\r.ros.before_install_1" };
        foreach (var j in junk) Put(d, j);
        Put(d, "GAMEDATA.dat");
        var p = WorkspaceCopyRules.Plan(d);
        CollectionAssert.AreEqual(new[] { "GAMEDATA.dat" }, p.Files.Select(f => f.RelPath).ToList());
        foreach (var j in junk) Assert.IsTrue(p.Skipped.Any(s => s.StartsWith(j + ":")), j);
    }

    [TestMethod]
    public void Copy_SkipsBookkeepingNameCollision_WithWarning()
    {
        var d = Tmp(); Put(d, @"_extracted\f.dat"); Put(d, "workspace.json");
        var p = WorkspaceCopyRules.Plan(d);
        Assert.AreEqual(0, p.Files.Count);
        Assert.IsTrue(p.Skipped.Any(s => s.StartsWith(@"_extracted\f.dat:") && s.Contains("reserved")));
        Assert.IsTrue(p.Skipped.Any(s => s.StartsWith("workspace.json:") && s.Contains("reserved")));
    }

    [TestMethod]
    public void TotalBytes_IsSumOfIncluded()
    {
        var d = Tmp(); Put(d, "a.dat", "12345"); Put(d, @"S\b.dat", "123"); Put(d, "x.bak1", "1234567");
        Assert.AreEqual(8, WorkspaceCopyRules.Plan(d).TotalBytes);
    }

    [TestMethod]
    public void ChangedFiles_DetectsNestedEdit()
    {
        var d = Tmp(); Put(d, @"Rosters\a.ros", "one"); Put(d, "GAMEDATA.dat"); Put(d, @"_extracted\e.ros");
        var m = new WorkspaceManifest { SourceHashes = WorkspaceBaseline.HashFolder(d) };
        Assert.IsFalse(m.SourceHashes.ContainsKey(@"_extracted\e.ros"));
        File.WriteAllText(Path.Combine(d, @"Rosters\a.ros"), "two");
        CollectionAssert.AreEqual(new[] { @"Rosters\a.ros" }, WorkspaceBaseline.ChangedFiles(d, m));
    }
}
