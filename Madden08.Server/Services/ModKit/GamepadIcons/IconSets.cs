using Madden08.API.IO;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Madden08.Server.Services.ModKit.GamepadIcons;

public enum GamepadStyle { Numbers, Xbox, PlayStation, Custom }

/// <summary>
/// Per-button RGBA icons for a style. Buttons use the DirectInput order: 1 A/Cross, 2 B/Circle, 3 X/Square,
/// 4 Y/Triangle, 5 LB/L1, 6 RB/R1, 7 Back/Share, 8 Start/Options, 9 LS/L3, 10 RS/R3, 11 LT/L2, 12 RT/R2.
/// Xbox comes from the game's own art, PlayStation from the vendored Kenney CC0 pack (Assets/GamepadIcons/kenney),
/// Custom from the user's PNGs named 1.png..12.png (per button falling back to PlayStation).
/// </summary>
public static class IconSets
{
    public const string IconsFile = "UIS_LIB_CONTROLLER_ICONS.dat";

    static readonly string[] PlayStationFiles =
    [
        "playstation_button_color_cross", "playstation_button_color_circle", "playstation_button_color_square", "playstation_button_color_triangle",
        "playstation_trigger_l1", "playstation_trigger_r1", "playstation4_button_share", "playstation4_button_options",
        "playstation_button_l3", "playstation_button_r3", "playstation_trigger_l2", "playstation_trigger_r2",
    ];

    /// <summary>Game Xbox entries in UIS_LIB_CONTROLLER_ICONS.dat for buttons 1..12 (0 = none).</summary>
    static readonly int[] XboxEntries = [177, 178, 179, 180, 181, 182, 183, 184, 0, 0, 187, 188];

    public static string KenneyDir => Path.Combine(AppContext.BaseDirectory, "Assets", "GamepadIcons", "kenney");

    public static Dictionary<int, Image<Rgba32>> Load(GamepadStyle style, string wsDir, string? customDir)
    {
        var set = new Dictionary<int, Image<Rgba32>>();
        switch (style)
        {
            case GamepadStyle.Xbox: LoadXbox(set, wsDir); break;
            case GamepadStyle.PlayStation: LoadPlayStation(set); break;
            case GamepadStyle.Custom:
                LoadPlayStation(set);
                for (int b = 1; b <= 12; b++)
                {
                    var f = customDir == null ? null : Path.Combine(customDir, $"{b}.png");
                    if (f != null && File.Exists(f)) { set[b]?.Dispose(); set[b] = Image.Load<Rgba32>(f); }
                }
                break;
        }
        return set;
    }

    static void LoadPlayStation(Dictionary<int, Image<Rgba32>> set)
    {
        for (int b = 1; b <= 12; b++)
        {
            var f = Path.Combine(KenneyDir, PlayStationFiles[b - 1] + ".png");
            if (File.Exists(f)) set[b] = Image.Load<Rgba32>(f);
        }
    }

    static void LoadXbox(Dictionary<int, Image<Rgba32>> set, string wsDir)
    {
        var path = Path.Combine(wsDir, IconsFile);
        if (!File.Exists(path)) return;
        var entries = TerfReader.Read(path);
        for (int b = 1; b <= 12; b++)
        {
            int e = XboxEntries[b - 1];
            if (e == 0 || e >= entries.Count) continue;
            var data = entries[e].Data;
            if (data.Length < 0x40 || data[0] != (byte)'M') continue;
            var atlas = MmapAtlas.Parse(data);
            if (atlas.Frames.Count == 0 || atlas.Palettes.Count == 0 || atlas.Frames[0].Width != 64) continue;
            set[b] = FromRgba(atlas.Rgba(0, 0), atlas.Frames[0].Width, atlas.Frames[0].Height);
        }
    }

    public const int MaxCustomSide = 2048;

    /// <summary>Null when the stream is a PNG of at most 2048x2048 (checked with Identify, nothing decoded); otherwise the reason it is refused.</summary>
    public static string? CheckCustomPng(Stream s)
    {
        try
        {
            var info = Image.Identify(s);
            if (info.Metadata.DecodedImageFormat?.Name != "PNG") return "Only PNG pictures are accepted.";
            if (info.Width > MaxCustomSide || info.Height > MaxCustomSide) return $"That picture is too large ({info.Width}x{info.Height}); the limit is {MaxCustomSide}x{MaxCustomSide}.";
            return null;
        }
        catch (UnknownImageFormatException) { return "That file is not a picture (use PNG)."; }
        catch (InvalidImageContentException) { return "That picture is damaged."; }
    }

    public static Image<Rgba32> FromRgba(byte[] rgba, int w, int h) => Image.LoadPixelData<Rgba32>(rgba, w, h);

    /// <summary>Pad picture for Select Sides: the pack's device image (Xbox 360 / PlayStation 4) or the user's controller.png.</summary>
    public static Image<Rgba32>? ControllerPicture(GamepadStyle style, string? customDir)
    {
        string? f = style switch
        {
            GamepadStyle.PlayStation => Path.Combine(KenneyDir, "controller_playstation4.png"),
            GamepadStyle.Xbox => Path.Combine(KenneyDir, "controller_xbox360.png"),
            GamepadStyle.Custom when customDir != null => Path.Combine(customDir, "controller.png"),
            _ => null,
        };
        return f != null && File.Exists(f) ? Image.Load<Rgba32>(f) : null;
    }
}
