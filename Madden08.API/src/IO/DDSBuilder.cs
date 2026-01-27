namespace Madden08.API.IO;

public static class DDSBuilder
{
    public static byte[] BuildDDSP8(int width, int height, byte[] palette, List<byte[]> mipmaps)
    {
        using var output = new MemoryStream();
        using var writer = new System.IO.BinaryWriter(output);

        writer.Write(System.Text.Encoding.ASCII.GetBytes("DDS "));

        writer.Write(124);
        writer.Write(0x00081007);
        writer.Write((int)height);
        writer.Write((int)width);
        writer.Write(width * height);
        writer.Write(0);
        writer.Write(mipmaps.Count);
        for (int i = 0; i < 11; i++) writer.Write(0);

        writer.Write(32);
        writer.Write(0x00000020);
        writer.Write(0);
        writer.Write(0x00000001);
        writer.Write(8);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);

        writer.Write(0x00401008);
        for (int i = 0; i < 4; i++) writer.Write(0);

        writer.Write(palette);

        int pixelOffset = 96;
        int w = width, h = height;
        for (int i = 0; i < mipmaps.Count; i++)
        {
            writer.Write((short)w);
            writer.Write((short)h);
            writer.Write(0);
            writer.Write(w * h);
            writer.Write(pixelOffset);

            pixelOffset += w * h;
            w = Math.Max(1, w / 2);
            h = Math.Max(1, h / 2);
        }

        return output.ToArray();
    }
}
