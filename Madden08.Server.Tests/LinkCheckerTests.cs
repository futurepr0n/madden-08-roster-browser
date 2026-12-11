using Madden08.Server.Services.ModKit;
using Madden08.Server.Services.Playbook;

namespace Madden08.Server.Tests;

[TestClass]
public class LinkCheckerTests
{
    static readonly List<TeamLink> Teams = [new(1, "CHI", 0, 0), new(19, "DET", 18, 18)];
    static readonly List<CatalogEntry> Catalog =
    [
        new("CHI - B.Johnson", true, 0, 40, []), new("CHI - B.Johnson", false, 0, 0, []),
        new("DET - D.Campbell", true, 18, 58, []), new("DET - D.Campbell", false, 18, 18, []),
        new("MIA - M.McDaniel", true, 11, 51, []), new("TEN - B.Callahan", false, 29, 29, []),
    ];
    static readonly HashSet<int> Valid = [0, 18, 29, 40, 51, 58];

    [TestMethod]
    public void CoachOnOwnPlaybooks_NoIssues() =>
        Assert.AreEqual(0, LinkChecker.Check(Teams, [new(1, 1, "Ben Johnson", 0, 0), new(2, 19, "Dan Campbell", 18, 18)], Catalog, Valid).Count);

    [TestMethod]
    public void ChiDefenseOnTen_WarnsWithOwnFix()
    {
        var issues = LinkChecker.Check(Teams, [new(7, 1, "Matt Eberflus", 0, 29), new(2, 19, "Dan Campbell", 18, 18)], Catalog, Valid);
        var i = issues.Single();
        Assert.AreEqual("coach-other-team:1:defense", i.Id);
        Assert.AreEqual("warning", i.Severity);
        StringAssert.Contains(i.Message, "TEN - B.Callahan");
        Assert.AreEqual(new LinkFix(7, "defense", 0), i.Fix);
    }

    [TestMethod]
    public void MissingPlab_Error()
    {
        var i = LinkChecker.Check(Teams, [new(7, 1, "X", 99, 0), new(2, 19, "Y", 18, 18)], Catalog, Valid)
            .Single(x => x.Kind == "playbook-missing");
        Assert.AreEqual("error", i.Severity);
    }

    [TestMethod]
    public void InvalidGameDataEntry_Error()
    {
        var issues = LinkChecker.Check(Teams, [new(7, 1, "X", 11, 0), new(2, 19, "Y", 18, 18)], Catalog, new HashSet<int> { 0, 18, 58 });
        Assert.IsTrue(issues.Any(x => x.Kind == "playbook-entry-invalid" && x.Severity == "error" && x.Message.Contains("51")));
    }

    [TestMethod]
    public void NoCatalog_SingleWarning_CoachRulesStillRun()
    {
        var issues = LinkChecker.Check(Teams, [new(7, 1, "X", 0, 29), new(2, 19, "Y", 18, 18)], null, null);
        Assert.AreEqual(1, issues.Count(x => x.Kind == "catalog-unavailable"));
        Assert.IsTrue(issues.Any(x => x.Kind == "coach-other-team"));
    }

    [TestMethod]
    public void TwoHeadCoaches_WarnNoFix()
    {
        var i = LinkChecker.Check(Teams, [new(7, 1, "A", 0, 0), new(8, 1, "B", 0, 0), new(2, 19, "Y", 18, 18)], Catalog, Valid)
            .Single(x => x.Kind == "two-head-coaches");
        Assert.IsNull(i.Fix);
        StringAssert.Contains(i.Message, "A"); StringAssert.Contains(i.Message, "B");
    }

    [TestMethod]
    public void NoHeadCoach_Warn() =>
        Assert.IsTrue(LinkChecker.Check(Teams, [new(2, 19, "Y", 18, 18)], Catalog, Valid).Any(x => x.Kind == "no-head-coach" && x.TeamId == 1));

    [TestMethod]
    public void TeamFieldsPointElsewhere_WarnWithTeamFix()
    {
        var teams = new List<TeamLink> { new(19, "DET", 18, 18, 11, 18) };
        var i = LinkChecker.Check(teams, [new(2, 19, "Dan Campbell", 18, 18)], Catalog, Valid).Single();
        Assert.AreEqual("team-fields-other:19:offense", i.Id);
        Assert.AreEqual(new LinkFix(19, "offense", 18, "team"), i.Fix);
    }

    [TestMethod]
    public void InvalidGameDataEntry_OffersOwnFix()
    {
        var i = LinkChecker.Check(Teams, [new(7, 1, "X", 11, 0), new(2, 19, "Y", 18, 18)], Catalog, new HashSet<int> { 0, 18, 40, 58 })
            .Single(x => x.Kind == "playbook-entry-invalid");
        Assert.AreEqual(new LinkFix(7, "offense", 0), i.Fix);
    }

    [TestMethod]
    public void GenericPlaybook_SeparateInfoKind_NotCoachOtherTeam()
    {
        var cat = Catalog.Concat([new CatalogEntry("West Coast", true, 36, 76, [])]).ToList();
        var issues = LinkChecker.Check(Teams, [new(7, 1, "X", 36, 0), new(2, 19, "Y", 18, 18)], cat, new HashSet<int> { 0, 18, 58, 76 });
        Assert.IsFalse(issues.Any(i => i.Kind == "coach-other-team"));
        var g = issues.Single(i => i.Kind == "coach-generic-playbook");
        Assert.AreEqual("info", g.Severity);
        StringAssert.Contains(g.Message, "West Coast");
    }

    [TestMethod]
    public void EntriesUnavailable_Warns()
    {
        var issues = LinkChecker.Check(Teams, [new(7, 1, "X", 0, 0), new(2, 19, "Y", 18, 18)], Catalog, null, entriesError: "file locked");
        StringAssert.Contains(issues.Single(i => i.Kind == "entries-unavailable").Message, "file locked");
    }
}
