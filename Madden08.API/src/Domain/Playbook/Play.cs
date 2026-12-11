using Madden08.API.Domain.Common;

namespace Madden08.API.Domain.Playbook;

/// <summary>
/// Play type categories
/// </summary>
public enum PlayType
{
    /// <summary>Run play</summary>
    Run = 1,
    /// <summary>Pass play</summary>
    Pass = 2
}

/// <summary>
/// Represents a play from the PLYL table.
/// Each play is associated with a formation and contains routes for each slot.
/// </summary>
/// <param name="Record">The record index in the PLYL table</param>
/// <param name="PlayId">Unique play ID (max 0xFFF / 4095)</param>
/// <param name="Name">Play display name</param>
/// <param name="Type">Play type (Run or Pass)</param>
/// <param name="FormationId">ID of the formation this play belongs to</param>
/// <param name="SetupId">Play setup ID (PBST)</param>
/// <param name="Routes">Routes for each player slot</param>
public record Play(
    int Record,
    int PlayId,
    string Name,
    PlayType Type,
    int FormationId,
    int SetupId,
    IReadOnlyList<Route> Routes) : IDomainRecord
{
    /// <summary>
    /// Maximum play ID value (12 bits)
    /// </summary>
    public const int MaxPlayId = 0xFFF;

    /// <summary>
    /// Returns true if this is a pass play
    /// </summary>
    public bool IsPassPlay => Type == PlayType.Pass;

    /// <summary>
    /// Returns true if this is a run play
    /// </summary>
    public bool IsRunPlay => Type == PlayType.Run;

    /// <summary>
    /// Get the route for a specific slot
    /// </summary>
    public Route? GetRouteForSlot(int slotIndex) =>
        Routes.FirstOrDefault(r => r.SlotIndex == slotIndex);

    /// <summary>
    /// Create a new play with updated name
    /// </summary>
    public Play WithName(string name) => this with { Name = name };

    /// <summary>
    /// Create a new play with updated routes
    /// </summary>
    public Play WithRoutes(IReadOnlyList<Route> routes) => this with { Routes = routes };

    /// <summary>
    /// Determine play type from PLYT field value
    /// </summary>
    public static PlayType DeterminePlayType(int plytValue)
    {
        // Pass play values: 0x00-0x07, 0x0B-0x14, 0x21-0x22, 0x23-0x24, 0x26, 0x29-0x2A
        return plytValue switch
        {
            >= 0x00 and <= 0x07 => PlayType.Pass,
            >= 0x0B and <= 0x14 => PlayType.Pass,
            0x21 or 0x22 => PlayType.Pass,
            0x23 or 0x24 => PlayType.Pass,
            0x26 => PlayType.Pass,
            0x29 or 0x2A => PlayType.Pass,
            _ => PlayType.Run
        };
    }
}
