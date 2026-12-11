using Madden08.API.Domain.Playbook;

namespace Madden08.API.TDB.Table;

/// <summary>
/// TDB table reader/writer for PTES (Position Setup) table.
/// Contains player slot positions for each formation.
/// </summary>
internal class PlayerSlotTable : ITable<PlayerSlotEntry>
{
    // Table name (fourcc: PTES)
    private const string TABLE = "PTES";

    // Field names
    private const string FORMATION_ID = "PBFM";  // Formation ID reference
    private const string SLOT_INDEX = "pession"; // Slot index (0-10)
    private const string X_POSITION = "PLXX";    // X coordinate
    private const string Y_POSITION = "PLYY";    // Y coordinate
    private const string POSITION_ID = "PESSION";// Position type
    private const string SLOT_TYPE = "PSLT";     // Slot type

    public string Name => TABLE;

    public PlayerSlotEntry Load(TableRecord record)
    {
        var formationId = record.GetInt(FORMATION_ID);
        var slotIndex = record.TryGetInt(SLOT_INDEX);
        var xPos = (short)record.TryGetInt(X_POSITION);
        var yPos = (short)record.TryGetInt(Y_POSITION);
        var positionId = (byte)record.TryGetInt(POSITION_ID);
        var slotType = (byte)record.TryGetInt(SLOT_TYPE);

        return new PlayerSlotEntry(
            Record: record.Record,
            FormationId: formationId,
            SlotIndex: slotIndex,
            XPosition: xPos,
            YPosition: yPos,
            PositionId: positionId,
            SlotType: slotType
        );
    }

    public void Save(PlayerSlotEntry item, TableRecord record)
    {
        record.SetInt(FORMATION_ID, item.FormationId);
        record.SetInt(SLOT_INDEX, item.SlotIndex);
        record.SetInt(X_POSITION, item.XPosition);
        record.SetInt(Y_POSITION, item.YPosition);
        record.SetInt(POSITION_ID, item.PositionId);
        record.SetInt(SLOT_TYPE, item.SlotType);
    }
}
