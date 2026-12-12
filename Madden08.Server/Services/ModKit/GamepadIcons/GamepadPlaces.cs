namespace Madden08.Server.Services.ModKit.GamepadIcons;

/// <summary>
/// One place in the game that shows gamepad buttons. Kinds:
/// text = EVBN labels in DB_TEMPLATES entry 4;
/// singleIcon = Entries[i] holds the icon of button Buttons[i] (one-frame MMAP);
/// atlas = each entry is a multi-frame atlas whose frame (button - 1) is the icon of each button in Buttons;
/// picture = each entry (optionally only the Region x,y,w,h of it) shows the whole controller picture,
/// scaled by Brightness (dimmed variants).
/// </summary>
public record GamepadPlace(string Name, string File, string Kind, int[] Entries, int[] Buttons, int[]? Region = null, float Brightness = 1f);

/// <summary>The mapping table (data only). Buttons: 1 A/Cross, 2 B/Circle, 3 X/Square, 4 Y/Triangle, 5 LB/L1, 6 RB/R1, 7 Back/Share, 8 Start/Options, 9 LS/L3, 10 RS/R3, 11 LT/L2, 12 RT/R2.</summary>
public static class GamepadPlaces
{
    public const string Icons = "UIS_LIB_CONTROLLER_ICONS.dat";
    public const string Stadata = "STADATA.dat";
    public const string Common = "UIS_LIB_COMMON.dat";
    public const string FrontEnd = "UIS_LIB_FRONT_END.dat";

    static int[] Range(int start, int count) => Enumerable.Range(start, count).ToArray();

    public static readonly GamepadPlace[] All =
    [
        new("Control Configuration text labels", "DB_TEMPLATES.dat", "text", [4], Range(1, 12)),

        // numbered play-call sets: entry = start + button - 1 (set 127 is 127-135 plates 1-9; 136 is an "S" circle)
        new("Play-call icons (set 097)", Icons, "singleIcon", Range(97, 10), Range(1, 10)),
        new("Play-call icons (set 107)", Icons, "singleIcon", Range(107, 10), Range(1, 10)),
        new("Play-call icons (set 117)", Icons, "singleIcon", Range(117, 10), Range(1, 10)),
        new("Play-call icons (set 127)", Icons, "singleIcon", Range(127, 9), Range(1, 9)),
        new("Play-call icons (set 157)", Icons, "singleIcon", Range(157, 10), Range(1, 10)),
        new("Play-call icons (set 167)", Icons, "singleIcon", Range(167, 10), Range(1, 10)),

        new("Receiver icons (in play)", Stadata, "atlas", [129, 130, 131, 132, 135, 137], Range(1, 10)),

        // small balls (A B X Y, LB RB) and PlayStation-shaped glyphs (cross, circle by shape)
        new("Small button glyphs (common)", Common, "singleIcon", [32, 37, 31, 34, 348, 349, 3, 7], [1, 2, 3, 4, 5, 6, 1, 2]),
        new("Small button glyphs (front end)", FrontEnd, "singleIcon", [151, 34], [3, 4]),

        new("Controller picture", Common, "picture", [25, 282, 283], []),
        new("Controller picture (dim state)", Common, "picture", [284], [], null, 0.45f),
        new("Controller picture (Select Sides sheet)", Common, "picture", [138], [], [0, 0, 256, 256]),
    ];
}
