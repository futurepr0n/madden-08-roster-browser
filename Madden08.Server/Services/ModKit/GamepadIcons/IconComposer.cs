using Madden08.API.IO;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Processing.Processors.Quantization;

namespace Madden08.Server.Services.ModKit.GamepadIcons;

/// <summary>Places glyphs into the game's texture layouts and quantises them to 256-colour palettes.</summary>
public static class IconComposer
{
    /// <summary>Scales the glyph to fit 80% of the box (aspect kept), centred on transparent padding.</summary>
    public static Image<Rgba32> Fit(Image<Rgba32> glyph, int w, int h, double fraction = 0.8)
    {
        var result = new Image<Rgba32>(w, h, new Rgba32(0, 0, 0, 0));
        int maxW = Math.Max(1, (int)Math.Round(w * fraction)), maxH = Math.Max(1, (int)Math.Round(h * fraction));
        double s = Math.Min((double)maxW / glyph.Width, (double)maxH / glyph.Height);
        int nw = Math.Clamp((int)Math.Round(glyph.Width * s), 1, w), nh = Math.Clamp((int)Math.Round(glyph.Height * s), 1, h);
        using var scaled = glyph.Clone(c => c.Resize(nw, nh, KnownResamplers.Lanczos3));
        result.Mutate(c => c.DrawImage(scaled, new Point((w - nw) / 2, (h - nh) / 2), 1f));
        return result;
    }

    /// <summary>256-colour palette (RGBA, 1024 bytes) and index per pixel. Exact when the image has at most 256 colours.</summary>
    public static (byte[] palette, byte[] pixels) QuantiseSingle(Image<Rgba32> img)
    {
        var px = new Rgba32[img.Width * img.Height];
        img.CopyPixelDataTo(px);
        var (colours, indices) = Quantise(px, 256, img.Width, img.Height);
        var pal = new byte[1024];
        for (int i = 0; i < colours.Length; i++) { pal[i * 4] = colours[i].R; pal[i * 4 + 1] = colours[i].G; pal[i * 4 + 2] = colours[i].B; pal[i * 4 + 3] = colours[i].A; }
        return (pal, indices);
    }

    static Rgba32 Norm(Rgba32 c) => c.A == 0 ? new Rgba32(0, 0, 0, 0) : c;

    /// <summary>Palette (≤ maxColors) and indices for the pixels; exact when few enough distinct colours, else Wu quantiser with alpha.</summary>
    static (Rgba32[] colours, byte[] indices) Quantise(Rgba32[] pixels, int maxColors, int w, int h)
    {
        var map = new Dictionary<Rgba32, int>();
        var list = new List<Rgba32>();
        bool exact = true;
        foreach (var p0 in pixels)
        {
            var p = Norm(p0);
            if (map.ContainsKey(p)) continue;
            if (list.Count == maxColors) { exact = false; break; }
            map[p] = list.Count; list.Add(p);
        }
        if (exact) return ([.. list], pixels.Select(p => (byte)map[Norm(p)]).ToArray());

        using var img = new Image<Rgba32>(w, h);
        for (int i = 0; i < pixels.Length; i++) img[i % w, i / w] = Norm(pixels[i]);
        var quantiser = new WuQuantizer(new QuantizerOptions { MaxColors = maxColors, Dither = null });
        using var pq = quantiser.CreatePixelSpecificQuantizer<Rgba32>(Configuration.Default);
        pq.BuildPalette(new DefaultPixelSamplingStrategy(), img);
        using var frame = pq.QuantizeFrame(img.Frames.RootFrame, img.Bounds);
        var pal = frame.Palette.ToArray().Select(c => c).ToArray();
        var idx = new byte[pixels.Length];
        for (int y = 0; y < h; y++) frame.DangerousGetRowSpan(y).CopyTo(idx.AsSpan(y * w, w));
        return (pal, idx);
    }

    /// <summary>Replaces the inner picture of one atlas frame; see <see cref="ReplaceAtlasFrames"/>.</summary>
    public static void ReplaceAtlasFrame(MmapAtlas atlas, int frame, Image<Rgba32> glyph) =>
        ReplaceAtlasFrames(atlas, new Dictionary<int, Image<Rgba32>> { [frame] = glyph });

    /// <summary>
    /// Replaces the inner picture of several atlas frames at once while the coloured ring (palette indices that
    /// differ between the palettes) stays: ring pixels are kept, every other pixel of a replaced frame becomes the fitted glyph,
    /// then the non-ring pixels of all frames are quantised ONCE into the free indices, identically in every palette.
    /// With a single palette there is no ring to detect, so the outer border (beyond 80% of the radius) of a replaced frame keeps its pixels.
    /// </summary>
    public static void ReplaceAtlasFrames(MmapAtlas atlas, IReadOnlyDictionary<int, Image<Rgba32>> glyphs)
    {
        if (glyphs.Count == 0) return;
        var ring = new bool[256];
        for (int i = 0; i < 256; i++)
            for (int p = 1; p < atlas.Palettes.Count && !ring[i]; p++)
                if (!atlas.Palettes[p].AsSpan(i * 4, 4).SequenceEqual(atlas.Palettes[0].AsSpan(i * 4, 4))) ring[i] = true;
        bool single = atlas.Palettes.Count == 1;

        var fitted = new Dictionary<int, Image<Rgba32>>();
        try
        {
            foreach (var (frame, glyph) in glyphs) fitted[frame] = Fit(glyph, atlas.Frames[frame].Width, atlas.Frames[frame].Height);

            var pal0 = atlas.Palettes[0];
            var all = new List<(int frame, int pixel, Rgba32 colour)>();
            for (int f = 0; f < atlas.Frames.Count; f++)
            {
                var fr = atlas.Frames[f];
                var pixels = fr.Pixels;
                fitted.TryGetValue(f, out var fit);
                double cx = (fr.Width - 1) / 2.0, cy = (fr.Height - 1) / 2.0, r = Math.Min(fr.Width, fr.Height) / 2.0 * 0.8;
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (ring[pixels[i]]) continue;
                    int x = i % fr.Width, y = i / fr.Width;
                    bool replace = fit != null && !(single && Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) > r);
                    Rgba32 c = replace ? fit![x, y]
                                       : new Rgba32(pal0[pixels[i] * 4], pal0[pixels[i] * 4 + 1], pal0[pixels[i] * 4 + 2], pal0[pixels[i] * 4 + 3]);
                    all.Add((f, i, c));
                }
            }

            var free = Enumerable.Range(0, 256).Where(i => !ring[i]).ToArray();
            if (all.Count == 0) return;
            var samples = all.Select(a => a.colour).ToArray();
            var (colours, indices) = Quantise(samples, free.Length, samples.Length, 1);
            for (int k = 0; k < colours.Length; k++)
                foreach (var pal in atlas.Palettes)
                {
                    var c = colours[k];
                    pal[free[k] * 4] = c.R; pal[free[k] * 4 + 1] = c.G; pal[free[k] * 4 + 2] = c.B; pal[free[k] * 4 + 3] = c.A;
                }
            for (int n = 0; n < all.Count; n++)
                atlas.Frames[all[n].frame].Pixels[all[n].pixel] = (byte)free[indices[n]];
        }
        finally { foreach (var i in fitted.Values) i.Dispose(); }
    }
}
