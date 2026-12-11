namespace Madden08.Server.Services.Playbook;

/// <summary>
/// Converts a formation drag in diagram units (SETP artx/arty) into the game's other position sets.
///
/// The game keeps three position sets (docs/analysis/formation-position-loading.md):
/// SETP artx/arty (play-call diagram), SETP fmtx/fmty (used during edit sessions) and
/// SETG x___/y___ (on-field, float yards from the ball, one row per formation variant).
/// Factors are least-squares fits over EA's Bears offensive playbooks.
/// </summary>
public static class FormationShift
{
    public const float YardsPerArtX = 0.185f;
    public const float YardsPerArtY = -0.22f;
    public const float FmtPerArtX = 2.2f;
    public const float FmtPerArtY = 2.3f;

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
