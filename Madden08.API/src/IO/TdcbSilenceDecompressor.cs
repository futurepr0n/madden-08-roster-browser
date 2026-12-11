namespace Madden08.API.IO;

/// <summary>
/// TDCB "Silence" RLE decompressor (COMP algo 1).
/// Ported from QuickBMS tdcb/silence.c.
///
/// Format: 0xFF byte is a silence marker followed by a run-length byte.
/// The run-length byte specifies how many 0x80 bytes to output.
/// All other bytes pass through unchanged.
/// </summary>
public static class TdcbSilenceDecompressor
{
    private const byte SilenceCode = 0xFF;
    private const byte SilenceValue = 0x80;

    /// <summary>
    /// Decompresses TDCB silence-encoded data.
    /// </summary>
    /// <param name="input">The compressed input data.</param>
    /// <param name="expectedSize">The expected decompressed size.</param>
    /// <returns>The decompressed data.</returns>
    public static byte[] Decompress(byte[] input, int expectedSize)
    {
        var output = new byte[expectedSize];
        int inPos = 0;
        int outPos = 0;

        while (inPos < input.Length && outPos < expectedSize)
        {
            byte c = input[inPos++];

            if (c == SilenceCode)
            {
                if (inPos >= input.Length) break;
                int runCount = input[inPos++];
                for (int i = 0; i < runCount && outPos < expectedSize; i++)
                {
                    output[outPos++] = SilenceValue;
                }
            }
            else
            {
                output[outPos++] = c;
            }
        }

        return output;
    }
}
