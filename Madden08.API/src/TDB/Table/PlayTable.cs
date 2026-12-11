using Madden08.API.Domain.Playbook;

namespace Madden08.API.TDB.Table;

/// <summary>
/// TDB table reader/writer for PLYL (Play Layout) table.
/// </summary>
internal class PlayTable : ITable<Play>
{
    // Table name (fourcc: PLYL = 0x4C594C50)
    private const string TABLE = "PLYL";

    // Field names
    private const string PLAY_ID = "PLYL";    // Unique play ID
    private const string NAME = "name";        // Play display name
    private const string PLAY_TYPE = "PLYT";  // Play type value
    private const string FORMATION = "form";   // Formation type
    private const string SETUP_ID = "PBST";   // Play setup ID reference

    public string Name => TABLE;

    public Play Load(TableRecord record)
    {
        var playId = record.GetInt(PLAY_ID);
        var name = record.TryGetString(NAME) ?? $"Play_{playId}";
        var plytValue = record.TryGetInt(PLAY_TYPE);
        var formationId = record.TryGetInt(FORMATION);
        var setupId = record.TryGetInt(SETUP_ID);

        return new Play(
            Record: record.Record,
            PlayId: playId,
            Name: name,
            Type: Play.DeterminePlayType(plytValue),
            FormationId: formationId,
            SetupId: setupId,
            Routes: Array.Empty<Route>()  // Routes loaded separately
        );
    }

    public void Save(Play item, TableRecord record)
    {
        record.SetInt(PLAY_ID, item.PlayId);
        record.SetString(NAME, item.Name);
        // Note: PLYT is derived from Type, but we need the original value
        record.SetInt(FORMATION, item.FormationId);
        record.SetInt(SETUP_ID, item.SetupId);
    }
}
