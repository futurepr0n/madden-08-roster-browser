using Madden08.Server.Services.Playbook;

namespace Madden08.Server.Tests;

[TestClass]
public class CoachPlaybookOptionsTests
{
    [TestMethod]
    public void FromCatalog_InGameNamesToIds()
    {
        var (off, def) = CoachPlaybookOptions.FromCatalog([
            new("CHI - B.Johnson", true, 0, 40, []), new("CHI - B.Johnson", false, 0, 0, []),
            new("TEN - B.Callahan", false, 29, 29, []), new("West Coast", true, 36, 76, [])]);
        Assert.AreEqual(0, off["CHI - B.Johnson"]);
        Assert.AreEqual(36, off["West Coast"]);
        Assert.AreEqual(29, def["TEN - B.Callahan"]);
        Assert.IsFalse(off.ContainsKey("TEN - B.Callahan"));
    }

    [TestMethod]
    public void DuplicateNames_GetIdSuffix()
    {
        var (off, _) = CoachPlaybookOptions.FromCatalog([new("Custom", true, 3, 43, []), new("Custom", true, 4, 44, [])]);
        Assert.AreEqual(2, off.Count);
        CollectionAssert.AreEquivalent(new[] { 3, 4 }, off.Values.ToArray());
    }

    [TestMethod, TestCategory("Data")]
    public void FromRealCatalog_HasBears()
    {
        var dbt = Environment.GetEnvironmentVariable("MADDEN_DBT");
        if (string.IsNullOrEmpty(dbt) || !File.Exists(dbt)) { Assert.Inconclusive("MADDEN_DBT not set"); return; }
        var (off, def) = CoachPlaybookOptions.FromCatalog(PlaybookCatalog.Load(dbt)!);
        Assert.AreEqual(0, off["CHI - B.Johnson"]);
        Assert.AreEqual(0, def["CHI - B.Johnson"]);
    }
}
