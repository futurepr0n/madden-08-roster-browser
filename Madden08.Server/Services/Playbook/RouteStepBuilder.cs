namespace Madden08.Server.Services.Playbook;

/// <summary>
/// Converts route diagram points (ARTL) into PSAL execution steps.
///
/// Rules come from the GameCube code trace (docs/analysis/formation-position-loading.md):
/// - ARTL stores points as positions from the player's start; the editor UI works in relative
///   steps (each point measured from the previous one). Build takes the UI's relative steps, which
///   are exactly the PSAL legs; ToAbsolute converts them for the ARTL write.
/// - PSAL angle: 7 bits, 128 units = 360°, 0 = right, 32 = downfield, 64 = left, 96 = back.
/// - PSAL distance: val1 / 8 = world units (byte). ×2.5 per diagram unit is the best fit
///   against EA's own plays.
/// </summary>
public static class RouteStepBuilder
{
    public const double DistancePerArtUnit = 2.5;

    public static int Angle(int dx, int dy)
    {
        double units = 32 - Math.Atan2(dx, -dy) * 64.0 / Math.PI;
        int a = (int)Math.Round(units, MidpointRounding.AwayFromZero);
        return ((a % 128) + 128) % 128;
    }

    public static int Distance(int dx, int dy)
    {
        double len = Math.Sqrt((double)dx * dx + (double)dy * dy);
        int d = (int)Math.Round(len * DistancePerArtUnit, MidpointRounding.AwayFromZero);
        return Math.Clamp(d, 1, 255);
    }

    /// <summary>Madden reads at most this many PSAL steps per player; extra rows are ignored.</summary>
    public const int MaxSteps = 10;

    /// <summary>
    /// Returns the steps to write so the script fits the game's 10-step buffer, or null if it can't.
    /// A trailing terminator (255) that would be the 11th step is dropped: the game ends the
    /// script after 10 steps anyway.
    /// </summary>
    public static List<PsalStep>? FitToGameLimit(int preservedCount, List<PsalStep> steps)
    {
        int total = preservedCount + steps.Count;
        if (total <= MaxSteps) return steps;
        if (total == MaxSteps + 1 && steps.Count > 0 && steps[^1].Code == 255)
            return steps.Take(steps.Count - 1).ToList();
        return null;
    }

    /// <summary>
    /// Converts the UI's relative route steps into ARTL's stored form: positions from the
    /// player's start (running sums).
    /// </summary>
    public static List<RoutePoint> ToAbsolute(IReadOnlyList<RoutePoint> steps)
    {
        var result = new List<RoutePoint>(steps.Count);
        int x = 0, y = 0;
        foreach (var p in steps)
        {
            x += p.XOffset; y += p.YOffset;
            result.Add(p with { XOffset = x, YOffset = y });
        }
        return result;
    }

    /// <summary>
    /// ARTL column ranges as the game writes them (TDB_WriteARTLPoints 0x8044AE94): ax/au signed 16-bit,
    /// ay/av/at signed bytes. Returns a message for the first point out of range, or null.
    /// </summary>
    public static string? ArtlRangeError(IReadOnlyList<RoutePoint> absolutePoints)
    {
        for (int i = 0; i < absolutePoints.Count; i++)
        {
            var p = absolutePoints[i];
            if (p.XOffset is < short.MinValue or > short.MaxValue || p.ControlU is < short.MinValue or > short.MaxValue)
                return $"point {i + 1} is too far sideways for the game (X must stay within {short.MinValue}..{short.MaxValue})";
            foreach (var (v, name) in new[] { (p.YOffset, "Y"), (p.ControlV, "curve Y"), (p.CurveType, "curve type") })
                if (v is < sbyte.MinValue or > sbyte.MaxValue)
                    return $"point {i + 1} {name} is {v}, but the game stores it as -128..127; shorten the route";
        }
        return null;
    }

    /// <summary>Angle of the first real move step (19/47), or null if the script has none.</summary>
    public static int? FirstMoveAngle(IReadOnlyList<PsalStep> steps) =>
        steps.FirstOrDefault(s => s.Code == 19 || s.Code == 47)?.Val2;

    /// <param name="points">Relative route steps as the editor UI sends them.</param>
    public static List<PsalStep> Build(IReadOnlyList<RoutePoint> points, bool isRunPlay)
    {
        var steps = new List<PsalStep>();
        int moveCode = isRunPlay ? 47 : 19;
        foreach (var pt in points)
        {
            int dx = pt.XOffset, dy = pt.YOffset;

            bool isMove = pt.Command == 19 || (isRunPlay && pt.Command == 47);
            if (!isMove && pt.Command != 20) continue;
            if (dx == 0 && dy == 0) continue;

            if (pt.Command == 20)
                steps.Add(new PsalStep { Code = 20, Val1 = dx >= 0 ? 1 : 2, Val2 = 1, Val3 = 0 });

            steps.Add(new PsalStep { Code = moveCode, Val1 = Distance(dx, dy), Val2 = Angle(dx, dy), Val3 = 254 });
        }

        if (isRunPlay)
            steps.Add(new PsalStep { Code = 33, Val1 = 0, Val2 = 0, Val3 = 0 });
        else
            steps.Add(new PsalStep { Code = 21, Val1 = 0, Val2 = 0, Val3 = 0 });
        steps.Add(new PsalStep { Code = 255, Val1 = 0, Val2 = 0, Val3 = 0 });
        return steps;
    }
}
