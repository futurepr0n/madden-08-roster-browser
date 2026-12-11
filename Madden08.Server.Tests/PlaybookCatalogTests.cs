using Madden08.Server.Services.Playbook;

namespace Madden08.Server.Tests;

[TestClass]
public class PlaybookCatalogTests
{
    static string? Dbt()
    {
        var p = Environment.GetEnvironmentVariable("MADDEN_DBT");
        return string.IsNullOrEmpty(p) || !File.Exists(p) ? null : p;
    }

    [TestMethod]
    public void EntryFor_OffenseAdds40()
    {
        Assert.AreEqual(40, PlaybookCatalog.EntryFor(0, offense: true));
        Assert.AreEqual(29, PlaybookCatalog.EntryFor(29, offense: false));
    }

    [TestMethod]
    public void Catalog_MissingFile_ReturnsNull() =>
        Assert.IsNull(PlaybookCatalog.Load(Path.Combine(Path.GetTempPath(), "no_such_DB_TEMPLATES.dat")));

    [TestMethod, TestCategory("Data")]
    public void Catalog_BearsOffense_IsEntry40()
    {
        var dbt = Dbt();
        if (dbt == null) { Assert.Inconclusive("MADDEN_DBT not set"); return; }
        var cat = PlaybookCatalog.Load(dbt);
        Assert.IsNotNull(cat);
        var bears = cat!.Single(e => e.IsOffense && e.Name == "CHI - B.Johnson");
        Assert.AreEqual(0, bears.Bgid);
        Assert.AreEqual(40, bears.EntryIndex);
        Assert.IsTrue(cat.Count(e => e.IsOffense) >= 32 && cat.Count(e => !e.IsOffense) >= 32);
        // head coaches come from DB_TEMPLATES' built-in roster (entry 5): offense uses COCH.CPID
        Assert.IsTrue(cat.Any(e => e.HeadCoaches.Count > 0), "some playbook should list head coaches");
    }

    [TestMethod, TestCategory("Data")]
    public void Catalog_WithRoster_UsesThatRostersCoaches()
    {
        var dbt = Dbt();
        var ros = Environment.GetEnvironmentVariable("MADDEN_ROSTER");
        if (dbt == null || string.IsNullOrEmpty(ros) || !File.Exists(ros)) { Assert.Inconclusive("MADDEN_DBT/MADDEN_ROSTER not set"); return; }
        var cat = PlaybookCatalog.Load(dbt, ros)!;
        // JINX roster: Bears HC Ben Johnson has CPID 18 -> offensive playbook BGID 18 ("DET - D.Campbell", entry 58)
        var det = cat.Single(e => e.IsOffense && e.Bgid == 18);
        Assert.AreEqual(58, det.EntryIndex);
        Assert.IsTrue(det.HeadCoaches.Any(c => c.Contains("Ben Johnson")), string.Join(", ", det.HeadCoaches));
    }

    [TestMethod, TestCategory("Data")]
    public void LoadCached_ReusesUntilFileChanges()
    {
        var dbt = Dbt();
        if (dbt == null) { Assert.Inconclusive("MADDEN_DBT not set"); return; }
        var copy = Path.Combine(Path.GetTempPath(), $"dbt_{Guid.NewGuid():N}.dat");
        File.Copy(dbt, copy);
        try
        {
            var a = PlaybookCatalog.LoadCached(copy);
            var b = PlaybookCatalog.LoadCached(copy);
            Assert.IsNotNull(a);
            Assert.AreSame(a, b, "second call served from cache");
            File.SetLastWriteTimeUtc(copy, DateTime.UtcNow.AddMinutes(1));
            Assert.AreNotSame(a, PlaybookCatalog.LoadCached(copy), "reloaded after the file changed");
        }
        finally { File.Delete(copy); }
    }
}
