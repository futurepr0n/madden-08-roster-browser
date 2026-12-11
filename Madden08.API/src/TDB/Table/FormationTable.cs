using Madden08.API.Domain.Playbook;

namespace Madden08.API.TDB.Table;

/// <summary>
/// TDB table reader/writer for PBFM (Playbook Formation) table.
/// </summary>
internal class FormationTable : ITable<Formation>
{
    // Table name (fourcc: PBFM = 0x4D464250)
    private const string TABLE = "PBFM";

    // Field names
    private const string FORMATION_ID = "PBFM";  // Unique formation ID
    private const string NAME = "name";           // Formation display name
    private const string DISPLAY_ORDER = "_dro"; // Display order index
    private const string PLAY_TYPE_FLAG = "PYTF"; // Play type flag

    public string Name => TABLE;

    public Formation Load(TableRecord record)
    {
        var formationId = record.GetInt(FORMATION_ID);
        var name = record.TryGetString(NAME) ?? $"Formation_{formationId}";
        var displayOrder = record.TryGetInt(DISPLAY_ORDER);
        var playTypeFlag = record.TryGetInt(PLAY_TYPE_FLAG);

        // Note: Player slots are loaded separately from PTES table
        // This is just the formation header
        return new Formation(
            Record: record.Record,
            FormationId: formationId,
            Name: name,
            DisplayOrder: displayOrder,
            PlayTypeFlag: playTypeFlag,
            Slots: Array.Empty<PlayerSlot>()
        );
    }

    public void Save(Formation item, TableRecord record)
    {
        record.SetInt(FORMATION_ID, item.FormationId);
        record.SetString(NAME, item.Name);
        record.SetInt(DISPLAY_ORDER, item.DisplayOrder);
        record.SetInt(PLAY_TYPE_FLAG, item.PlayTypeFlag);
    }
}
