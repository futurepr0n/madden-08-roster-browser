using Madden08.API;
using Madden08.Server.Services.ModKit;
using Madden08.Server.Services.Playbook;

namespace Madden08.Server.Tests;

[TestClass]
public class LinkInputsTests
{
    const string Legacy = @"L:\Development\fatboy-football\Legacy FILES\2025JINXROSTER V9.50.ros";

    static string? TempRoster()
    {
        if (!File.Exists(Legacy)) return null;
        var tmp = Path.Combine(Path.GetTempPath(), $"links_{Guid.NewGuid():N}.ros");
        File.Copy(Legacy, tmp);
        return tmp;
    }

    [TestMethod, TestCategory("Data")]
    public void FromRoster_ReadsTeamsAndHeadCoaches()
    {
        var tmp = TempRoster();
        if (tmp == null) { Assert.Inconclusive("legacy roster not found"); return; }
        try
        {
            using var api = MaddenAPI.Open(tmp);
            var (teams, coaches) = LinkInputs.FromRoster(api);
            Assert.AreEqual(32, teams.Count);
            Assert.AreEqual(32, coaches.Count);
            var chi = teams.Single(t => t.TeamId == 1);
            Assert.AreEqual(("CHI", 0, 0), (chi.Abbrev, chi.OwnOffenseId, chi.OwnDefenseId));
        }
        finally { File.Delete(tmp); }
    }

    [TestMethod, TestCategory("Data")]
    public void RealRoster_FindsKnownMismatches()
    {
        var dbt = Environment.GetEnvironmentVariable("MADDEN_DBT");
        var tmp = TempRoster();
        if (tmp == null || string.IsNullOrEmpty(dbt) || !File.Exists(dbt)) { Assert.Inconclusive("data not available"); return; }
        try
        {
            using var api = MaddenAPI.Open(tmp);
            var (teams, coaches) = LinkInputs.FromRoster(api);
            var issues = LinkChecker.Check(teams, coaches, PlaybookCatalog.Load(dbt), null);
            var det = issues.Single(i => i.Id == "coach-other-team:19:offense");
            StringAssert.Contains(det.Message, "MIA - M.McDaniel");
            Assert.IsTrue(issues.Count(i => i.Kind == "coach-other-team") >= 15, $"{issues.Count(i => i.Kind == "coach-other-team")}");
        }
        finally { File.Delete(tmp); }
    }

    [TestMethod, TestCategory("Data")]
    public void ValidGameDataEntries_CountsTdbEntries()
    {
        var gd = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Madden NFL 08", "GAMEDATA.dat");
        if (!File.Exists(gd)) { Assert.Inconclusive("GAMEDATA not found"); return; }
        var tmp = Path.Combine(Path.GetTempPath(), $"gd_{Guid.NewGuid():N}.dat"); File.Copy(gd, tmp);
        try
        {
            var valid = LinkInputs.ValidGameDataEntries(tmp);
            Assert.IsTrue(valid.Contains(40) && valid.Contains(58));
            Assert.IsFalse(valid.Contains(102), "entry 102 is empty");
        }
        finally { File.Delete(tmp); }
    }

    [TestMethod, TestCategory("Data")]
    public void ValidGameDataEntries_PristineCopy_AllPlaybooksValid_AndCached()
    {
        const string pristine = @"E:\MaddenPC\EA SPORTS\Madden\data0\GAMEDATA-pristine-backup.dat";
        if (!File.Exists(pristine)) { Assert.Inconclusive("pristine GAMEDATA not found"); return; }
        var tmp = Path.Combine(Path.GetTempPath(), $"gdp_{Guid.NewGuid():N}.dat"); File.Copy(pristine, tmp);
        try
        {
            var a = LinkInputs.ValidGameDataEntriesCached(tmp);
            CollectionAssert.IsSubsetOf(Enumerable.Range(0, 79).ToArray(), a.ToArray(), "all playbook entries 0-78 are TDB after reading");
            Assert.AreSame(a, LinkInputs.ValidGameDataEntriesCached(tmp), "cached");
        }
        finally { File.Delete(tmp); }
    }
}
