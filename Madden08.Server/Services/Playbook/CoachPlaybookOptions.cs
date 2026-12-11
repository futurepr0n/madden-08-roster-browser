namespace Madden08.Server.Services.Playbook;

/// <summary>Coach editor dropdown options: in-game playbook name → playbook id (COCH CPID/CDID).</summary>
public static class CoachPlaybookOptions
{
    public static (Dictionary<string, int> Offense, Dictionary<string, int> Defense) FromCatalog(IEnumerable<CatalogEntry> catalog)
    {
        Dictionary<string, int> Side(bool offense)
        {
            var map = new Dictionary<string, int>();
            var entries = catalog.Where(c => c.IsOffense == offense).ToList();
            foreach (var c in entries)
            {
                var label = entries.Count(o => o.Name == c.Name) > 1 ? $"{c.Name} (#{c.Bgid})" : c.Name;
                map[label] = c.Bgid;
            }
            return map;
        }
        return (Side(true), Side(false));
    }
}
