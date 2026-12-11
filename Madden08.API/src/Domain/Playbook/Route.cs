namespace Madden08.API.Domain.Playbook;

/// <summary>
/// Represents a route for a single player slot.
/// Routes consist of multiple packed route points.
/// </summary>
/// <param name="SlotIndex">The player slot this route is assigned to (0-10)</param>
/// <param name="Points">The route points defining the path</param>
public record Route(
    int SlotIndex,
    IReadOnlyList<RoutePoint> Points)
{
    /// <summary>
    /// Maximum route points per route segment (from terminator search)
    /// </summary>
    public const int MaxPointsPerSegment = 5;

    /// <summary>
    /// Returns true if the route ends with a terminator
    /// </summary>
    public bool HasTerminator => Points.Count > 0 && Points[^1].IsTerminator;

    /// <summary>
    /// Pack all route points to byte array
    /// </summary>
    public byte[] Pack()
    {
        var result = new byte[Points.Count * 4];
        for (int i = 0; i < Points.Count; i++)
        {
            var packed = Points[i].Pack();
            Array.Copy(packed, 0, result, i * 4, 4);
        }
        return result;
    }

    /// <summary>
    /// Unpack route from byte array
    /// </summary>
    public static Route Unpack(int slotIndex, byte[] data)
    {
        var points = new List<RoutePoint>();
        for (int i = 0; i < data.Length; i += 4)
        {
            if (i + 4 > data.Length) break;

            var point = RoutePoint.Unpack(data, i);
            points.Add(point);

            // Stop at terminator
            if (point.IsTerminator) break;
        }
        return new Route(slotIndex, points);
    }

    /// <summary>
    /// Create a simple blocking route
    /// </summary>
    public static Route CreateBlockRoute(int slotIndex) =>
        new(slotIndex, [RoutePoint.CreateBlock(), RoutePoint.CreateTerminator()]);
}
