using Madden08.API.IO;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Madden08.Server.Services.ModKit.GamepadIcons;

public record ApplyReport(List<string> Changed, List<string> Skipped);

/// <summary>
/// Rewrites every mapped gamepad button place in the workspace for a style. Each apply starts from the SOURCE
/// entries (the file the workspace copy came from), so switching styles never stacks; Numbers restores them.
/// Only workspace files are written; files the workspace lacks are copied in from the install folder (origin "install").
/// </summary>
public static class GamepadStyleApplier
{
    public const string CustomDirName = "_gamepad_custom";

    public static string? InstallFile(string? installDir, string rel) =>
        installDir == null ? null : new[] { "data1", "data0" }.Select(d => Path.Combine(installDir, d, rel)).FirstOrDefault(File.Exists);

    static string? SourceFor(WorkspaceManifest m, GameFolders f, string rel)
    {
        var origin = m.Origins.TryGetValue(rel, out var o) ? o : "unknown";
        if (origin == "install") return InstallFile(f.InstallDir ?? m.GameInstallDir, rel);
        return WorkspaceFiles.SourceOf(m, rel, origin);
    }

    /// <summary>True when the file is in the workspace or can be copied in from the install folder.</summary>
    public static bool Available(string wsDir, GameFolders f, WorkspaceManifest m, string file) =>
        File.Exists(Path.Combine(wsDir, file)) || InstallFile(f.InstallDir ?? m.GameInstallDir, file) != null;

    public static ApplyReport Apply(string wsDir, WorkspaceManifest m, GamepadStyle style, string? customDir, GameFolders f,
        Func<bool>? rosterDirty = null)
    {
        if (rosterDirty?.Invoke() == true)
            throw new InvalidOperationException("The open roster has unsaved edits. Save or discard them before applying a gamepad style.");

        var report = new ApplyReport([], []);
        var missing = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // 1. make sure each file is in the workspace
        foreach (var file in GamepadPlaces.All.Select(p => p.File).Distinct())
        {
            var dest = Path.Combine(wsDir, file);
            if (File.Exists(dest)) continue;
            if (style == GamepadStyle.Numbers) { missing[file] = "not in this workspace, so there is nothing to restore"; continue; }
            var inst = InstallFile(f.InstallDir ?? m.GameInstallDir, file);
            if (inst == null) { missing[file] = "not in this workspace and not found in the game's install folder"; continue; }
            File.Copy(inst, dest);
            m.Origins[file] = "install";
            m.SourceHashes[file] = WorkspaceBaseline.Sha256(inst);
            WorkspaceService.WriteManifest(wsDir, m);
        }

        var icons = style == GamepadStyle.Numbers ? [] : IconSets.Load(style, wsDir, customDir);
        using var picture = style == GamepadStyle.Numbers ? null : IconSets.ControllerPicture(style, customDir);
        try
        {
            foreach (var group in GamepadPlaces.All.GroupBy(p => p.File))
            {
                var file = group.Key;
                if (missing.TryGetValue(file, out var why))
                {
                    foreach (var p in group) report.Skipped.Add($"{p.Name}: {file} {why}");
                    continue;
                }
                if (group.Key == "DB_TEMPLATES.dat") { ApplyText(wsDir, m, style, f, group.First(), report); continue; }

                var source = SourceFor(m, f, file);
                if (source == null || !System.IO.File.Exists(source))
                {
                    foreach (var p in group) report.Skipped.Add($"{p.Name}: the source of {file} ({(m.Origins.TryGetValue(file, out var o) ? o : "unknown")}) isn't available");
                    continue;
                }

                var overrides = new Dictionary<int, byte[]>();
                foreach (var p in group)
                {
                    try
                    {
                        var n = Render(p, style, icons, picture, source, overrides);
                        if (n.reason != null) report.Skipped.Add($"{p.Name}: {n.reason}");
                        else report.Changed.Add($"{p.Name}: {n.count} entr{(n.count == 1 ? "y" : "ies")}");
                    }
                    catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or IOException)
                    {
                        report.Skipped.Add($"{p.Name}: {e.Message}");
                    }
                }
                if (overrides.Count > 0) TerfEntryWriter.ReplaceEntries(Path.Combine(wsDir, file), overrides, Path.Combine(wsDir, file));
            }
        }
        finally { foreach (var i in icons.Values) i.Dispose(); }
        return report;
    }

    static void ApplyText(string wsDir, WorkspaceManifest m, GamepadStyle style, GameFolders f, GamepadPlace p, ApplyReport report)
    {
        var dbt = Path.Combine(wsDir, p.File);
        var labelStyle = style switch { GamepadStyle.Numbers => ButtonLabelStyle.Numbers, GamepadStyle.Xbox => ButtonLabelStyle.Xbox, _ => ButtonLabelStyle.PlayStation };
        var src = SourceFor(m, f, p.File);
        if (style == GamepadStyle.Numbers && (src == null || !File.Exists(src)))
        { report.Skipped.Add($"{p.Name}: the source of {p.File} isn't available"); return; }
        try { ButtonLabels.Apply(dbt, labelStyle, src); report.Changed.Add(p.Name); }
        catch (Exception e) when (e is InvalidOperationException or InvalidDataException or IOException)
        { report.Skipped.Add($"{p.Name}: {e.Message}"); }
    }

    static byte[] SourceEntry(string source, int entry)
    {
        var data = TerfReader.ReadEntry(source, entry).Data;
        if (data.Length < 0x40 || data[0] != (byte)'M') throw new InvalidDataException($"entry {entry} is not a texture in the source");
        return data;
    }

    /// <summary>Puts the new bytes of every entry of the place into <paramref name="overrides"/> (source bytes when nothing applies).</summary>
    static (int count, string? reason) Render(GamepadPlace p, GamepadStyle style, Dictionary<int, Image<Rgba32>> icons, Image<Rgba32>? picture,
        string source, Dictionary<int, byte[]> overrides)
    {
        int count = 0;
        switch (p.Kind)
        {
            case "singleIcon":
                for (int i = 0; i < p.Entries.Length; i++)
                {
                    var entry = p.Entries[i];
                    var bytes = SourceEntry(source, entry);
                    var atlas = MmapAtlas.Parse(bytes);
                    bool usable = atlas.Frames.Count == 1 && atlas.Palettes.Count == 1 && atlas.Frames[0].Format == 9 && atlas.Frames[0].Width >= 16;
                    if (style != GamepadStyle.Numbers && usable && icons.TryGetValue(p.Buttons[i], out var icon))
                    {
                        var fr = atlas.Frames[0];
                        var fitted = icon.Width == fr.Width && icon.Height == fr.Height ? icon.Clone() : IconComposer.Fit(icon, fr.Width, fr.Height);
                        using (fitted)
                        {
                            var (pal, px) = IconComposer.QuantiseSingle(fitted);
                            px.CopyTo(fr.Pixels, 0); atlas.Palettes[0] = pal;
                        }
                        bytes = atlas.ToBytes(); count++;
                    }
                    overrides[entry] = bytes;
                }
                return count == 0 && style != GamepadStyle.Numbers ? (0, "no icon for these buttons in this style") : (Math.Max(count, p.Entries.Length), null);

            case "atlas":
                foreach (var entry in p.Entries)
                {
                    var bytes = SourceEntry(source, entry);
                    var atlas = MmapAtlas.Parse(bytes);
                    if (style != GamepadStyle.Numbers)
                    {
                        foreach (var b in p.Buttons)
                            if (icons.TryGetValue(b, out var icon) && b - 1 < atlas.Frames.Count) IconComposer.ReplaceAtlasFrame(atlas, b - 1, icon);
                        bytes = atlas.ToBytes();
                    }
                    overrides[entry] = bytes; count++;
                }
                return (count, null);

            case "picture":
                if (style != GamepadStyle.Numbers && picture == null) return (0, "this style has no controller picture (add controller.png for Custom)");
                foreach (var entry in p.Entries)
                {
                    var bytes = SourceEntry(source, entry);
                    if (style != GamepadStyle.Numbers) bytes = RenderPicture(bytes, picture!, p);
                    overrides[entry] = bytes; count++;
                }
                return (count, null);
        }
        return (0, $"unknown kind {p.Kind}");
    }

    static byte[] RenderPicture(byte[] bytes, Image<Rgba32> picture, GamepadPlace p)
    {
        var atlas = MmapAtlas.Parse(bytes);
        if (atlas.Frames.Count != 1 || atlas.Palettes.Count != 1) throw new InvalidDataException("picture texture has an unexpected layout");
        var fr = atlas.Frames[0];
        using var whole = IconSets.FromRgba(atlas.Rgba(0, 0), fr.Width, fr.Height);
        var (rx, ry, rw, rh) = p.Region is { Length: 4 } r ? (r[0], r[1], Math.Min(r[2], fr.Width - r[0]), Math.Min(r[3], fr.Height - r[1])) : (0, 0, fr.Width, fr.Height);
        using var pic = IconComposer.Fit(picture, rw, rh, 0.95);
        if (p.Brightness != 1f) pic.Mutate(c => c.Brightness(p.Brightness));
        for (int y = ry; y < ry + rh; y++) for (int x = rx; x < rx + rw; x++) whole[x, y] = new Rgba32(0, 0, 0, 0);
        whole.Mutate(c => c.DrawImage(pic, new Point(rx, ry), 1f));
        var (pal, px) = IconComposer.QuantiseSingle(whole);
        px.CopyTo(fr.Pixels, 0); atlas.Palettes[0] = pal;
        return atlas.ToBytes();
    }
}
