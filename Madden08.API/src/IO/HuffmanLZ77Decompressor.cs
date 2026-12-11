namespace Madden08.API.IO;

/// <summary>
/// Huffman+LZ77 decompressor for EA GCMP.LIB codec 5 (COMP algo 5).
/// Used by GAMEDATA.dat, DB_TEMPLATES.dat, and UIS_LIB_*.dat files.
///
/// Algorithm: Simplified DEFLATE (RFC 1951) with differences:
/// - 1-bit block flag before each tree header (must be skipped)
/// - Tree header uses raw 4-bit code lengths (not DEFLATE's meta-Huffman RLE)
/// - 285 literal/length symbols (0x000-0x11C), 30 distance symbols
/// - End-of-block symbol at 0x100
/// - Max Huffman depth: 15 bits
/// - MSB-first bit reading (DEFLATE uses LSB-first)
/// - Symbol 284: 0 extra bits, fixed length 227 (DEFLATE: 5 extra bits, range 227-258)
///
/// Reverse-engineered from mainapp.exe via GhidraMCP:
/// - Compression_InflateLZ77 (0x0085d600) — main decode loop
/// - Audio_DecodeHuffmanLengths (0x0085c3f0) — reads 4-bit code lengths
/// - Audio_BuildHuffmanCodes (0x0085c470) — canonical Huffman code assignment
/// - Audio_TraverseHuffmanTree (0x0085c600) — builds flat decode table
/// </summary>
public static class HuffmanLZ77Decompressor
{
    private const int LitLenSymbolCount = 285;  // 0x11D: literals (0-255), end-of-block (256), lengths (257-284)
    private const int DistSymbolCount = 30;     // 0x1E: distance symbols
    private const int EndOfBlock = 256;         // 0x100
    private const int MaxHuffmanBits = 15;

    // EA GCMP.LIB length extra bits (symbols 257-284)
    // DIFFERS from standard DEFLATE: symbol 284 has 0 extra bits (fixed length 227),
    // while DEFLATE has 5 extra bits (range 227-258). EA caps max match at 227.
    // Verified from Compression_InflateLZ77 (0x0085d600): when extra_bits==0, length=0xE3 (227).
    private static readonly int[] LengthExtraBits =
    [
        0, 0, 0, 0, 0, 0, 0, 0,  // 257-264: lengths 3-10
        1, 1, 1, 1,              // 265-268: lengths 11-18
        2, 2, 2, 2,              // 269-272: lengths 19-34
        3, 3, 3, 3,              // 273-276: lengths 35-66
        4, 4, 4, 4,              // 277-280: lengths 67-130
        5, 5, 5, 0,              // 281-284: 131-226, then 227 FIXED (0 extra bits)
    ];

    private static readonly int[] LengthBase =
    [
        3, 4, 5, 6, 7, 8, 9, 10,
        11, 13, 15, 17,
        19, 23, 27, 31,
        35, 43, 51, 59,
        67, 83, 99, 115,
        131, 163, 195, 227,
    ];

    // DEFLATE-standard distance extra bits (symbols 0-29 → distances 1-32768)
    private static readonly int[] DistExtraBits =
    [
        0, 0, 0, 0, 1, 1, 2, 2,
        3, 3, 4, 4, 5, 5, 6, 6,
        7, 7, 8, 8, 9, 9, 10, 10,
        11, 11, 12, 12, 13, 13,
    ];

    private static readonly int[] DistBase =
    [
        1, 2, 3, 4, 5, 7, 9, 13,
        17, 25, 33, 49, 65, 97, 129, 193,
        257, 385, 513, 769, 1025, 1537, 2049, 3073,
        4097, 6145, 8193, 12289, 16385, 24577,
    ];

    /// <summary>
    /// Decompresses GCMP Huffman+LZ77 compressed data.
    /// </summary>
    /// <param name="input">The compressed input data.</param>
    /// <param name="expectedSize">The expected decompressed size.</param>
    /// <returns>The decompressed data.</returns>
    public static byte[] Decompress(byte[] input, int expectedSize)
    {
        var output = new byte[expectedSize];
        var reader = new BitReader(input);
        int outPos = 0;

        while (outPos < expectedSize)
        {
            // Each block starts with a 1-bit flag (similar to DEFLATE's BFINAL),
            // followed by 285 + 30 code lengths at 4 bits each.
            // Discovered empirically: without this skip, Kraft sum = 8.0 (invalid);
            // with it, Kraft sum = 1.0 (perfect Huffman tree).
            reader.ReadBits(1);

            // Read tree header: 285 + 30 code lengths at 4 bits each
            var litLenLengths = new int[LitLenSymbolCount];
            for (int i = 0; i < LitLenSymbolCount; i++)
                litLenLengths[i] = reader.ReadBits(4);

            var distLengths = new int[DistSymbolCount];
            for (int i = 0; i < DistSymbolCount; i++)
                distLengths[i] = reader.ReadBits(4);

            // Build decode tables
            var litLenTable = BuildDecodeTable(litLenLengths);
            var distTable = BuildDecodeTable(distLengths);

            // Decode symbols until end-of-block
            bool blockDone = false;
            while (!blockDone && outPos < expectedSize)
            {
                int symbol = DecodeSymbol(reader, litLenTable);

                if (symbol < EndOfBlock)
                {
                    // Literal byte
                    output[outPos++] = (byte)symbol;
                }
                else if (symbol == EndOfBlock)
                {
                    // End of block - read next tree header
                    blockDone = true;
                }
                else
                {
                    // Length+distance pair (LZ77 match)
                    // EA's game logic (Compression_InflateLZ77 at 0x0085d600):
                    //   sVar7 < 8: length = sVar7 + 3 (symbols 257-264: lengths 3-10)
                    //   extra_bits == 0: length = 227 (symbol 284 caps here)
                    //   else: length = readBits(extra) + base
                    int lengthIdx = symbol - 257;
                    if (lengthIdx < 0 || lengthIdx >= LengthBase.Length)
                        throw new InvalidDataException($"Invalid length symbol: {symbol}");

                    int length;
                    if (lengthIdx < 8)
                    {
                        length = lengthIdx + 3;
                    }
                    else if (LengthExtraBits[lengthIdx] == 0)
                    {
                        length = 227; // EA fixed max length (0xE3)
                    }
                    else
                    {
                        length = LengthBase[lengthIdx] + reader.ReadBits(LengthExtraBits[lengthIdx]);
                    }

                    int distSymbol = DecodeSymbol(reader, distTable);
                    if (distSymbol < 0 || distSymbol >= DistBase.Length)
                        throw new InvalidDataException($"Invalid distance symbol: {distSymbol}");

                    int distance = DistBase[distSymbol];
                    if (DistExtraBits[distSymbol] > 0)
                        distance += reader.ReadBits(DistExtraBits[distSymbol]);

                    // Copy from back-reference
                    int srcPos = outPos - distance;
                    if (srcPos < 0)
                        throw new InvalidDataException($"Distance {distance} exceeds output position {outPos}");

                    for (int i = 0; i < length && outPos < expectedSize; i++)
                    {
                        output[outPos++] = output[srcPos + i];
                    }
                }
            }
        }

        return output;
    }

    /// <summary>
    /// Builds a flat decode table from canonical Huffman code lengths.
    /// The table maps bit patterns to (symbol, code_length) pairs.
    /// </summary>
    private static (int Symbol, int Length)[] BuildDecodeTable(int[] codeLengths)
    {
        int maxBits = 0;
        foreach (var len in codeLengths)
            if (len > maxBits) maxBits = len;

        if (maxBits == 0)
            return [];

        // Count code lengths
        var blCount = new int[maxBits + 1];
        foreach (var len in codeLengths)
            if (len > 0) blCount[len]++;

        // Compute first code for each length (canonical Huffman, RFC 1951)
        // blCount[0] must be excluded — code length 0 means "symbol not present"
        var nextCode = new int[maxBits + 1];
        int code = 0;
        blCount[0] = 0;
        for (int bits = 1; bits <= maxBits; bits++)
        {
            code = (code + blCount[bits - 1]) << 1;
            nextCode[bits] = code;
        }

        // Assign codes to symbols
        var codes = new int[codeLengths.Length];
        var lengths = new int[codeLengths.Length];
        for (int i = 0; i < codeLengths.Length; i++)
        {
            if (codeLengths[i] > 0)
            {
                codes[i] = nextCode[codeLengths[i]]++;
                lengths[i] = codeLengths[i];
            }
        }

        // Build flat lookup table (indexed by maxBits-width bit pattern)
        int tableSize = 1 << maxBits;
        var table = new (int Symbol, int Length)[tableSize];

        // Initialize with invalid entries
        for (int i = 0; i < tableSize; i++)
            table[i] = (-1, 0);

        for (int sym = 0; sym < codeLengths.Length; sym++)
        {
            int len = lengths[sym];
            if (len == 0) continue;

            // The code is len bits wide. We need to fill all table entries
            // where the top 'len' bits match the code.
            int paddedBits = maxBits - len;
            int baseIndex = codes[sym] << paddedBits;
            int count = 1 << paddedBits;

            for (int j = 0; j < count; j++)
            {
                table[baseIndex + j] = (sym, len);
            }
        }

        return table;
    }

    /// <summary>
    /// Decodes one symbol from the bitstream using a flat decode table.
    /// </summary>
    private static int DecodeSymbol(BitReader reader, (int Symbol, int Length)[] table)
    {
        if (table.Length == 0)
            throw new InvalidDataException("Empty Huffman table");

        int maxBits = 0;
        // Find maxBits from table size
        int size = table.Length;
        while (size > 1) { size >>= 1; maxBits++; }

        // Peek maxBits from stream
        int bits = reader.PeekBits(maxBits);
        var (symbol, length) = table[bits];

        if (symbol < 0)
            throw new InvalidDataException($"Invalid Huffman code: bits={bits:X}, maxBits={maxBits}");

        // Consume only the actual code length
        reader.SkipBits(length);
        return symbol;
    }

    /// <summary>
    /// MSB-first bit reader for the compressed stream.
    /// EA's Huffman codec reads bits MSB-first (big-endian bit order).
    /// </summary>
    private sealed class BitReader
    {
        private readonly byte[] _data;
        private int _bytePos;
        private int _bitBuf;
        private int _bitsAvail;

        public BitReader(byte[] data)
        {
            _data = data;
            _bytePos = 0;
            _bitBuf = 0;
            _bitsAvail = 0;
        }

        /// <summary>
        /// Ensures at least N bits are available in the bit buffer.
        /// </summary>
        private void EnsureBits(int count)
        {
            while (_bitsAvail < count)
            {
                if (_bytePos < _data.Length)
                {
                    _bitBuf = (_bitBuf << 8) | _data[_bytePos++];
                    _bitsAvail += 8;
                }
                else
                {
                    // Pad with zeros at end of stream
                    _bitBuf <<= 8;
                    _bitsAvail += 8;
                }
            }
        }

        /// <summary>
        /// Reads N bits from the stream (MSB-first).
        /// </summary>
        public int ReadBits(int count)
        {
            if (count == 0) return 0;
            EnsureBits(count);
            _bitsAvail -= count;
            return (_bitBuf >> _bitsAvail) & ((1 << count) - 1);
        }

        /// <summary>
        /// Peeks N bits from the stream without consuming them.
        /// </summary>
        public int PeekBits(int count)
        {
            if (count == 0) return 0;
            EnsureBits(count);
            return (_bitBuf >> (_bitsAvail - count)) & ((1 << count) - 1);
        }

        /// <summary>
        /// Skips N bits in the stream.
        /// </summary>
        public void SkipBits(int count)
        {
            EnsureBits(count);
            _bitsAvail -= count;
        }
    }
}
