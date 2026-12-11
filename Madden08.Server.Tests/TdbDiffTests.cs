using Madden08.API;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class TdbDiffTests
{
    const string Legacy = @"L:\Development\fatboy-football\Legacy FILES\2025JINXROSTER V9.50.ros";

    static string? Copy()
    {
        if (!File.Exists(Legacy)) return null;
        var t = Path.Combine(Path.GetTempPath(), $"diff_{Guid.NewGuid():N}.ros"); File.Copy(Legacy, t); return t;
    }

    static (int teamRow, int coachRow) EditCopy(string path, string teamName, int cdid)
    {
        using var api = MaddenAPI.Open(path);
        var teams = api.GetTableRecords("TEAM");
        int t = Enumerable.Range(0, teams.Count).First(i => Convert.ToInt32(teams[i]["TGID"]) == 1);
        api.SetFieldValue("TEAM", "TDNA", t, teamName);
        var coch = api.GetTableRecords("COCH");
        int c = Enumerable.Range(0, coch.Count).First(i => Convert.ToInt32(coch[i]["TGID"]) == 19 && Convert.ToInt32(coch[i]["COPS"]) == 0);
        api.SetFieldValue("COCH", "CDID", c, cdid);
        api.CompactAndSave();
        return (t, c);
    }

    [TestMethod, TestCategory("Data")]
    public void TableKeys_MatchSchema()
    {
        var a = Copy(); if (a == null) { Assert.Inconclusive("legacy roster not found"); return; }
        try
        {
            using var api = MaddenAPI.Open(a);
            foreach (var t in new[] { "PLAY", "TEAM", "COCH", "CITY", "STAD" })
            {
                var key = TableKeys.For(t);
                Assert.IsNotNull(key, t);
                Assert.IsTrue(api.GetFieldSchemas(t).Any(f => f.Name == key), $"{t}.{key} not in schema");
            }
            Assert.AreEqual("CCID", TableKeys.For("COCH"));
        }
        finally { File.Delete(a); }
    }

    [TestMethod, TestCategory("Data")]
    public void Diff_Identical_NoChanges()
    {
        var a = Copy(); var b = Copy(); if (a == null || b == null) { Assert.Inconclusive("legacy roster not found"); return; }
        try { Assert.AreEqual(0, TdbDiff.Diff(a, b).Changes.Count); }
        finally { File.Delete(a); File.Delete(b); }
    }

    [TestMethod, TestCategory("Data")]
    public void Diff_FindsTeamNameAndCoachPlaybookChange()
    {
        var a = Copy(); var b = Copy(); if (a == null || b == null) { Assert.Inconclusive("legacy roster not found"); return; }
        try
        {
            EditCopy(b, "ZZBears", 18);
            var d = TdbDiff.Diff(a, b).Changes;
            Assert.AreEqual(2, d.Count, string.Join("; ", d.Select(c => $"{c.Table}.{c.Field}")));
            var team = d.Single(c => c.Table == "TEAM");
            Assert.AreEqual(("TDNA", "ZZBears", 1), (team.Field, team.New?.ToString(), Convert.ToInt32(team.Key["TGID"])));
            var coach = d.Single(c => c.Table == "COCH");
            Assert.AreEqual(("CDID", 18), (coach.Field, Convert.ToInt32(coach.New)));
            Assert.IsTrue(coach.Key.ContainsKey("CCID"));
        }
        finally { File.Delete(a); File.Delete(b); }
    }

    [TestMethod, TestCategory("Data")]
    public void Apply_ReproducesEdits_ThenAlreadyApplied()
    {
        var a = Copy(); var b = Copy(); var c = Copy(); if (a == null || b == null || c == null) { Assert.Inconclusive("legacy roster not found"); return; }
        try
        {
            EditCopy(b, "ZZBears", 18);
            var changes = TdbDiff.Diff(a, b).Changes;
            using (var api = MaddenAPI.Open(c))
            {
                var r = TdbDiff.Apply(api, changes, _ => false);
                Assert.AreEqual(2, r.Applied);
                api.CompactAndSave();
            }
            Assert.AreEqual(0, TdbDiff.Diff(b, c).Changes.Count, "c now equals b in every keyed table");
            using (var api = MaddenAPI.Open(c))
                Assert.AreEqual(2, TdbDiff.Apply(api, changes, _ => false).AlreadyApplied);
        }
        finally { File.Delete(a); File.Delete(b); File.Delete(c); }
    }

    [TestMethod, TestCategory("Data")]
    public void Apply_Conflict_SkipsByDefault_OverwriteWhenChosen()
    {
        var a = Copy(); var b = Copy(); var c = Copy(); if (a == null || b == null || c == null) { Assert.Inconclusive("legacy roster not found"); return; }
        try
        {
            EditCopy(b, "ZZBears", 18);
            EditCopy(c, "Other", 5);           // the player changed the same fields differently
            var changes = TdbDiff.Diff(a, b).Changes;
            using var api = MaddenAPI.Open(c);
            var r = TdbDiff.Apply(api, changes, _ => false);
            Assert.AreEqual(0, r.Applied); Assert.AreEqual(2, r.Conflicts.Count);
            var r2 = TdbDiff.Apply(api, changes, ch => ch.Table == "TEAM");
            Assert.AreEqual(1, r2.Applied); Assert.AreEqual(1, r2.Conflicts.Count);
        }
        finally { File.Delete(a); File.Delete(b); File.Delete(c); }
    }

    [TestMethod, TestCategory("Data")]
    public void Apply_MissingKey_Reported()
    {
        var c = Copy(); if (c == null) { Assert.Inconclusive("legacy roster not found"); return; }
        try
        {
            using var api = MaddenAPI.Open(c);
            var r = TdbDiff.Apply(api, [new FieldChange("TEAM", new() { ["TGID"] = 9999 }, "TDNA", "x", "y")], _ => false);
            Assert.AreEqual(1, r.Missing.Count);
        }
        finally { File.Delete(c); }
    }

    [TestMethod, TestCategory("Data")]
    public void Diff_FileHeldOpenElsewhere_StaysUsable()
    {
        var a = Copy(); var b = Copy(); if (a == null || b == null) { Assert.Inconclusive("legacy roster not found"); return; }
        try
        {
            var held = MaddenAPI.Open(b);                 // the editor has the workspace roster open
            TdbDiff.Diff(a, b);
            held.Close();                                 // must not fail: Diff may not close the editor's handle
        }
        finally { File.Delete(a); File.Delete(b); }
    }

    [TestMethod, TestCategory("Data")]
    public void Apply_ValueThatIsNotAnInteger_ReportedNotThrown()
    {
        var c = Copy(); if (c == null) { Assert.Inconclusive("legacy roster not found"); return; }
        try
        {
            using var api = MaddenAPI.Open(c);
            var old = api.GetTableRecords("TEAM").First(r => Convert.ToInt32(r["TGID"]) == 1)["TOPB"];
            var r = TdbDiff.Apply(api, [new FieldChange("TEAM", new() { ["TGID"] = 1 }, "TOPB", old, "1.5")], _ => false);
            Assert.AreEqual((0, 1), (r.Applied, r.Missing.Count));
        }
        finally { File.Delete(c); }
    }
}
