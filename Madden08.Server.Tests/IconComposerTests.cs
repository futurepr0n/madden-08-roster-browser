using Madden08.API.IO;
using Madden08.Server.Services.ModKit.GamepadIcons;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Madden08.Server.Tests;

[TestClass]
public class IconComposerTests
{
    [TestMethod]
    public void Compose_OddSizedOpaqueGlyph_Fits()
    {
        using var g = new Image<Rgba32>(300, 200, new Rgba32(10, 200, 30, 255));
        using var r = IconComposer.Fit(g, 64, 64);
        Assert.AreEqual(64, r.Width);
        Assert.AreEqual(64, r.Height);
        Assert.AreEqual(0, r[0, 0].A);
        Assert.AreEqual(0, r[63, 63].A);
        Assert.AreEqual(0, r[0, 63].A);
        Assert.AreEqual(255, r[32, 32].A);
        Assert.AreEqual(10, r[32, 32].R);
    }

    [TestMethod]
    public void Compose_TinyGlyph_NoCrash()
    {
        using var g = new Image<Rgba32>(1, 1, new Rgba32(1, 2, 3, 255));
        using var r = IconComposer.Fit(g, 32, 32);
        Assert.AreEqual(255, r[16, 16].A);
    }

    [TestMethod]
    public void QuantiseSingle_RoundTripsColours()
    {
        var cols = new Rgba32[] { new(0, 0, 0, 0), new(255, 0, 0, 255), new(0, 255, 0, 255), new(10, 20, 30, 128), new(200, 200, 200, 255) };
        using var img = new Image<Rgba32>(8, 8);
        for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) img[x, y] = cols[(x * 3 + y) % cols.Length];
        var (pal, px) = IconComposer.QuantiseSingle(img);
        Assert.AreEqual(1024, pal.Length);
        Assert.AreEqual(64, px.Length);
        for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
        {
            int i = px[y * 8 + x] * 4;
            Assert.AreEqual(img[x, y], new Rgba32(pal[i], pal[i + 1], pal[i + 2], pal[i + 3]), $"{x},{y}");
        }
    }

    [TestMethod]
    public void QuantiseSingle_ManyColours_StaysWithin256()
    {
        using var img = new Image<Rgba32>(32, 32);
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++) img[x, y] = new Rgba32((byte)(x * 8), (byte)(y * 8), (byte)(x * y), 255);
        var (pal, px) = IconComposer.QuantiseSingle(img);
        Assert.AreEqual(1024, pal.Length);
        Assert.AreEqual(1024, px.Length);
    }

    static MmapAtlas RingAtlas()
    {
        var bytes = MmapAtlasTests.BuildMmap(2, 3, 16, 16);
        var a = MmapAtlas.Parse(bytes);
        // Palettes: indices 0..9 are shared (non-ring), 1..3 are the ring and differ per palette
        for (int p = 0; p < 3; p++)
            for (int i = 0; i < 256; i++)
            {
                byte[] c = i >= 1 && i <= 3 ? [(byte)(40 + p * 80), (byte)(200 - p * 80), (byte)(10 * i), 255]
                         : i == 0 ? [0, 0, 0, 0] : [(byte)i, (byte)i, (byte)(255 - i), 255];
                c.CopyTo(a.Palettes[p], i * 4);
            }
        foreach (var f in a.Frames) Array.Fill(f.Pixels, (byte)10);
        for (int x = 0; x < 16; x++) { a.Frames[0].Pixels[x] = 1; a.Frames[0].Pixels[15 * 16 + x] = 2; }   // ring pixels top/bottom
        return a;
    }

    [TestMethod]
    public void QuantiseAtlas_KeepsRingPerPalette()
    {
        var a = RingAtlas();
        var before = Enumerable.Range(0, 3).Select(p => a.Rgba(0, p)).ToArray();
        using var glyph = new Image<Rgba32>(20, 20, new Rgba32(0, 90, 255, 255));
        IconComposer.ReplaceAtlasFrame(a, 0, glyph);
        for (int p = 0; p < 3; p++)
        {
            var now = a.Rgba(0, p);
            for (int x = 0; x < 16; x++)
            {
                CollectionAssert.AreEqual(before[p][(x * 4)..(x * 4 + 4)], now[(x * 4)..(x * 4 + 4)], $"ring top p{p} x{x}");
                int o = (15 * 16 + x) * 4;
                CollectionAssert.AreEqual(before[p][o..(o + 4)], now[o..(o + 4)], $"ring bottom p{p} x{x}");
            }
            int c = (8 * 16 + 8) * 4;
            CollectionAssert.AreEqual(new byte[] { 0, 90, 255, 255 }, now[c..(c + 4)], $"centre p{p}");
        }
        // the other frame is still the original non-ring colour in every palette
        for (int p = 0; p < 3; p++)
        {
            var o1 = a.Rgba(1, p);
            CollectionAssert.AreEqual(new byte[] { 10, 10, 245, 255 }, o1[..4]);
        }
        // result still serialises to the same size
        Assert.AreEqual(a.Header.Length, a.ToBytes().Length);
    }

    [TestMethod]
    public void ReplaceAtlasFrames_Batch_UntouchedFramesKeepColours()
    {
        var a = MmapAtlas.Parse(MmapAtlasTests.BuildMmap(12, 3, 16, 16));
        for (int p = 0; p < 3; p++)
            for (int i = 0; i < 256; i++)
            {
                byte[] c = i >= 1 && i <= 3 ? [(byte)(40 + p * 80), (byte)(200 - p * 80), (byte)(10 * i), 255]
                         : i == 0 ? [0, 0, 0, 0] : [(byte)i, (byte)i, (byte)(255 - i), 255];
                c.CopyTo(a.Palettes[p], i * 4);
            }
        for (int f = 0; f < 12; f++) Array.Fill(a.Frames[f].Pixels, (byte)(10 + f));
        var before = Enumerable.Range(0, 12).Select(f => Enumerable.Range(0, 3).Select(p => a.Rgba(f, p)).ToArray()).ToArray();
        var glyphs = new Dictionary<int, Image<Rgba32>>();
        for (int f = 0; f < 10; f++) glyphs[f] = new Image<Rgba32>(20, 20, new Rgba32((byte)(f * 20), 90, 255, 255));
        try { IconComposer.ReplaceAtlasFrames(a, glyphs); }
        finally { foreach (var g in glyphs.Values) g.Dispose(); }
        for (int p = 0; p < 3; p++)
        {
            for (int f = 10; f < 12; f++) CollectionAssert.AreEqual(before[f][p], a.Rgba(f, p), $"untouched frame {f} p{p}");
            for (int f = 0; f < 10; f++)
            {
                var px = a.Rgba(f, p); int c = (8 * 16 + 8) * 4;
                CollectionAssert.AreEqual(new byte[] { (byte)(f * 20), 90, 255, 255 }, px[c..(c + 4)], $"frame {f} p{p}");
            }
        }
    }

    [TestMethod]
    public void ReplaceAtlasFrame_SinglePalette_KeepsOuterBorder()
    {
        var a = MmapAtlas.Parse(MmapAtlasTests.BuildMmap(1, 1, 16, 16));
        new byte[] { 0, 0, 0, 0 }.CopyTo(a.Palettes[0], 0);
        new byte[] { 200, 10, 10, 255 }.CopyTo(a.Palettes[0], 4);
        Array.Fill(a.Frames[0].Pixels, (byte)1);
        using var glyph = new Image<Rgba32>(20, 20, new Rgba32(0, 90, 255, 255));
        IconComposer.ReplaceAtlasFrame(a, 0, glyph);
        var px = a.Rgba(0, 0);
        CollectionAssert.AreEqual(new byte[] { 200, 10, 10, 255 }, px[..4], "corner (outer border) kept");
        int c = (8 * 16 + 8) * 4;
        CollectionAssert.AreEqual(new byte[] { 0, 90, 255, 255 }, px[c..(c + 4)], "centre is the glyph");
    }

    static MemoryStream Enc(int w, int h, bool png = true)
    {
        using var img = new Image<Rgba32>(w, h, new Rgba32(1, 2, 3, 255));
        var ms = new MemoryStream();
        if (png) SixLabors.ImageSharp.ImageExtensions.SaveAsPng(img, ms); else SixLabors.ImageSharp.ImageExtensions.SaveAsBmp(img, ms);
        ms.Position = 0; return ms;
    }

    [TestMethod]
    public void CheckCustomPng_AcceptsSmallPng_RefusesOthers()
    {
        Assert.IsNull(IconSets.CheckCustomPng(Enc(64, 64)));
        Assert.IsNotNull(IconSets.CheckCustomPng(Enc(2049, 8)));
        Assert.IsNotNull(IconSets.CheckCustomPng(Enc(8, 2049)));
        Assert.IsNotNull(IconSets.CheckCustomPng(Enc(8, 8, png: false)));
        Assert.IsNotNull(IconSets.CheckCustomPng(new MemoryStream([1, 2, 3, 4, 5, 6, 7, 8, 9])));
    }
}
