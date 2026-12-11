using Madden08.API;
using Madden08.Server.Services.Playbook;

namespace Madden08.Server.Services.ModKit;

/// <summary>Identity field per TDB table (verified against the roster schema; COCH's id is CCID).</summary>
public static class TableKeys
{
    public static string? For(string table) => table.ToUpperInvariant() switch
    {
        "PLAY" => "PGID",
        "TEAM" => "TGID",
        "CITY" => "CYID",
        "STAD" => "SGID",
        "COCH" => "CCID",
        "DRAF" => "DPID",
        "PLYL" => "PLYL",
        "ARTL" => "ARTL",
        _ => null
    };

    /// <summary>Key used for tables without an identity field: the record index (only when both sides have the same count).</summary>
    public const string IndexKey = "#index";
}

/// <summary>One field of one record: Key identifies the record ({identity field: value} or {"#index": i}).</summary>
public record FieldChange(string Table, Dictionary<string, object> Key, string Field, object? Old, object? New);

public record DiffResult(List<FieldChange> Changes, List<string> Warnings);

public record ApplyResult(int Applied, int AlreadyApplied, List<FieldChange> Conflicts, List<FieldChange> Missing);

/// <summary>Record-level differences between two TDB files (rosters, franchises, playbooks) and applying them.</summary>
public static class TdbDiff
{
    static string V(object? o) => o switch
    {
        null => "",
        IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => o.ToString() ?? ""
    };

    /// <summary>
    /// Compares temp copies: tdbaccess shares one handle per file, so opening a file the editor already has open
    /// and closing it would close the editor's handle too.
    /// </summary>
    public static DiffResult Diff(string baseTdb, string editedTdb)
    {
        var ta = Path.Combine(Path.GetTempPath(), $"diffa_{Guid.NewGuid():N}{Path.GetExtension(baseTdb)}");
        var tb = Path.Combine(Path.GetTempPath(), $"diffb_{Guid.NewGuid():N}{Path.GetExtension(editedTdb)}");
        File.Copy(baseTdb, ta); File.Copy(editedTdb, tb);
        try { return DiffFiles(ta, tb); }
        finally { File.Delete(ta); File.Delete(tb); }
    }

    static DiffResult DiffFiles(string baseTdb, string editedTdb)
    {
        lock (TdbGate.Lock)
        {
            using var a = MaddenAPI.Open(baseTdb);
            using var b = MaddenAPI.Open(editedTdb);
            var changes = new List<FieldChange>();
            var warnings = new List<string>();
            var bTables = b.GetTables().Select(t => t.Name).ToHashSet();
            foreach (var table in a.GetTables().Select(t => t.Name).Where(bTables.Contains))
            {
                var ra = a.GetTableRecords(table);
                var rb = b.GetTableRecords(table);
                var key = TableKeys.For(table);
                IEnumerable<(Dictionary<string, object> Key, Dictionary<string, object> A, Dictionary<string, object> B)> pairs;
                if (key != null && ra.Count > 0 && ra[0].ContainsKey(key))
                {
                    var mapB = rb.GroupBy(r => V(r.GetValueOrDefault(key))).ToDictionary(g => g.Key, g => g.First());
                    pairs = ra.Where(r => mapB.ContainsKey(V(r.GetValueOrDefault(key))))
                              .Select(r => (new Dictionary<string, object> { [key] = r[key] }, r, mapB[V(r[key])]));
                    int added = rb.Count(r => !ra.Any(x => V(x.GetValueOrDefault(key)) == V(r.GetValueOrDefault(key))));
                    if (added > 0) warnings.Add($"{table}: {added} record(s) exist only in the edited file and aren't carried (updates only).");
                }
                else if (ra.Count == rb.Count)
                    pairs = Enumerable.Range(0, ra.Count).Select(i => (new Dictionary<string, object> { [TableKeys.IndexKey] = i }, ra[i], rb[i]));
                else
                {
                    warnings.Add($"{table}: record counts differ ({ra.Count} vs {rb.Count}) and it has no id field; skipped.");
                    continue;
                }
                foreach (var (k, x, y) in pairs)
                    foreach (var f in x.Keys)
                        if (y.TryGetValue(f, out var nv) && V(x[f]) != V(nv) && V(nv) != "ERROR")
                            changes.Add(new FieldChange(table, k, f, x[f], nv));
            }
            return new DiffResult(changes, warnings);
        }
    }

    /// <summary>
    /// Applies changes to an open TDB. A field already at the new value counts as AlreadyApplied; one at the old value
    /// is updated; anything else is a conflict, overwritten only when overwriteConflict says so. Unknown records go to Missing.
    /// Caller saves (CompactAndSave) if it wants the result kept.
    /// </summary>
    public static ApplyResult Apply(MaddenAPI api, IEnumerable<FieldChange> changes, Func<FieldChange, bool> overwriteConflict)
    {
        int applied = 0, already = 0;
        var conflicts = new List<FieldChange>();
        var missing = new List<FieldChange>();
        var tables = new Dictionary<string, List<Dictionary<string, object>>>();
        var schemas = new Dictionary<string, Dictionary<string, string>>();
        foreach (var c in changes)
        {
            if (!tables.TryGetValue(c.Table, out var rows))
            {
                try { rows = api.GetTableRecords(c.Table); } catch { rows = []; }
                tables[c.Table] = rows;
                try { schemas[c.Table] = api.GetFieldSchemas(c.Table).ToDictionary(f => f.Name, f => f.FieldType); } catch { schemas[c.Table] = []; }
            }
            var (kf, kv) = c.Key.First();
            int row = kf == TableKeys.IndexKey
                ? (Convert.ToInt32(V(kv)) is var i && i >= 0 && i < rows.Count ? i : -1)
                : rows.FindIndex(r => V(r.GetValueOrDefault(kf)) == V(kv));
            if (row < 0 || !rows[row].ContainsKey(c.Field)) { missing.Add(c); continue; }

            var current = V(rows[row][c.Field]);
            if (current == V(c.New)) { already++; continue; }
            if (current != V(c.Old) && !overwriteConflict(c)) { conflicts.Add(c); continue; }

            bool isString = schemas[c.Table].GetValueOrDefault(c.Field) == "tdbString";
            bool ok;
            if (isString) ok = api.SetFieldValue(c.Table, c.Field, row, V(c.New));
            else if (long.TryParse(V(c.New), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n)
                     && n is >= int.MinValue and <= uint.MaxValue)
                ok = api.SetFieldValue(c.Table, c.Field, row, unchecked((int)n));   // tdbUInt above int.MaxValue keeps its bits
            else ok = false;                                                        // e.g. a decimal value: no setter, reported as missing
            if (ok) { applied++; rows[row][c.Field] = c.New!; }
            else missing.Add(c);
        }
        return new ApplyResult(applied, already, conflicts, missing);
    }
}
