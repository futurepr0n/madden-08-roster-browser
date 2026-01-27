namespace Madden08.API.IO;

public static class RefPackCompressor
{
    public static byte[] Compress(byte[] input)
    {
        var output = new List<byte>();
        int pos = 0;

        while (pos < input.Length)
        {
            output.Add(input[pos++]);
        }

        return output.ToArray();
    }
}
