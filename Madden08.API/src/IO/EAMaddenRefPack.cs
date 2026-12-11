namespace Madden08.API.IO;

/// <summary>
/// EA RefPack/QFS decompressor.
///
/// This implements the classic QFS/RefPack LZ77 compression used by many EA games.
/// Command byte encoding:
/// - 0x00-0x7F: 2-byte command (short match with optional literals)
/// - 0x80-0xBF: 3-byte command (medium match with optional literals)
/// - 0xC0-0xDF: 4-byte command (long match with optional literals)
/// - 0xE0-0xFB: Literal-only command (4+ bytes)
/// - 0xFC-0xFF: Stop codes (end of stream, 0-3 trailing literals)
///
/// Note: EA Madden 08 may also use a more complex Huffman-based LZ77 variant
/// for some files which requires QuickBMS for decompression.
/// </summary>
public static class EAMaddenRefPack
{
    /// <summary>
    /// Decompresses EA RefPack/QFS data using the classic algorithm.
    /// </summary>
    /// <param name="input">The compressed input data (may include RefPack header).</param>
    /// <param name="expectedSize">The expected decompressed size.</param>
    /// <returns>The decompressed data.</returns>
    public static byte[] Decompress(byte[] input, int expectedSize)
    {
        var output = new byte[expectedSize];
        int inPos = SkipHeader(input);
        int outPos = 0;

        while (inPos < input.Length && outPos < expectedSize)
        {
            byte b0 = input[inPos++];

            // FC..FF: Stop codes - end of compressed data
            if (b0 >= 0xFC)
            {
                // Copy remaining literal bytes (0-3)
                int remaining = b0 & 0x03;
                for (int i = 0; i < remaining && inPos < input.Length && outPos < output.Length; i++)
                {
                    output[outPos++] = input[inPos++];
                }
                break;
            }
            // E0..FB: Literal-only command (4+ bytes)
            else if (b0 >= 0xE0)
            {
                int literalLen = ((b0 & 0x1F) << 2) + 4;
                CopyLiterals(input, output, ref inPos, ref outPos, literalLen);
            }
            // C0..DF: 4-byte command (long match)
            else if (b0 >= 0xC0)
            {
                if (inPos + 2 >= input.Length) break;
                byte b1 = input[inPos++];
                byte b2 = input[inPos++];
                byte b3 = input[inPos++];

                int literalLen = b0 & 0x03;
                int matchLen = ((b0 & 0x0C) << 6) + b3 + 5;
                int matchOffset = ((b0 & 0x10) << 12) + (b1 << 8) + b2 + 1;

                CopyLiterals(input, output, ref inPos, ref outPos, literalLen);
                CopyMatch(output, ref outPos, matchLen, matchOffset);
            }
            // 80..BF: 3-byte command (medium match)
            else if (b0 >= 0x80)
            {
                if (inPos + 1 >= input.Length) break;
                byte b1 = input[inPos++];
                byte b2 = input[inPos++];

                int literalLen = (b1 >> 6) & 0x03;
                int matchLen = (b0 & 0x3F) + 4;
                int matchOffset = ((b1 & 0x3F) << 8) + b2 + 1;

                CopyLiterals(input, output, ref inPos, ref outPos, literalLen);
                CopyMatch(output, ref outPos, matchLen, matchOffset);
            }
            // 00..7F: 2-byte command (short match)
            else
            {
                if (inPos >= input.Length) break;
                byte b1 = input[inPos++];

                int literalLen = b0 & 0x03;
                int matchLen = ((b0 & 0x1C) >> 2) + 3;
                int matchOffset = ((b0 & 0x60) << 3) + b1 + 1;

                CopyLiterals(input, output, ref inPos, ref outPos, literalLen);
                CopyMatch(output, ref outPos, matchLen, matchOffset);
            }
        }

        return output;
    }

    private static void CopyLiterals(byte[] input, byte[] output, ref int inPos, ref int outPos, int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (inPos < input.Length && outPos < output.Length)
                output[outPos++] = input[inPos++];
        }
    }

    private static void CopyMatch(byte[] output, ref int outPos, int count, int offset)
    {
        for (int i = 0; i < count; i++)
        {
            if (outPos < output.Length)
            {
                int src = outPos - offset;
                if (src >= 0)
                    output[outPos++] = output[src];
                else
                    output[outPos++] = 0;
            }
        }
    }

    /// <summary>
    /// Skips the RefPack header if present.
    /// </summary>
    /// <param name="input">The input data.</param>
    /// <returns>The position after the header (0 if no header).</returns>
    private static int SkipHeader(byte[] input)
    {
        if (input.Length < 2)
            return 0;

        byte b0 = input[0];
        byte b1 = input[1];

        // Check for 0xFB signature at position 0: 0xFB + 3 bytes size = 4 byte header
        if (b0 == 0xFB && input.Length >= 4)
        {
            return 4;
        }

        // Standard RefPack: 0x10/0x11 + 0xFB + 3/4 bytes size
        // 0x10 0xFB = 5 byte header
        // 0x11 0xFB = 6 byte header (large files)
        if (b1 == 0xFB && (b0 & 0xFE) == 0x10 && input.Length >= 5)
        {
            return (b0 & 0x01) != 0 ? 6 : 5;
        }

        // No recognized header - data starts immediately
        return 0;
    }

    /// <summary>
    /// Checks if the data appears to be EA Madden RefPack compressed.
    /// </summary>
    /// <param name="input">The input data.</param>
    /// <returns>True if it appears to be RefPack compressed.</returns>
    public static bool IsRefPackCompressed(byte[] input)
    {
        if (input.Length < 2)
            return false;

        byte b0 = input[0];
        byte b1 = input[1];

        // Check for 0xFB signature
        if (b0 == 0xFB)
            return true;
        if (b1 == 0xFB && (b0 & 0xFE) == 0x10)
            return true;

        return false;
    }

    /// <summary>
    /// Checks if the data appears to be zlib compressed.
    /// </summary>
    /// <param name="input">The input data.</param>
    /// <returns>True if it appears to be zlib compressed.</returns>
    public static bool IsZlibCompressed(byte[] input)
    {
        if (input.Length < 2)
            return false;

        byte b0 = input[0];
        byte b1 = input[1];

        // Common zlib headers: 78 9C, 78 DA, 78 01
        return b0 == 0x78 && (b1 == 0x9C || b1 == 0xDA || b1 == 0x01);
    }

    /// <summary>
    /// Checks if the data has a TDB signature (already decompressed).
    /// </summary>
    /// <param name="input">The input data.</param>
    /// <returns>True if it has "DB" signature.</returns>
    public static bool IsTdbSignature(byte[] input)
    {
        return input.Length >= 2 && input[0] == 'D' && input[1] == 'B';
    }

    /// <summary>
    /// Checks if the data has an MMAP signature (already decompressed).
    /// </summary>
    /// <param name="input">The input data.</param>
    /// <returns>True if it has "MMAP" signature.</returns>
    public static bool IsMmapSignature(byte[] input)
    {
        return input.Length >= 4 &&
               input[0] == 'M' && input[1] == 'M' && input[2] == 'A' && input[3] == 'P';
    }
}
