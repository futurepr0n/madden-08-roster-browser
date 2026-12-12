using Madden08.API.IO;

namespace Madden08.Server.Tests;

[TestClass]
public class MmapAtlasTests
{
    /// <summary>Builds a synthetic MMAP: <paramref name="frames"/> frames of w×h P8, <paramref name="pals"/> palettes, in the game's layout.</summary>
    internal static byte[] BuildMmap(int frames, int pals, int w, int h)
    {
        int headerSize = 0x28 + 16 * frames;
        int pixStart = (headerSize + 15) / 16 * 16 + 0x30;       // leave a gap like the real files
        int palTable = pixStart + frames * w * h;
        int palStart = palTable + 12 * pals;
        var b = new byte[palStart + 1024 * pals + 16];
        "MMAP"u8.CopyTo(b);
        b[0x0e] = (byte)frames; b[0x10] = (byte)pals;
        BitConverter.GetBytes(palTable).CopyTo(b, 0x1c);
        for (int f = 0; f < frames; f++)
        {
            int o = 0x28 + 16 * f;
            BitConverter.GetBytes((ushort)w).CopyTo(b, o);
            BitConverter.GetBytes((ushort)h).CopyTo(b, o + 2);
            BitConverter.GetBytes(9).CopyTo(b, o + 4);
            BitConverter.GetBytes(w * h).CopyTo(b, o + 8);
            BitConverter.GetBytes(pixStart + f * w * h).CopyTo(b, o + 12);
            for (int i = 0; i < w * h; i++) b[pixStart + f * w * h + i] = (byte)((i + f * 7) % 256);
        }
        for (int p = 0; p < pals; p++)
        {
            int o = palTable + 12 * p;
            BitConverter.GetBytes(0x200001).CopyTo(b, o);
            BitConverter.GetBytes(1024).CopyTo(b, o + 4);
            BitConverter.GetBytes(palStart + 1024 * p).CopyTo(b, o + 8);
            for (int i = 0; i < 256; i++)
            {
                int q = palStart + 1024 * p + i * 4;
                b[q] = (byte)i; b[q + 1] = (byte)(p * 50); b[q + 2] = (byte)(255 - i); b[q + 3] = (byte)(i % 3 == 0 ? 0 : 255);
            }
        }
        return b;
    }

    [TestMethod]
    public void Parse_ToBytes_RoundTrips_Synthetic()
    {
        var src = BuildMmap(2, 3, 8, 8);
        var a = MmapAtlas.Parse(src);
        Assert.AreEqual(2, a.Frames.Count);
        Assert.AreEqual(3, a.Palettes.Count);
        Assert.AreEqual(8, a.Frames[1].Width);
        Assert.AreEqual(9, a.Frames[1].Format);
        CollectionAssert.AreEqual(src, a.ToBytes());

        a.Frames[0].Pixels[5] = 77;
        var changed = a.ToBytes();
        Assert.AreEqual(src.Length, changed.Length);
        Assert.AreEqual(77, MmapAtlas.Parse(changed).Frames[0].Pixels[5]);
    }

    [TestMethod]
    public void Rgba_UsesPaletteAlpha()
    {
        var a = MmapAtlas.Parse(BuildMmap(2, 3, 8, 8));
        var rgba = a.Rgba(1, 2);
        Assert.AreEqual(8 * 8 * 4, rgba.Length);
        // frame 1 pixel 0 has index 7: palette 2 colour (7,100,248,255)
        CollectionAssert.AreEqual(new byte[] { 7, 100, 248, 255 }, rgba[..4]);
        // frame 1 pixel 2 has index 9 (9 % 3 == 0): transparent
        Assert.AreEqual(0, rgba[2 * 4 + 3]);
    }

    [TestMethod]
    public void Parse_SingleFrameUisLayout_IsOneFrameOnePalette()
    {
        var a = MmapAtlas.Parse(BuildMmap(1, 1, 16, 16));
        Assert.AreEqual(1, a.Frames.Count);
        Assert.AreEqual(1, a.Palettes.Count);
        Assert.AreEqual(1024, a.Palettes[0].Length);
    }

    static string? Env(string n) { var p = Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(p) || !File.Exists(p) ? null : p; }

    [TestMethod, TestCategory("Data")]
    public void Parse_ToBytes_RoundTrips_RealFiles()
    {
        var sta = Env("MADDEN_STADATA"); var ico = Env("MADDEN_CTRLICONS");
        if (sta == null || ico == null) { Assert.Inconclusive("MADDEN_STADATA / MADDEN_CTRLICONS not set"); return; }
        var s = TerfReader.Read(sta);
        for (int i = 128; i <= 137; i++)
            CollectionAssert.AreEqual(s[i].Data, MmapAtlas.Parse(s[i].Data).ToBytes(), $"STADATA {i}");
        var a137 = MmapAtlas.Parse(s[137].Data);
        Assert.AreEqual(13, a137.Frames.Count);
        Assert.AreEqual(3, a137.Palettes.Count);
        Assert.AreEqual(64, a137.Frames[0].Width);
        Assert.AreEqual(9, a137.Frames[0].Format);

        var c = TerfReader.Read(ico);
        for (int i = 97; i <= 188; i++)
        {
            if (c[i].Data.Length < 32 || c[i].Data[0] != (byte)'M') continue;
            CollectionAssert.AreEqual(c[i].Data, MmapAtlas.Parse(c[i].Data).ToBytes(), $"icons {i}");
        }
    }
}
