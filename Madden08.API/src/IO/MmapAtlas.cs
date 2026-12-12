namespace Madden08.API.IO;

public record MmapFrame(int Width, int Height, int Format, byte[] Pixels);

/// <summary>
/// Multi-frame, multi-palette MMAP (P8) texture. Header facts: b[0x0e] frame count, b[0x10] palette count,
/// palette table at u32@0x1C (12 bytes per entry, palette offset = 3rd u32), frame table at 0x28
/// (16 bytes per frame: width u16, height u16, format u32, size u32, offset u32). Single-frame UIS textures
/// parse as 1 frame / 1 palette. ToBytes writes pixels and palettes back at their original offsets.
/// </summary>
public class MmapAtlas
{
    public byte[] Header { get; private set; } = [];
    public List<MmapFrame> Frames { get; } = [];
    /// <summary>256 x RGBA (1024 bytes) per palette.</summary>
    public List<byte[]> Palettes { get; } = [];

    readonly List<int> _frameOffsets = [];
    readonly List<int> _paletteOffsets = [];

    public static MmapAtlas Parse(byte[] mmap)
    {
        if (mmap.Length < 0x40 || mmap[0] != 'M' || mmap[1] != 'M' || mmap[2] != 'A' || mmap[3] != 'P')
            throw new InvalidDataException("Not an MMAP texture.");
        var a = new MmapAtlas { Header = (byte[])mmap.Clone() };
        int frames = mmap[0x0e], pals = mmap[0x10];
        int table = BitConverter.ToInt32(mmap, 0x1c);
        for (int f = 0; f < frames; f++)
        {
            int o = 0x28 + 16 * f;
            int w = BitConverter.ToUInt16(mmap, o), h = BitConverter.ToUInt16(mmap, o + 2);
            int fmt = BitConverter.ToInt32(mmap, o + 4), size = BitConverter.ToInt32(mmap, o + 8), off = BitConverter.ToInt32(mmap, o + 12);
            if (off < 0 || size < 0 || off + size > mmap.Length) throw new InvalidDataException($"Frame {f} lies outside the texture.");
            a.Frames.Add(new MmapFrame(w, h, fmt, mmap[off..(off + size)]));
            a._frameOffsets.Add(off);
        }
        for (int p = 0; p < pals; p++)
        {
            int off = BitConverter.ToInt32(mmap, table + 12 * p + 8);
            if (off < 0 || off + 1024 > mmap.Length) throw new InvalidDataException($"Palette {p} lies outside the texture.");
            a.Palettes.Add(mmap[off..(off + 1024)]);
            a._paletteOffsets.Add(off);
        }
        return a;
    }

    public byte[] ToBytes()
    {
        var b = (byte[])Header.Clone();
        for (int f = 0; f < Frames.Count; f++)
        {
            if (Frames[f].Pixels.Length != BitConverter.ToInt32(Header, 0x28 + 16 * f + 8))
                throw new InvalidOperationException($"Frame {f} changed size.");
            Frames[f].Pixels.CopyTo(b, _frameOffsets[f]);
        }
        for (int p = 0; p < Palettes.Count; p++)
        {
            if (Palettes[p].Length != 1024) throw new InvalidOperationException($"Palette {p} must be 1024 bytes.");
            Palettes[p].CopyTo(b, _paletteOffsets[p]);
        }
        return b;
    }

    /// <summary>Frame pixels through a palette as w×h×4 RGBA bytes.</summary>
    public byte[] Rgba(int frame, int palette)
    {
        var fr = Frames[frame]; var pal = Palettes[palette];
        var rgba = new byte[fr.Pixels.Length * 4];
        for (int i = 0; i < fr.Pixels.Length; i++)
            Array.Copy(pal, fr.Pixels[i] * 4, rgba, i * 4, 4);
        return rgba;
    }
}
