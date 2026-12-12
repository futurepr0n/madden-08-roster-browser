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
}
