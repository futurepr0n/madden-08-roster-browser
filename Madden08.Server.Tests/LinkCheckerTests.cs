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
    public void ChiDefenseOnTen_WhileOwnNamePlaybookExists_InfoWithFix()
    {
        var issues = LinkChecker.Check(Teams, [new(7, 1, "Ben Johnson", 0, 29), new(2, 19, "Dan Campbell", 18, 18)], Catalog, Valid);
        var i = issues.Single();
        Assert.AreEqual("coach-other-team:1:defense", i.Id);
        Assert.AreEqual("info", i.Severity, "coaching-tree choices are respected (owner 2026-12-11)");
        StringAssert.Contains(i.Message, "TEN - B.Callahan");
        StringAssert.Contains(i.Message, "CHI - B.Johnson");
        Assert.AreEqual(new LinkFix(7, "defense", 0), i.Fix);
    }

    [TestMethod]
    public void CampbellOnMia_WhileDetCampbellExists_InfoWithFixToHisPlaybook()
    {
        var i = LinkChecker.Check(Teams, [new(7, 1, "Ben Johnson", 0, 0), new(2, 19, "Dan Campbell", 11, 18)], Catalog, Valid).Single();
        Assert.AreEqual(("coach-other-team:19:offense", "info"), (i.Id, i.Severity));
        Assert.AreEqual(new LinkFix(2, "offense", 18), i.Fix);
    }

    [TestMethod]
    public void NoPlaybookCarriesCoachName_BorrowedInfoWithoutFix()
    {
        var i = LinkChecker.Check(Teams, [new(7, 1, "Matt Eberflus", 0, 29), new(2, 19, "Dan Campbell", 18, 18)], Catalog, Valid).Single();
        Assert.AreEqual(("coach-borrowed-playbook:1:defense", "info"), (i.Id, i.Severity));
        StringAssert.Contains(i.Message, "TEN - B.Callahan");
        Assert.IsNull(i.Fix);
    }

    [TestMethod]
    public void CoachOnAnotherTeamsPlaybookNamedAfterHim_NoIssue()
    {
        var teams = Teams.Concat([new TeamLink(24, "LAC", 23, 23)]).ToList();
        var cat = Catalog.Concat([new CatalogEntry("BAL - J. Harbaugh", true, 2, 42, []), new CatalogEntry("BAL - J. Harbaugh", false, 2, 2, []),
                                  new CatalogEntry("LAC - B.Staley", true, 23, 63, []), new CatalogEntry("LAC - B.Staley", false, 23, 23, [])]).ToList();
        var issues = LinkChecker.Check(teams, [new(7, 1, "Ben Johnson", 0, 0), new(2, 19, "Dan Campbell", 18, 18), new(9, 24, "Jim Harbaugh", 2, 2)],
                                       cat, new HashSet<int> { 0, 2, 18, 23, 40, 42, 58, 63 });
        Assert.AreEqual(0, issues.Count, string.Join("; ", issues.Select(x => x.Message)));
    }

    [TestMethod]
    public void LabelCoach_ParsesInitialAndSurname()
    {
        Assert.IsTrue(LinkChecker.LabelNamesCoach("DET - D.Campbell", "Dan Campbell"));
        Assert.IsTrue(LinkChecker.LabelNamesCoach("BAL - J. Harbaugh", "Jim Harbaugh"));
        Assert.IsTrue(LinkChecker.LabelNamesCoach("PIT - M.Tomlin", "Mike Tomlin Jr."));
        Assert.IsFalse(LinkChecker.LabelNamesCoach("MIA - M.McDaniel", "Dan Campbell"));
        Assert.IsFalse(LinkChecker.LabelNamesCoach("West Coast", "Dan Campbell"));
        Assert.IsFalse(LinkChecker.LabelNamesCoach("DET - K.Campbell", "Dan Campbell"));
        Assert.IsTrue(LinkChecker.LabelNamesCoach("LAC - Jim Harbaugh", "Jim Harbaugh"), "full first name in label");
        Assert.IsFalse(LinkChecker.LabelNamesCoach("BAL - John Harbaugh", "Jim Harbaugh"));
        Assert.IsTrue(LinkChecker.LabelNamesCoach("DAL - B.Schottenheime", "B.Schottenheimer"), "truncated label, initial-only coach name");
        Assert.IsTrue(LinkChecker.LabelNamesCoach("DAL - B.Schottenheime", "Brian Schottenheimer"));
        Assert.IsFalse(LinkChecker.LabelNamesCoach("DAL - B.Sch", "Brian Schottenheimer"), "too short to trust a prefix");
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
    public void NoCatalog_SingleWarning_HeadCoachRulesStillRun_PlaybookNamesNotJudged()
    {
        var issues = LinkChecker.Check(Teams, [new(7, 1, "X", 0, 29), new(8, 1, "Z", 0, 0)], null, null);
        Assert.AreEqual(1, issues.Count(x => x.Kind == "catalog-unavailable"));
        Assert.IsTrue(issues.Any(x => x.Kind == "two-head-coaches"), "team rules still run");
        Assert.IsTrue(issues.Any(x => x.Kind == "no-head-coach"));
        Assert.IsFalse(issues.Any(x => x.Kind.StartsWith("coach-")), "without names, coach/playbook pairing isn't judged");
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
