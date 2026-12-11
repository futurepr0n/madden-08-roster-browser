using Madden08.API.Domain.Common;

namespace Madden08.API.Domain.Playbook;

/// <summary>
/// Represents a playbook formation from the PBFM table.
/// Each formation defines player positions on the field.
/// </summary>
/// <param name="Record">The record index in the PBFM table</param>
/// <param name="FormationId">Unique formation ID (max 0x3FF / 1023)</param>
/// <param name="Name">Formation display name</param>
/// <param name="DisplayOrder">Display order index</param>
/// <param name="PlayTypeFlag">Play type flag (1=offense normal, 11=offense special)</param>
/// <param name="Slots">The 11 player slots in this formation</param>
public record Formation(
    int Record,
    int FormationId,
    string Name,
    int DisplayOrder,
    int PlayTypeFlag,
    IReadOnlyList<PlayerSlot> Slots) : IDomainRecord
{
    /// <summary>
    /// Maximum formation ID value (10 bits)
    /// </summary>
    public const int MaxFormationId = 0x3FF;

    /// <summary>
    /// Number of player slots per formation
    /// </summary>
    public const int SlotCount = 11;

    /// <summary>
    /// Returns true if this is an offensive formation
    /// </summary>
    public bool IsOffensive => PlayTypeFlag == 1 || PlayTypeFlag == 11;

    /// <summary>
    /// Returns true if this is a special teams formation
    /// </summary>
    public bool IsSpecialTeams => PlayTypeFlag == 11;

    /// <summary>
    /// Create a new formation with updated name
    /// </summary>
    public Formation WithName(string name) => this with { Name = name };

    /// <summary>
    /// Create a new formation with updated slots
    /// </summary>
    public Formation WithSlots(IReadOnlyList<PlayerSlot> slots) => this with { Slots = slots };
}
