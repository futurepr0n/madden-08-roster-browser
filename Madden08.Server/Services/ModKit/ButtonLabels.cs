using Madden08.API;
using Madden08.API.IO;
using Madden08.Server.Services.Playbook;

namespace Madden08.Server.Services.ModKit;

public enum ButtonLabelStyle { Numbers, Xbox, PlayStation }

/// <summary>One gamepad button label: EVBN row (controller type EVDT, button index EVBT, text EVTX).</summary>
public record ButtonLabel(int Type, int Button, string Text);

/// <summary>
/// Gamepad button names shown in game. They live in DB_TEMPLATES entry 4, table EVBN, keyed by
/// controller type and DirectInput button index. Modern pads fall back to the numbered sets, so
/// relabelling those shows Xbox or PlayStation names. See docs/analysis/pc-gamepad-button-labels.md.
/// </summary>
public static class ButtonLabels
{
    public const int Entry = 4;
    public const int GenericGamePad = 11;
    public const int Xbox360 = 13;

    /// <summary>Controller types whose labels are plain button numbers.</summary>
    public static readonly int[] NumberedTypes = [2, 3, 4, 9, 10, 11, 12];

    // DirectInput button order for an Xbox pad (the game's own Xbox 360 set uses this order).
    static readonly string[] XboxNames = ["A", "B", "X", "Y", "LB", "RB", "Back", "Start", "LClick", "RClick", "LT", "RT"];
    // Same button order as the Xbox row (XInput-style order, which the icons also use): 1 Cross, 2 Circle, 3 Square, 4 Triangle.
    static readonly string[] PlayStationNames = ["Cross", "Circle", "Square", "Triangle", "L1", "R1", "Share", "Options", "L3", "R3", "L2", "R2"];

    public static List<ButtonLabel> Read(string dbTemplatesPath)
    {
        var entries = TerfReader.Read(dbTemplatesPath);
        return WithTable(entries[Entry].Data, api => Rows(api), save: false).Labels;
    }

    /// <summary>Most likely style of the generic Game Pad set.</summary>
    public static ButtonLabelStyle Detect(List<ButtonLabel> labels)
    {
        var first = labels.Where(l => l.Type == GenericGamePad).OrderBy(l => l.Button).FirstOrDefault()?.Text;
        return first == XboxNames[0] ? ButtonLabelStyle.Xbox
             : first == PlayStationNames[0] ? ButtonLabelStyle.PlayStation
             : ButtonLabelStyle.Numbers;
    }

    /// <summary>
    /// Relabels the numbered sets in <paramref name="dbTemplatesPath"/> in place. Numbers restores the
    /// labels from <paramref name="sourceDbTemplatesPath"/> (the workspace's source), so the original text comes back.
    /// Buttons past the end of the name list keep their current text.
    /// </summary>
    public static void Apply(string dbTemplatesPath, ButtonLabelStyle style, string? sourceDbTemplatesPath)
    {
        Dictionary<(int, int), string>? original = null;
        if (style == ButtonLabelStyle.Numbers)
        {
            if (sourceDbTemplatesPath == null || !File.Exists(sourceDbTemplatesPath))
                throw new InvalidOperationException("Restoring numbers needs the source DB_TEMPLATES.dat.");
            original = Read(sourceDbTemplatesPath).ToDictionary(l => (l.Type, l.Button), l => l.Text);
        }
        var names = style == ButtonLabelStyle.Xbox ? XboxNames : PlayStationNames;

        var entries = TerfReader.Read(dbTemplatesPath);
        var (_, bytes) = WithTable(entries[Entry].Data, api =>
        {
            var rows = Rows(api);
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (!NumberedTypes.Contains(r.Type)) continue;
                string? text = original != null
                    ? original.GetValueOrDefault((r.Type, r.Button))
                    : r.Button < names.Length ? names[r.Button] : null;
                if (text != null && text != r.Text) api.SetFieldValue("EVBN", "EVTX", i, text);
            }
            return rows;
        }, save: true);
        TerfEntryWriter.ReplaceEntry(dbTemplatesPath, Entry, bytes!, dbTemplatesPath);
    }

    static List<ButtonLabel> Rows(MaddenAPI api) =>
        api.GetTableRecords("EVBN").Select(r => new ButtonLabel(
            Convert.ToInt32(r["EVDT"]), Convert.ToInt32(r["EVBT"]), r["EVTX"]?.ToString() ?? "")).ToList();

    static (List<ButtonLabel> Labels, byte[]? Bytes) WithTable(byte[] tdb, Func<MaddenAPI, List<ButtonLabel>> work, bool save)
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"evbn_{Guid.NewGuid():N}.db");
        File.WriteAllBytes(tmp, tdb);
        try
        {
            List<ButtonLabel> labels;
            lock (TdbGate.Lock)
            {
                using var api = MaddenAPI.Open(tmp);
                labels = work(api);
                if (save) api.CompactAndSave();
            }
            return (labels, save ? File.ReadAllBytes(tmp) : null);
        }
        finally { try { File.Delete(tmp); } catch { } }
    }
}
