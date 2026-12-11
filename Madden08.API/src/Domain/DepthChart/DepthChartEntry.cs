using Madden08.API.Domain.Common;

namespace Madden08.API.Domain;

/// <summary>
/// Represents a single depth chart entry mapping a player to a position depth on a team.
/// </summary>
/// <param name="Record">The record identifier used for matching writes.</param>
/// <param name="TeamId">The team this depth chart entry belongs to.</param>
/// <param name="PlayerId">The player ID.</param>
/// <param name="Position">The position slot index (0-20 for standard positions).</param>
/// <param name="Depth">The depth at this position (0 = starter, 1 = backup, etc.).</param>
public record DepthChartEntry(
    int Record,
    int TeamId,
    int PlayerId,
    int Position,
    int Depth
) : IDomainRecord
{
    /// <summary>
    /// Creates a new depth chart entry with an updated depth value.
    /// </summary>
    public DepthChartEntry WithDepth(int newDepth) => this with { Depth = newDepth };
}
