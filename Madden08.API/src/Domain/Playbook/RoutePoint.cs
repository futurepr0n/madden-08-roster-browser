namespace Madden08.API.Domain.Playbook;

/// <summary>
/// Represents a single route point in the 4-byte packed format.
///
/// Format:
/// - Byte 0: Command (RouteCommand enum, high bit 0x80 = terminator)
/// - Byte 1: X offset (signed, scaled)
/// - Byte 2: Flags/direction bits
/// - Byte 3: Y offset (signed, scaled/clamped)
/// </summary>
/// <param name="Command">The route command type</param>
/// <param name="XOffset">X position offset (scaled)</param>
/// <param name="Flags">Direction/flags byte</param>
/// <param name="YOffset">Y position offset (scaled)</param>
public readonly record struct RoutePoint(
    RouteCommand Command,
    sbyte XOffset,
    byte Flags,
    sbyte YOffset)
{
    /// <summary>
    /// Returns true if this is a terminating point (high bit set)
    /// </summary>
    public bool IsTerminator => ((byte)Command & 0x80) != 0;

    /// <summary>
    /// Gets the command without the terminator bit
    /// </summary>
    public byte CommandValue => (byte)((byte)Command & 0x7F);

    /// <summary>
    /// Pack this route point into 4 bytes
    /// </summary>
    public byte[] Pack()
    {
        return [(byte)Command, (byte)XOffset, Flags, (byte)YOffset];
    }

    /// <summary>
    /// Pack this route point into a 32-bit integer (big-endian for TDB storage)
    /// </summary>
    public uint PackToUInt32()
    {
        return ((uint)(byte)Command << 24) |
               ((uint)(byte)XOffset << 16) |
               ((uint)Flags << 8) |
               (uint)(byte)YOffset;
    }

    /// <summary>
    /// Unpack a route point from 4 bytes
    /// </summary>
    public static RoutePoint Unpack(byte[] data, int offset = 0)
    {
        return new RoutePoint(
            Command: (RouteCommand)data[offset],
            XOffset: (sbyte)data[offset + 1],
            Flags: data[offset + 2],
            YOffset: (sbyte)data[offset + 3]
        );
    }

    /// <summary>
    /// Unpack a route point from a 32-bit integer (big-endian)
    /// </summary>
    public static RoutePoint UnpackFromUInt32(uint packed)
    {
        return new RoutePoint(
            Command: (RouteCommand)(byte)(packed >> 24),
            XOffset: (sbyte)(byte)(packed >> 16),
            Flags: (byte)(packed >> 8),
            YOffset: (sbyte)(byte)packed
        );
    }

    /// <summary>
    /// Create a terminating route point
    /// </summary>
    public static RoutePoint CreateTerminator() =>
        new(RouteCommand.Terminate, 0, 0, 0);

    /// <summary>
    /// Create a blocking assignment point
    /// </summary>
    public static RoutePoint CreateBlock() =>
        new(RouteCommand.Block, 0, 0, 0);
}
