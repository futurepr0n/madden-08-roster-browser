using Madden08.Server.Services.Playbook;

namespace Madden08.Server.Services.ModKit;

/// <summary>A team's head coach (COCH row with COPS 0): offense playbook = CPID, defense = CDID.</summary>
public record HeadCoach(int Record, int TeamId, string Name, int OffenseId, int DefenseId);

/// <summary>
/// A team, its own playbook ids (the playbook labelled with the team: PLAB BGID = TGID - 1 on PC data, all 32 teams)
/// and the team's fallback fields TEAM.TOPB / TEAM.TDPB (-1 if unknown). Rosters such as JINX rewrite the fields,
/// so they aren't a reliable "own" reference.
/// </summary>
public record TeamLink(int TeamId, string Abbrev, int OwnOffenseId, int OwnDefenseId, int FieldOffenseId = -1, int FieldDefenseId = -1);

/// <summary>Set a playbook id: on a coach (Target "coach", Record = COCH row) or a team (Target "team", Record = TGID).</summary>
public record LinkFix(int CoachRecord, string Side, int Value, string Target = "coach");

public record LinkIssue(string Id, string Severity, string Kind, int TeamId, string Message, LinkFix? Fix);

/// <summary>
/// Checks the links the game follows to pick a team's playbooks: team → head coach → CPID/CDID → PLAB playbook →
/// GAMEDATA entry. Pure: callers gather the inputs (LinkInputs) and apply fixes.
/// </summary>
public static class LinkChecker
{
    public static List<LinkIssue> Check(IReadOnlyList<TeamLink> teams, IReadOnlyList<HeadCoach> coaches,
                                        IReadOnlyList<CatalogEntry>? catalog, ISet<int>? validGameDataEntries)
    {
        var issues = new List<LinkIssue>();
        if (catalog == null)
            issues.Add(new("catalog-unavailable", "warning", "catalog-unavailable", 0,
                "Playbook names aren't available (no DB_TEMPLATES.dat in this workspace), so playbook existence isn't checked.", null));

        string Name(bool offense, int id) =>
            catalog?.FirstOrDefault(c => c.IsOffense == offense && c.Bgid == id)?.Name ?? $"playbook {id}";

        foreach (var team in teams)
        {
            foreach (var (side, field, own) in new[] { ("offense", team.FieldOffenseId, team.OwnOffenseId), ("defense", team.FieldDefenseId, team.OwnDefenseId) })
                if (field >= 0 && own >= 0 && field != own)
                    issues.Add(new($"team-fields-other:{team.TeamId}:{side}", "warning", "team-fields-other", team.TeamId,
                        $"{team.Abbrev}'s own {side} playbook setting points at \"{Name(side == "offense", field)}\" instead of \"{Name(side == "offense", own)}\" (used when the team has no head coach).",
                        new LinkFix(team.TeamId, side, own, "team")));

            var hcs = coaches.Where(c => c.TeamId == team.TeamId).ToList();
            if (hcs.Count == 0)
            {
                issues.Add(new($"no-head-coach:{team.TeamId}", "warning", "no-head-coach", team.TeamId,
                    $"{team.Abbrev} has no head coach; the game falls back to the team's own playbooks.", null));
                continue;
            }
            if (hcs.Count > 1)
            {
                issues.Add(new($"two-head-coaches:{team.TeamId}", "warning", "two-head-coaches", team.TeamId,
                    $"{team.Abbrev} has {hcs.Count} head coaches ({string.Join(", ", hcs.Select(c => c.Name))}); the game uses only one. Fix it in the coach editor.", null));
                continue;
            }
            var hc = hcs[0];
            foreach (var (offense, side, id, own) in new[] { (true, "offense", hc.OffenseId, team.OwnOffenseId), (false, "defense", hc.DefenseId, team.OwnDefenseId) })
            {
                if (catalog != null && !catalog.Any(c => c.IsOffense == offense && c.Bgid == id))
                {
                    issues.Add(new($"playbook-missing:{team.TeamId}:{side}", "error", "playbook-missing", team.TeamId,
                        $"{team.Abbrev} head coach {hc.Name}: {side} playbook id {id} doesn't exist.",
                        own >= 0 ? new LinkFix(hc.Record, side, own) : null));
                    continue;
                }
                if (catalog != null && validGameDataEntries != null)
                {
                    int entry = PlaybookCatalog.EntryFor(id, offense);
                    if (!validGameDataEntries.Contains(entry))
                        issues.Add(new($"playbook-entry-invalid:{team.TeamId}:{side}", "error", "playbook-entry-invalid", team.TeamId,
                            $"{team.Abbrev} {side} playbook \"{Name(offense, id)}\" (GAMEDATA entry {entry}) isn't a valid playbook in GAMEDATA.dat.", null));
                }
                if (own >= 0 && id != own)
                    issues.Add(new($"coach-other-team:{team.TeamId}:{side}", "warning", "coach-other-team", team.TeamId,
                        $"{team.Abbrev} head coach {hc.Name} uses the {side} playbook \"{Name(offense, id)}\" instead of the team's own \"{Name(offense, own)}\".",
                        new LinkFix(hc.Record, side, own)));
            }
        }
        return issues;
    }
}
