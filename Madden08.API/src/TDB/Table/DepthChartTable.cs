using Madden08.API.Domain;

namespace Madden08.API.TDB.Table;

/// <summary>
/// Reads and writes DCHT (Depth Chart) table entries.
/// </summary>
internal class DepthChartTable : ITable<DepthChartEntry>
{
    private const string TABLE = "DCHT";

    // Field names in the DCHT table
    private const string TEAM_ID = "TGID";      // Team ID
    private const string PLAYER_ID = "PGID";    // Player ID
    private const string POSITION = "PPOS";     // Position slot (0-20)
    private const string DEPTH = "DDEP";        // Depth at position (0 = starter)

    public string Name => TABLE;

    public DepthChartEntry Load(TableRecord record)
    {
        return new DepthChartEntry(
            Record: record.Record,
            TeamId: record.TryGetInt(TEAM_ID),
            PlayerId: record.TryGetInt(PLAYER_ID),
            Position: record.TryGetInt(POSITION),
            Depth: record.TryGetInt(DEPTH)
        );
    }

    public void Save(DepthChartEntry item, TableRecord record)
    {
        record.SetInt(TEAM_ID, item.TeamId);
        record.SetInt(PLAYER_ID, item.PlayerId);
        record.SetInt(POSITION, item.Position);
        record.SetInt(DEPTH, item.Depth);
    }
}
