namespace Madden08.Server.Services.Playbook;

/// <summary>
/// Converts a formation drag in diagram units (SETP artx/arty) into the game's other position sets.
///
/// The game keeps three position sets (docs/analysis/formation-position-loading.md):
/// SETP artx/arty (play-call diagram), SETP fmtx/fmty (used during edit sessions) and
/// SETG x___/y___ (on-field, float yards from the ball, one row per formation variant).
/// Scales are the game's own (Playbook_YardsToArtCoords 0x803121C8: art = x*0.03125*180 + 90,
/// art_y = -y*0.04878*110 + 55/90). fmtx/fmty come from FmFromYards. ShiftFmt is only a fallback for
/// slots without SETG rows.
/// </summary>
public static class FormationShift
{
    public const float YardsPerArtX = 1f / (0.03125f * 180f);          // 1/5.625
    public const float YardsPerArtY = -1f / (0.04878049f * 110f);      // -1/5.366 (art y grows backwards)
    public const float FmtPerArtX = 2.2f;
    public const float FmtPerArtY = 2.3f;

    /// <summary>
    /// SETP fmtx/fmty from SETG yards, exactly as the game computes them
    /// (Playbook_CalcFmCoordsOffense 0x8044BAA8 / Playbook_CalcFmCoordsDefense 0x8044BC2C), without the
    /// game's overlap-nudging pass. Written by the game as unsigned ints (truncation).
    /// </summary>
    public static (int fmtx, int fmty) FmFromYards(float x, float y, bool offense)
    {
        float fx, fy;
        if (offense)
        {
            fx = x * (2f / 3f) * 15f + 180f;
            fy = Math.Min(y + 0.6f, 0f) * -12f + 12f;
            return ((int)Math.Clamp(fx, 8f, 352f), (int)Math.Clamp(fy, 16f, 94f));
        }
        fx = x * (2f / 3f) * 17f + 180f;
        fy = (y - 1.625f) * -9f + 95f;
        return ((int)Math.Clamp(fx, 0f, 360f), (int)Math.Clamp(fy, 16f, 110f));
    }

    public static int ShiftFmt(int value, int deltaArt, float factor) =>
        Math.Max(0, value + (int)Math.Round(factor * deltaArt, MidpointRounding.AwayFromZero));

    /// <summary>
    /// Shifts SETG float fields (passed and returned as IEEE-754 bit patterns).
    /// fx/fy move only when they were identical to x/y, because their meaning isn't known yet.
    /// </summary>
    public static (int x, int y, int fx, int fy) ShiftSetg(int xBits, int yBits, int fxBits, int fyBits, int dArtX, int dArtY)
    {
        float dx = YardsPerArtX * dArtX, dy = YardsPerArtY * dArtY;
        int nx = Add(xBits, dx), ny = Add(yBits, dy);
        bool linked = fxBits == xBits && fyBits == yBits;
        return (nx, ny, linked ? nx : fxBits, linked ? ny : fyBits);
    }

    private static int Add(int bits, float delta) =>
        BitConverter.SingleToInt32Bits(BitConverter.Int32BitsToSingle(bits) + delta);
}
