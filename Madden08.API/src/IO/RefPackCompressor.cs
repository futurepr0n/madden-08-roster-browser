namespace Madden08.API.IO;

/// <summary>
/// EA RefPack/QFS LZ77 compressor.
///
/// Implements compression compatible with EAMaddenRefPack decompressor.
/// Command byte encoding:
/// - 0x00-0x7F: 2-byte command (short match, offset 1-1024, length 3-10)
/// - 0x80-0xBF: 3-byte command (medium match, offset 1-16384, length 4-67)
/// - 0xC0-0xDF: 4-byte command (long match, offset 1-131072, length 5-1028)
/// - 0xE0-0xFB: Literal-only command (4-112 bytes)
/// - 0xFC-0xFF: Stop codes (end of stream, 0-3 trailing literals)
/// </summary>
public static class RefPackCompressor
{
    // Hash table size for match finding (power of 2)
    private const int HashSize = 65536;
    private const int HashMask = HashSize - 1;

    // Match finding parameters
    private const int MinMatchLength = 3;
    private const int MaxMatchLength = 1028;
    private const int MaxOffset = 131072;

    // Command encoding limits
    private const int ShortMatchMaxLen = 10;    // 3-10
    private const int ShortMatchMaxOff = 1024;  // 1-1024
    private const int MediumMatchMaxLen = 67;   // 4-67
    private const int MediumMatchMaxOff = 16384; // 1-16384

    /// <summary>
    /// Compresses data using EA RefPack/QFS LZ77 algorithm.
    /// </summary>
    /// <param name="input">Uncompressed input data.</param>
    /// <returns>Compressed data with RefPack header.</returns>
    public static byte[] Compress(byte[] input)
    {
        if (input.Length == 0)
            return new byte[] { 0xFB, 0x00, 0x00, 0x00, 0xFC };

        var output = new List<byte>();

        // Write RefPack header: 0xFB + 3-byte big-endian decompressed size
        output.Add(0xFB);
        output.Add((byte)((input.Length >> 16) & 0xFF));
        output.Add((byte)((input.Length >> 8) & 0xFF));
        output.Add((byte)(input.Length & 0xFF));

        // Hash table for finding matches - stores positions in input
        var hashTable = new int[HashSize];
        var hashChain = new int[input.Length];
        Array.Fill(hashTable, -1);

        int pos = 0;
        var pendingLiterals = new List<byte>();

        while (pos < input.Length)
        {
            int bestMatchLen = 0;
            int bestMatchOffset = 0;

            // Try to find a match at current position
            if (pos + MinMatchLength <= input.Length)
            {
                int hash = GetHash(input, pos);
                int matchPos = hashTable[hash];

                // Search through hash chain for best match
                int searchDepth = 0;
                const int maxSearchDepth = 4096; // Limit search for performance

                while (matchPos >= 0 && searchDepth < maxSearchDepth)
                {
                    int offset = pos - matchPos;
                    if (offset > MaxOffset)
                        break;

                    // Check match length
                    int matchLen = GetMatchLength(input, matchPos, pos);

                    if (matchLen > bestMatchLen)
                    {
                        bestMatchLen = matchLen;
                        bestMatchOffset = offset;

                        // Good enough match, stop searching
                        if (matchLen >= 128)
                            break;
                    }

                    matchPos = hashChain[matchPos];
                    searchDepth++;
                }
            }

            // Decide: emit match or literal
            // Check if we can actually encode this match
            bool canEncode = false;
            if (bestMatchLen >= MinMatchLength)
            {
                // 2-byte: len 3-10, offset 1-1024
                if (bestMatchLen >= 3 && bestMatchLen <= 10 && bestMatchOffset <= 1024)
                    canEncode = true;
                // 3-byte: len 4-67, offset 1-16384
                else if (bestMatchLen >= 4 && bestMatchLen <= 67 && bestMatchOffset <= 16384)
                    canEncode = true;
                // 4-byte: len 5-1028, offset 1-131072
                else if (bestMatchLen >= 5 && bestMatchOffset <= 131072)
                    canEncode = true;
            }

            if (canEncode)
            {
                // Flush pending literals first (literals >= 4 get their own command)
                FlushLiterals(output, pendingLiterals);

                // Emit match command with up to 3 pending literals embedded
                EmitMatch(output, bestMatchLen, bestMatchOffset, pendingLiterals);

                // Update hash table for positions in the match
                for (int i = pos; i < pos + bestMatchLen && i < input.Length - 2; i++)
                {
                    UpdateHash(input, i, hashTable, hashChain);
                }

                pos += bestMatchLen;
            }
            else
            {
                // Add to pending literals
                pendingLiterals.Add(input[pos]);

                // Update hash table
                if (pos < input.Length - 2)
                {
                    UpdateHash(input, pos, hashTable, hashChain);
                }

                pos++;
            }
        }

        // Flush remaining literals and emit stop code
        EmitFinalLiterals(output, pendingLiterals);

        return output.ToArray();
    }

    private static int GetHash(byte[] data, int pos)
    {
        if (pos + 2 >= data.Length)
            return 0;

        // Simple hash of 3 bytes
        return ((data[pos] << 8) ^ (data[pos + 1] << 4) ^ data[pos + 2]) & HashMask;
    }

    private static void UpdateHash(byte[] data, int pos, int[] hashTable, int[] hashChain)
    {
        int hash = GetHash(data, pos);
        hashChain[pos] = hashTable[hash];
        hashTable[hash] = pos;
    }

    private static int GetMatchLength(byte[] data, int matchPos, int currentPos)
    {
        int maxLen = Math.Min(MaxMatchLength, data.Length - currentPos);
        // Also ensure we don't read past the end from matchPos
        maxLen = Math.Min(maxLen, data.Length - matchPos);
        int len = 0;

        while (len < maxLen && data[matchPos + len] == data[currentPos + len])
        {
            len++;
        }

        return len;
    }

    private static void FlushLiterals(List<byte> output, List<byte> literals)
    {
        while (literals.Count >= 4)
        {
            // Emit literal-only command (0xE0-0xFB range)
            // literalLen = ((b0 & 0x1F) << 2) + 4, so max is ((0x1B & 0x1F) << 2) + 4 = 112
            int count = Math.Min(literals.Count, 112);
            // Ensure count is a multiple of 4 for optimal encoding
            count = (count / 4) * 4;
            if (count < 4) count = 4;
            if (count > literals.Count) count = literals.Count;

            // b0 = 0xE0 + ((count - 4) >> 2)
            byte cmd = (byte)(0xE0 + ((count - 4) >> 2));
            output.Add(cmd);

            for (int i = 0; i < count; i++)
            {
                output.Add(literals[i]);
            }

            literals.RemoveRange(0, count);
        }
    }

    private static void EmitMatch(List<byte> output, int matchLen, int matchOffset, List<byte> literals)
    {
        // Determine how many leading literals to include in command (0-3)
        int literalCount = Math.Min(literals.Count, 3);

        // Adjust match parameters
        int offset = matchOffset - 1; // Commands use offset-1
        int len = matchLen;

        // Choose appropriate command format based on offset and length
        if (len >= 3 && len <= ShortMatchMaxLen && matchOffset <= ShortMatchMaxOff)
        {
            // 2-byte command (0x00-0x7F)
            // b0: [7:6]=offset high, [5:3]=(len-3), [2:0]=literal count, bit 7=0
            // b1: offset low
            // Decode: literalLen = b0 & 0x03, matchLen = ((b0 & 0x1C) >> 2) + 3, matchOffset = ((b0 & 0x60) << 3) + b1 + 1
            byte b0 = (byte)(((offset >> 3) & 0x60) | (((len - 3) & 0x07) << 2) | (literalCount & 0x03));
            byte b1 = (byte)(offset & 0xFF);

            output.Add(b0);
            output.Add(b1);
        }
        else if (len >= 4 && len <= MediumMatchMaxLen && matchOffset <= MediumMatchMaxOff)
        {
            // 3-byte command (0x80-0xBF)
            // b0: 0x80 | (len - 4)
            // b1: [7:6]=literal count, [5:0]=offset high
            // b2: offset low
            // Decode: literalLen = (b1 >> 6) & 0x03, matchLen = (b0 & 0x3F) + 4, matchOffset = ((b1 & 0x3F) << 8) + b2 + 1
            byte b0 = (byte)(0x80 | ((len - 4) & 0x3F));
            byte b1 = (byte)(((literalCount & 0x03) << 6) | ((offset >> 8) & 0x3F));
            byte b2 = (byte)(offset & 0xFF);

            output.Add(b0);
            output.Add(b1);
            output.Add(b2);
        }
        else
        {
            // 4-byte command (0xC0-0xDF)
            // b0: 0xC0 | [4]=offset bit 16 | [3:2]=(len-5) high bits 9-8 | [1:0]=literal count
            // b1: offset bits 15-8
            // b2: offset bits 7-0
            // b3: (len-5) low 8 bits
            // Decode: literalLen = b0 & 0x03, matchLen = ((b0 & 0x0C) << 6) + b3 + 5, matchOffset = ((b0 & 0x10) << 12) + (b1 << 8) + b2 + 1
            int lenAdjusted = len - 5;
            // High 2 bits of lenAdjusted (bits 8-9) go into b0 bits 2-3
            // Low 8 bits of lenAdjusted go into b3
            byte b0 = (byte)(0xC0 | ((offset >> 12) & 0x10) | (((lenAdjusted >> 8) & 0x03) << 2) | (literalCount & 0x03));
            byte b1 = (byte)((offset >> 8) & 0xFF);
            byte b2 = (byte)(offset & 0xFF);
            byte b3 = (byte)(lenAdjusted & 0xFF);

            output.Add(b0);
            output.Add(b1);
            output.Add(b2);
            output.Add(b3);
        }

        // Emit the literals that were included in the command
        for (int i = 0; i < literalCount; i++)
        {
            output.Add(literals[i]);
        }
        literals.RemoveRange(0, literalCount);
    }

    private static void EmitFinalLiterals(List<byte> output, List<byte> literals)
    {
        // Flush any literals >= 4 bytes using literal-only commands
        FlushLiterals(output, literals);

        // Emit stop code with remaining 0-3 literals
        // 0xFC + remaining count, followed by literal bytes
        byte stopCode = (byte)(0xFC + literals.Count);
        output.Add(stopCode);

        foreach (byte b in literals)
        {
            output.Add(b);
        }
    }
}
