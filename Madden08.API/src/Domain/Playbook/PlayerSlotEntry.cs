using Madden08.API.Domain.Common;

namespace Madden08.API.Domain.Playbook;

/// <summary>
/// Represents a player slot entry from the PTES (Position Setup) table.
/// Links a player slot position to a formation.
/// </summary>
/// <param name="Record">The record index in the PTES table</param>
/// <param name="FormationId">ID of the formation this slot belongs to</param>
/// <param name="SlotIndex">Slot index within the formation (0-10)</param>
/// <param name="XPosition">X field coordinate</param>
/// <param name="YPosition">Y field coordinate</param>
/// <param name="PositionId">Position type identifier</param>
/// <param name="SlotType">Slot type/category</param>
public record PlayerSlotEntry(
    int Record,
    int FormationId,
    int SlotIndex,
    short XPosition,
    short YPosition,
    byte PositionId,
    byte SlotType) : IDomainRecord
{
    /// <summary>
    /// Convert to a PlayerSlot struct (without formation reference)
    /// </summary>
    public PlayerSlot ToSlot() => new(
        Index: SlotIndex,
        XPosition: XPosition,
        YPosition: YPosition,
        PositionId: PositionId,
        SlotType: SlotType);
}
