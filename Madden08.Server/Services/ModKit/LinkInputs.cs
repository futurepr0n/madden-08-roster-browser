using Madden08.API;
using Madden08.API.IO;

namespace Madden08.Server.Services.ModKit;

/// <summary>Gathers LinkChecker inputs from game data.</summary>
public static class LinkInputs
{
    /// <summary>Real teams (TGID 1..32) with their own playbooks, and their head coaches (COCH, COPS 0).</summary>
    public static (List<TeamLink> Teams, List<HeadCoach> Coaches) FromRoster(MaddenAPI api)
    {
        static int I(Dictionary<string, object> r, string f) => Convert.ToInt32(r.GetValueOrDefault(f, -1));
        var teams = api.GetTableRecords("TEAM")
            .Where(t => I(t, "TGID") is >= 1 and <= 32)
            .Select(t => new TeamLink(I(t, "TGID"), t.GetValueOrDefault("TSNA")?.ToString() ?? $"TGID {I(t, "TGID")}",
                                      I(t, "TGID") - 1, I(t, "TGID") - 1,      // the playbook labelled with this team
                                      I(t, "TOPB"), I(t, "TDPB")))
            .OrderBy(t => t.TeamId).ToList();
        var coach = api.GetTableRecords("COCH");
        var coaches = Enumerable.Range(0, coach.Count)
            .Where(i => I(coach[i], "COPS") == 0 && I(coach[i], "TGID") is >= 1 and <= 32)
            .Select(i => new HeadCoach(i, I(coach[i], "TGID"), coach[i].GetValueOrDefault("CLNA")?.ToString() ?? "",
                                       I(coach[i], "CPID"), I(coach[i], "CDID")))
            .ToList();
        return (teams, coaches);
    }

    static readonly object CacheLock = new();
    static (string Path, DateTime Stamp, long Length, ISet<int> Value)? _cache;

    /// <summary>ValidGameDataEntries, reused while the file is unchanged (path + write time + length).</summary>
    public static ISet<int> ValidGameDataEntriesCached(string gamedataPath)
    {
        var fi = new FileInfo(gamedataPath);
        lock (CacheLock)
        {
            if (_cache is { } c && c.Path == gamedataPath && c.Stamp == fi.LastWriteTimeUtc && c.Length == fi.Length) return c.Value;
            var v = ValidGameDataEntries(gamedataPath);
            _cache = (gamedataPath, fi.LastWriteTimeUtc, fi.Length, v);
            return v;
        }
    }

    /// <summary>GAMEDATA.dat entries that hold a playbook database (data starts with "DB").</summary>
    public static ISet<int> ValidGameDataEntries(string gamedataPath)
    {
        var entries = TerfReader.Read(gamedataPath);
        return Enumerable.Range(0, entries.Count)
            .Where(i => entries[i].Data.Length > 2 && entries[i].Data[0] == 'D' && entries[i].Data[1] == 'B')
            .ToHashSet();
    }
}
