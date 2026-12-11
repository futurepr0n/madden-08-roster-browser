using Madden08.API;
using Madden08.API.IO;

namespace Madden08.Server.Services.Playbook;

/// <summary>One playbook as the game lists it.</summary>
public record CatalogEntry(string Name, bool IsOffense, int Bgid, int EntryIndex, List<string> HeadCoaches);

/// <summary>
/// The game's playbook list and who uses each playbook.
///
/// - Names: DB_TEMPLATES.dat TERF entry 11, table PLAB {BGID, BORD, BOFF, BNAM} — the names shown in game
///   (e.g. "CHI - B.Johnson"). GAMEDATA entry = BGID for defense, BGID + 40 for offense (BOFF = 1).
/// - Usage: in games a team runs its head coach's playbook: COCH where TGID = team and COPS = 0, field CPID
///   (offense) / CDID (defense), as the game's PlaySelect_GetFormationIndex (GC 0x8040A4A8) queries it.
///   Coaches come from a roster file if given, else DB_TEMPLATES entry 5 (the built-in roster).
/// </summary>
/// <summary>
/// Serializes tdbaccess.dll use from the playbook code paths added for the in-game pipeline
/// (the dll isn't thread-safe; see the repo CLAUDE.md).
/// </summary>
public static class TdbGate
{
    public static readonly object Lock = new();
}

public static class PlaybookCatalog
{
    static readonly object CacheLock = new();
    static (string Path, DateTime Stamp, string? Roster, List<CatalogEntry>? Value)? _cache;

    /// <summary>Load, reusing the previous result while DB_TEMPLATES (and the roster) are unchanged.</summary>
    public static List<CatalogEntry>? LoadCached(string dbTemplatesPath, string? rosterPath = null)
    {
        if (!File.Exists(dbTemplatesPath)) return null;
        var stamp = File.GetLastWriteTimeUtc(dbTemplatesPath);
        if (rosterPath != null && File.Exists(rosterPath)) stamp = stamp.AddTicks(File.GetLastWriteTimeUtc(rosterPath).Ticks % TimeSpan.TicksPerDay);
        lock (CacheLock)
        {
            if (_cache is { } c && c.Path == dbTemplatesPath && c.Stamp == stamp && c.Roster == rosterPath)
                return c.Value;
            var value = Load(dbTemplatesPath, rosterPath);
            _cache = (dbTemplatesPath, stamp, rosterPath, value);
            return value;
        }
    }

    public const int OffenseEntryOffset = 40;

    public static int EntryFor(int bgid, bool offense) => offense ? bgid + OffenseEntryOffset : bgid;

    /// <summary>Returns null if DB_TEMPLATES can't be read (missing file, no PLAB).</summary>
    public static List<CatalogEntry>? Load(string dbTemplatesPath, string? rosterPath = null)
    {
        if (!File.Exists(dbTemplatesPath)) return null;
        try
        {
            var entries = TerfReader.Read(dbTemplatesPath);
            if (entries.Count <= 11) return null;
            var plab = ReadTable(entries[11].Data, "PLAB");
            if (plab == null || plab.Count == 0) return null;

            List<Dictionary<string, object>>? coch, team;
            if (rosterPath != null && File.Exists(rosterPath))
            {
                var bytes = File.ReadAllBytes(rosterPath);
                coch = ReadTable(bytes, "COCH"); team = ReadTable(bytes, "TEAM");
            }
            else
            {
                coch = entries.Count > 5 ? ReadTable(entries[5].Data, "COCH") : null;
                team = entries.Count > 5 ? ReadTable(entries[5].Data, "TEAM") : null;
            }

            var abbrev = (team ?? []).Where(t => t.ContainsKey("TGID"))
                .GroupBy(t => Convert.ToInt32(t["TGID"]))
                .ToDictionary(g => g.Key, g => g.First().GetValueOrDefault("TSNA")?.ToString() ?? "");
            var offenseUsers = new Dictionary<int, List<string>>();
            var defenseUsers = new Dictionary<int, List<string>>();
            foreach (var c in coch ?? [])
            {
                if (Convert.ToInt32(c.GetValueOrDefault("COPS", -1)) != 0) continue;           // head coaches only
                int tgid = Convert.ToInt32(c.GetValueOrDefault("TGID", 0));
                if (tgid < 1 || tgid > 32) continue;                                             // real teams
                var label = $"{c.GetValueOrDefault("CLNA")} ({abbrev.GetValueOrDefault(tgid, "TGID " + tgid)})";
                Add(offenseUsers, Convert.ToInt32(c.GetValueOrDefault("CPID", -1)), label);
                Add(defenseUsers, Convert.ToInt32(c.GetValueOrDefault("CDID", -1)), label);
            }

            return plab
                .OrderBy(p => Convert.ToInt32(p["BOFF"])).ThenBy(p => Convert.ToInt32(p["BORD"]))
                .Select(p =>
                {
                    bool off = Convert.ToInt32(p["BOFF"]) == 1;
                    int bgid = Convert.ToInt32(p["BGID"]);
                    var users = (off ? offenseUsers : defenseUsers).GetValueOrDefault(bgid, []);
                    return new CatalogEntry(p["BNAM"]?.ToString() ?? $"Playbook {bgid}", off, bgid, EntryFor(bgid, off), users);
                })
                .ToList();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PlaybookCatalog] could not read {dbTemplatesPath}: {ex.Message}");
            return null;
        }
    }

    static void Add(Dictionary<int, List<string>> map, int id, string who)
    {
        if (id < 0) return;
        if (!map.TryGetValue(id, out var l)) map[id] = l = [];
        l.Add(who);
    }

    static List<Dictionary<string, object>>? ReadTable(byte[] tdb, string table)
    {
        if (tdb.Length < 2 || tdb[0] != 'D' || tdb[1] != 'B') return null;
        var tmp = Path.Combine(Path.GetTempPath(), $"catalog_{Guid.NewGuid():N}.db");
        File.WriteAllBytes(tmp, tdb);
        try
        {
            lock (TdbGate.Lock)
            {
                using var api = MaddenAPI.Open(tmp);
                try { return api.GetTableRecords(table); } catch { return null; }
            }
        }
        finally { try { File.Delete(tmp); } catch { } }
    }
}
