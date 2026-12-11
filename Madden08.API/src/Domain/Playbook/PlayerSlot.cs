namespace Madden08.API.Domain.Playbook;

/// <summary>
/// Represents a player slot position within a formation.
/// Each formation has 11 player slots.
/// </summary>
/// <param name="Index">Slot index (0-10)</param>
/// <param name="XPosition">X field coordinate</param>
/// <param name="YPosition">Y field coordinate</param>
/// <param name="PositionId">Position type identifier</param>
/// <param name="SlotType">Slot type/category</param>
public readonly record struct PlayerSlot(
    int Index,
    short XPosition,
    short YPosition,
    byte PositionId,
    byte SlotType)
{
    /// <summary>
    /// Offensive slot positions (typical)
    /// </summary>
    public static class OffenseSlots
    {
        public const int QB = 0;
        public const int HB = 1;
        public const int FB = 2;
        public const int WR1 = 3;
        public const int WR2 = 4;
        public const int TE = 5;
        public const int LT = 6;
        public const int LG = 7;
        public const int C = 8;
        public const int RG = 9;
        public const int RT = 10;
    }
}
