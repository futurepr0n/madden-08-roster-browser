// Madden 08 Diagnostics Tool
// Usage:
//   dotnet run                  - Explore franchise file playbook tables
//   dotnet run -- terf          - Explore TERF archives (DB_TEMPLATES.dat)
//   dotnet run -- testfix       - Test TERF write fix
//   dotnet run -- testcomp      - Test RefPack compression roundtrip
//   dotnet run -- verify        - Verify HuffmanLZ77 + Silence decompressor against QuickBMS reference
//   dotnet run -- analyze       - Deep analysis of compressed stream format
//   dotnet run -- trace         - Block-by-block trace of failing modded entries

using Madden08.API;
using Madden08.API.IO;

// Block-by-block trace of failing entries: dotnet run -- trace
if (args.Length > 0 && args[0].Equals("trace", StringComparison.OrdinalIgnoreCase))
{
    var basePath = @"C:\Users\Mark\Development\fatboy-football";
    var moddedDat = Path.Combine(basePath, "tools", "madden-08-roster-browser", "Madden08.Server", "samples", "modded", "GAMEDATA.dat");
    var moddedRef = Path.Combine(basePath, "tools", "quickoutput", "GAMEDATA_modded");

    Console.WriteLine("=== Block-by-Block Trace of Failing Modded Entries ===\n");

    var (entries, dataStart) = TerfReader.ReadMetadataOnly(moddedDat);
    using var fs = File.OpenRead(moddedDat);
    using var rd = new BinaryReader(fs);

    // Failing entries from verify run
    int[] failingEntries = [8, 11, 24, 33, 40, 44, 47, 51, 57, 60, 71, 77, 78];

    foreach (int idx in failingEntries)
    {
        var entry = entries[idx];
        if (entry.Algo != 5) continue;

        rd.BaseStream.Seek(dataStart + entry.Offset, SeekOrigin.Begin);
        var rawData = rd.ReadBytes(entry.Size);
        var refFile = Path.Combine(moddedRef, $"{idx:x8}.dat");
        if (!File.Exists(refFile)) continue;
        var refData = File.ReadAllBytes(refFile);

        Console.WriteLine($"--- Entry {idx}: compSize={rawData.Length}, decompSize={entry.DecompressedSize}, refSize={refData.Length} ---");

        // Instrumented block-by-block decompression
        int bytePos = 0, bitBuf = 0, bitsAvail = 0;
        int outPos = 0;
        var output = new byte[entry.DecompressedSize];

        int LocalReadBits(int n)
        {
            while (bitsAvail < n)
            {
                bitBuf = (bitBuf << 8) | (bytePos < rawData.Length ? rawData[bytePos++] : 0);
                bitsAvail += 8;
            }
            bitsAvail -= n;
            return (bitBuf >> bitsAvail) & ((1 << n) - 1);
        }

        int LocalPeekBits(int n)
        {
            while (bitsAvail < n)
            {
                bitBuf = (bitBuf << 8) | (bytePos < rawData.Length ? rawData[bytePos++] : 0);
                bitsAvail += 8;
            }
            return (bitBuf >> (bitsAvail - n)) & ((1 << n) - 1);
        }

        void LocalSkipBits(int n)
        {
            while (bitsAvail < n)
            {
                bitBuf = (bitBuf << 8) | (bytePos < rawData.Length ? rawData[bytePos++] : 0);
                bitsAvail += 8;
            }
            bitsAvail -= n;
        }

        // Length/distance tables (same as decompressor)
        int[] lenExtra = [0,0,0,0,0,0,0,0, 1,1,1,1, 2,2,2,2, 3,3,3,3, 4,4,4,4, 5,5,5,5];
        int[] lenBase = [3,4,5,6,7,8,9,10, 11,13,15,17, 19,23,27,31, 35,43,51,59, 67,83,99,115, 131,163,195,227];
        int[] distExtra = [0,0,0,0,1,1,2,2, 3,3,4,4,5,5,6,6, 7,7,8,8,9,9,10,10, 11,11,12,12,13,13];
        int[] distBase = [1,2,3,4,5,7,9,13, 17,25,33,49,65,97,129,193, 257,385,513,769,1025,1537,2049,3073, 4097,6145,8193,12289,16385,24577];

        (int Sym, int Len)[] BuildTable(int[] codeLens)
        {
            int maxB = 0;
            foreach (var l in codeLens) if (l > maxB) maxB = l;
            if (maxB == 0) return [];
            var blCount = new int[maxB + 1];
            foreach (var l in codeLens) if (l > 0) blCount[l]++;
            var nextCode = new int[maxB + 1];
            int code = 0;
            blCount[0] = 0;
            for (int b = 1; b <= maxB; b++)
            {
                code = (code + blCount[b - 1]) << 1;
                nextCode[b] = code;
            }
            var codes = new int[codeLens.Length];
            var lens = new int[codeLens.Length];
            for (int i = 0; i < codeLens.Length; i++)
                if (codeLens[i] > 0) { codes[i] = nextCode[codeLens[i]]++; lens[i] = codeLens[i]; }
            int tableSize = 1 << maxB;
            var tbl = new (int, int)[tableSize];
            for (int i = 0; i < tableSize; i++) tbl[i] = (-1, 0);
            for (int s = 0; s < codeLens.Length; s++)
            {
                if (lens[s] == 0) continue;
                int pad = maxB - lens[s];
                int baseIdx = codes[s] << pad;
                int cnt = 1 << pad;
                for (int j = 0; j < cnt; j++) tbl[baseIdx + j] = (s, lens[s]);
            }
            return tbl;
        }

        int DecodeSym((int Sym, int Len)[] table)
        {
            int maxB = 0;
            int sz = table.Length;
            while (sz > 1) { sz >>= 1; maxB++; }
            int bits = LocalPeekBits(maxB);
            var (sym, len) = table[bits];
            if (sym < 0) throw new Exception($"Invalid Huffman code: bits={bits:X}, maxBits={maxB}");
            LocalSkipBits(len);
            return sym;
        }

        int blockNum = 0;
        bool foundFirstMismatch = false;
        int firstMismatchBlock = -1;

        try
        {
            while (outPos < entry.DecompressedSize)
            {
                int blockStartOut = outPos;
                int blockStartByte = bytePos;
                int blockStartBitsAvail = bitsAvail;

                int flag = LocalReadBits(1);
                var litLens = new int[285];
                for (int i = 0; i < 285; i++) litLens[i] = LocalReadBits(4);
                var dstLens = new int[30];
                for (int i = 0; i < 30; i++) dstLens[i] = LocalReadBits(4);

                // Kraft check
                var blc = new int[16];
                int mx = 0;
                foreach (var cl in litLens) { blc[cl]++; if (cl > mx) mx = cl; }
                double kraft = 0;
                for (int c = 1; c <= mx; c++) kraft += blc[c] / Math.Pow(2, c);

                var litTable = BuildTable(litLens);
                var dstTable = BuildTable(dstLens);

                int symbolCount = 0;
                int literalCount = 0;
                int matchCount = 0;
                int maxMatchLen = 0;
                int maxDist = 0;

                bool blockDone = false;
                while (!blockDone && outPos < entry.DecompressedSize)
                {
                    int sym = DecodeSym(litTable);
                    symbolCount++;

                    if (sym < 256)
                    {
                        output[outPos++] = (byte)sym;
                        literalCount++;
                    }
                    else if (sym == 256)
                    {
                        blockDone = true;
                    }
                    else
                    {
                        matchCount++;
                        int li = sym - 257;
                        int length = lenBase[li] + (lenExtra[li] > 0 ? LocalReadBits(lenExtra[li]) : 0);
                        int ds = DecodeSym(dstTable);
                        int dist = distBase[ds] + (distExtra[ds] > 0 ? LocalReadBits(distExtra[ds]) : 0);

                        if (length > maxMatchLen) maxMatchLen = length;
                        if (dist > maxDist) maxDist = dist;

                        int src = outPos - dist;
                        for (int i = 0; i < length && outPos < entry.DecompressedSize; i++)
                            output[outPos++] = output[src + i];
                    }
                }

                // Check this block's output against reference
                int blockEndOut = outPos;
                int firstDiff = -1;
                int diffCount = 0;
                int checkEnd = Math.Min(blockEndOut, refData.Length);
                for (int j = blockStartOut; j < checkEnd; j++)
                {
                    if (output[j] != refData[j])
                    {
                        if (firstDiff == -1) firstDiff = j;
                        diffCount++;
                    }
                }

                bool hasDiff = diffCount > 0;
                if (hasDiff && !foundFirstMismatch)
                {
                    foundFirstMismatch = true;
                    firstMismatchBlock = blockNum;
                }

                // Only print blocks around the first mismatch or every 5th block for context
                bool print = !foundFirstMismatch || blockNum <= firstMismatchBlock + 2;
                if (blockNum < 3 || hasDiff || print)
                {
                    string marker = hasDiff ? " <<< MISMATCH" : "";
                    Console.WriteLine($"  Block {blockNum}: flag={flag}, outRange=[0x{blockStartOut:X}..0x{blockEndOut:X}] ({blockEndOut - blockStartOut} bytes), " +
                        $"syms={symbolCount} (lit={literalCount}, match={matchCount}), maxLen={maxMatchLen}, maxDist={maxDist}, " +
                        $"Kraft={kraft:F4}, inputByte={blockStartByte}, bitsAvailAtStart={blockStartBitsAvail}{marker}");

                    if (hasDiff)
                    {
                        Console.WriteLine($"           First diff at 0x{firstDiff:X}: ours=0x{output[firstDiff]:X2}, ref=0x{refData[firstDiff]:X2}, total diffs={diffCount}");
                        // Show context around first diff
                        int ctx = Math.Max(0, firstDiff - 4);
                        Console.Write($"           Ours [{ctx:X}]: ");
                        for (int j = ctx; j < Math.Min(ctx + 16, output.Length); j++)
                            Console.Write($"{output[j]:X2} ");
                        Console.WriteLine();
                        Console.Write($"           Ref  [{ctx:X}]: ");
                        for (int j = ctx; j < Math.Min(ctx + 16, refData.Length); j++)
                            Console.Write($"{refData[j]:X2} ");
                        Console.WriteLine();
                    }
                }

                blockNum++;

                // Stop after finding the first mismatch block + 1 more
                if (foundFirstMismatch && blockNum > firstMismatchBlock + 2)
                    break;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  EXCEPTION at block {blockNum}, outPos=0x{outPos:X}: {ex.Message}");
        }

        Console.WriteLine($"  Total: {blockNum} blocks traced, first mismatch in block {firstMismatchBlock}");
        Console.WriteLine();

        // Only trace first 3 entries in detail
        if (idx == failingEntries[2]) break;
    }

    // Symbol-level trace: find exact divergence point in entry 8
    Console.WriteLine("\n=== Symbol-Level Trace: Entry 8 Block 1 ===\n");
    {
        int testIdx = 8;
        var entry = entries[testIdx];
        rd.BaseStream.Seek(dataStart + entry.Offset, SeekOrigin.Begin);
        var rawData = rd.ReadBytes(entry.Size);
        var refFile = Path.Combine(moddedRef, $"{testIdx:x8}.dat");
        var refData = File.ReadAllBytes(refFile);

        int bytePos = 0, bitBuf = 0, bitsAvail = 0;
        int outPos = 0;
        var output = new byte[entry.DecompressedSize];

        int LocalReadBits(int n)
        {
            while (bitsAvail < n)
            {
                bitBuf = (bitBuf << 8) | (bytePos < rawData.Length ? rawData[bytePos++] : 0);
                bitsAvail += 8;
            }
            bitsAvail -= n;
            return (bitBuf >> bitsAvail) & ((1 << n) - 1);
        }

        int LocalPeekBits(int n)
        {
            while (bitsAvail < n)
            {
                bitBuf = (bitBuf << 8) | (bytePos < rawData.Length ? rawData[bytePos++] : 0);
                bitsAvail += 8;
            }
            return (bitBuf >> (bitsAvail - n)) & ((1 << n) - 1);
        }

        void LocalSkipBits(int n)
        {
            while (bitsAvail < n)
            {
                bitBuf = (bitBuf << 8) | (bytePos < rawData.Length ? rawData[bytePos++] : 0);
                bitsAvail += 8;
            }
            bitsAvail -= n;
        }

        int[] lenExtra = [0,0,0,0,0,0,0,0, 1,1,1,1, 2,2,2,2, 3,3,3,3, 4,4,4,4, 5,5,5,5];
        int[] lenBase2 = [3,4,5,6,7,8,9,10, 11,13,15,17, 19,23,27,31, 35,43,51,59, 67,83,99,115, 131,163,195,227];
        int[] distExtra = [0,0,0,0,1,1,2,2, 3,3,4,4,5,5,6,6, 7,7,8,8,9,9,10,10, 11,11,12,12,13,13];
        int[] distBase2 = [1,2,3,4,5,7,9,13, 17,25,33,49,65,97,129,193, 257,385,513,769,1025,1537,2049,3073, 4097,6145,8193,12289,16385,24577];

        (int Sym, int Len)[] BuildTable(int[] codeLens)
        {
            int maxB = 0;
            foreach (var l in codeLens) if (l > maxB) maxB = l;
            if (maxB == 0) return [];
            var blCount = new int[maxB + 1];
            foreach (var l in codeLens) if (l > 0) blCount[l]++;
            var nextCode = new int[maxB + 1];
            int code = 0;
            blCount[0] = 0;
            for (int b = 1; b <= maxB; b++)
            {
                code = (code + blCount[b - 1]) << 1;
                nextCode[b] = code;
            }
            var codes = new int[codeLens.Length];
            var lens = new int[codeLens.Length];
            for (int i = 0; i < codeLens.Length; i++)
                if (codeLens[i] > 0) { codes[i] = nextCode[codeLens[i]]++; lens[i] = codeLens[i]; }
            int tableSize = 1 << maxB;
            var tbl = new (int, int)[tableSize];
            for (int i = 0; i < tableSize; i++) tbl[i] = (-1, 0);
            for (int s = 0; s < codeLens.Length; s++)
            {
                if (lens[s] == 0) continue;
                int pad = maxB - lens[s];
                int baseIdx = codes[s] << pad;
                int cnt = 1 << pad;
                for (int j = 0; j < cnt; j++) tbl[baseIdx + j] = (s, lens[s]);
            }
            return tbl;
        }

        int DecodeSym((int Sym, int Len)[] table)
        {
            int maxB = 0;
            int sz = table.Length;
            while (sz > 1) { sz >>= 1; maxB++; }
            int bits = LocalPeekBits(maxB);
            var (sym, len) = table[bits];
            if (sym < 0) throw new Exception($"Invalid Huffman code");
            LocalSkipBits(len);
            return sym;
        }

        // Decode block 0 first (known correct)
        LocalReadBits(1); // flag
        var ll0 = new int[285]; for (int i = 0; i < 285; i++) ll0[i] = LocalReadBits(4);
        var dl0 = new int[30]; for (int i = 0; i < 30; i++) dl0[i] = LocalReadBits(4);
        var lt0 = BuildTable(ll0); var dt0 = BuildTable(dl0);
        bool b0done = false;
        while (!b0done && outPos < entry.DecompressedSize)
        {
            int sym = DecodeSym(lt0);
            if (sym < 256) output[outPos++] = (byte)sym;
            else if (sym == 256) b0done = true;
            else
            {
                int li = sym - 257;
                int length = lenBase2[li] + (lenExtra[li] > 0 ? LocalReadBits(lenExtra[li]) : 0);
                int ds = DecodeSym(dt0);
                int dist = distBase2[ds] + (distExtra[ds] > 0 ? LocalReadBits(distExtra[ds]) : 0);
                int src = outPos - dist;
                for (int i = 0; i < length && outPos < entry.DecompressedSize; i++)
                    output[outPos++] = output[src + i];
            }
        }

        int block0End = outPos;
        Console.WriteLine($"Block 0 done: outPos=0x{outPos:X}, bitsAvail={bitsAvail}");

        // Verify block 0 is correct
        bool block0OK = true;
        for (int j = 0; j < block0End; j++)
        {
            if (output[j] != refData[j]) { block0OK = false; Console.WriteLine($"  Block 0 mismatch at 0x{j:X}!"); break; }
        }
        Console.WriteLine($"Block 0 match: {block0OK}");

        // Now decode block 1 with symbol-level tracing
        int targetOffset = 0x14E3C; // First mismatch from earlier trace
        Console.WriteLine($"\nDecoding block 1, target mismatch at 0x{targetOffset:X}...");

        LocalReadBits(1); // flag
        var ll1 = new int[285]; for (int i = 0; i < 285; i++) ll1[i] = LocalReadBits(4);
        var dl1 = new int[30]; for (int i = 0; i < 30; i++) dl1[i] = LocalReadBits(4);
        var lt1 = BuildTable(ll1); var dt1 = BuildTable(dl1);

        // Ring buffer for last N operations
        const int traceSize = 20;
        var trace = new (string desc, int outPos, int bytePos, int bitsAvail)[traceSize];
        int traceIdx = 0;

        bool b1done = false;
        int symNum = 0;
        while (!b1done && outPos < entry.DecompressedSize)
        {
            int preOutPos = outPos;
            int preByte = bytePos;
            int preBits = bitsAvail;

            int sym = DecodeSym(lt1);
            symNum++;

            if (sym < 256)
            {
                output[outPos++] = (byte)sym;
                trace[traceIdx % traceSize] = ($"LIT 0x{sym:X2}", preOutPos, preByte, preBits);
                traceIdx++;
            }
            else if (sym == 256)
            {
                b1done = true;
                trace[traceIdx % traceSize] = ($"EOB", preOutPos, preByte, preBits);
                traceIdx++;
            }
            else
            {
                int li = sym - 257;
                int length = lenBase2[li] + (lenExtra[li] > 0 ? LocalReadBits(lenExtra[li]) : 0);
                int ds = DecodeSym(dt1);
                int dist = distBase2[ds] + (distExtra[ds] > 0 ? LocalReadBits(distExtra[ds]) : 0);
                int src = outPos - dist;
                trace[traceIdx % traceSize] = ($"MATCH sym={sym} len={length} dist={dist} src=0x{src:X}", preOutPos, preByte, preBits);
                traceIdx++;
                for (int i = 0; i < length && outPos < entry.DecompressedSize; i++)
                    output[outPos++] = output[src + i];
            }

            // Check for first mismatch
            if (preOutPos <= targetOffset && outPos > targetOffset)
            {
                Console.WriteLine($"\n  Symbol #{symNum} spans the mismatch point (outPos 0x{preOutPos:X} -> 0x{outPos:X})");
                Console.WriteLine($"\n  Last {Math.Min(traceSize, traceIdx)} operations:");
                int start = Math.Max(0, traceIdx - traceSize);
                for (int j = start; j < traceIdx; j++)
                {
                    var t = trace[j % traceSize];
                    string marker = (t.outPos <= targetOffset && t.outPos + 300 >= targetOffset) ? " <<<" : "";
                    Console.WriteLine($"    [{j - start,3}] @0x{t.outPos:X5} (inp={t.bytePos}, bits={t.bitsAvail}): {t.desc}{marker}");
                }

                // Show what we produced vs reference around the mismatch
                Console.WriteLine($"\n  Output around 0x{targetOffset:X}:");
                int ctx = Math.Max(0, targetOffset - 8);
                Console.Write($"    Ours [{ctx:X}]: ");
                for (int j = ctx; j < Math.Min(ctx + 24, output.Length); j++)
                    Console.Write($"{output[j]:X2} ");
                Console.WriteLine();
                Console.Write($"    Ref  [{ctx:X}]: ");
                for (int j = ctx; j < Math.Min(ctx + 24, refData.Length); j++)
                    Console.Write($"{refData[j]:X2} ");
                Console.WriteLine();

                // Find actual first mismatch
                int firstActualDiff = -1;
                for (int j = block0End; j < Math.Min(outPos, refData.Length); j++)
                {
                    if (output[j] != refData[j]) { firstActualDiff = j; break; }
                }
                if (firstActualDiff >= 0)
                {
                    Console.WriteLine($"\n  Actual first block-1 mismatch at 0x{firstActualDiff:X}");
                    ctx = Math.Max(block0End, firstActualDiff - 8);
                    Console.Write($"    Ours [{ctx:X}]: ");
                    for (int j = ctx; j < Math.Min(ctx + 24, output.Length); j++)
                        Console.Write($"{output[j]:X2} ");
                    Console.WriteLine();
                    Console.Write($"    Ref  [{ctx:X}]: ");
                    for (int j = ctx; j < Math.Min(ctx + 24, refData.Length); j++)
                        Console.Write($"{refData[j]:X2} ");
                    Console.WriteLine();
                }

                break;
            }
        }
    }

    // Test hypothesis: symbol 284 (idx 27) has 0 extra bits, fixed length 227
    Console.WriteLine("\n=== Testing Symbol 284 Hypothesis: extra_bits=0, length=227 fixed ===\n");
    {
        int[] lenExtraFixed = [0,0,0,0,0,0,0,0, 1,1,1,1, 2,2,2,2, 3,3,3,3, 4,4,4,4, 5,5,5,0]; // LAST ENTRY: 0 instead of 5
        int[] lenBaseFixed = [3,4,5,6,7,8,9,10, 11,13,15,17, 19,23,27,31, 35,43,51,59, 67,83,99,115, 131,163,195,227];

        int[] distExtraH = [0,0,0,0,1,1,2,2, 3,3,4,4,5,5,6,6, 7,7,8,8,9,9,10,10, 11,11,12,12,13,13];
        int[] distBaseH = [1,2,3,4,5,7,9,13, 17,25,33,49,65,97,129,193, 257,385,513,769,1025,1537,2049,3073, 4097,6145,8193,12289,16385,24577];

        // Test all 16 failing entries
        int[] testEntries = [8, 11, 24, 33, 40, 44, 47, 51, 57, 60, 71, 77, 78];
        int passCount = 0, failCount = 0;

        foreach (int idx in testEntries)
        {
            var entry = entries[idx];
            if (entry.Algo != 5) continue;

            rd.BaseStream.Seek(dataStart + entry.Offset, SeekOrigin.Begin);
            var rawData = rd.ReadBytes(entry.Size);
            var refFile = Path.Combine(moddedRef, $"{idx:x8}.dat");
            if (!File.Exists(refFile)) continue;
            var refData = File.ReadAllBytes(refFile);

            int bytePos = 0, bitBuf = 0, bitsAvail = 0;
            int outPos = 0;
            var output = new byte[entry.DecompressedSize];

            int LR(int n)
            {
                while (bitsAvail < n) { bitBuf = (bitBuf << 8) | (bytePos < rawData.Length ? rawData[bytePos++] : 0); bitsAvail += 8; }
                bitsAvail -= n;
                return (bitBuf >> bitsAvail) & ((1 << n) - 1);
            }
            int LP(int n)
            {
                while (bitsAvail < n) { bitBuf = (bitBuf << 8) | (bytePos < rawData.Length ? rawData[bytePos++] : 0); bitsAvail += 8; }
                return (bitBuf >> (bitsAvail - n)) & ((1 << n) - 1);
            }
            void LS(int n)
            {
                while (bitsAvail < n) { bitBuf = (bitBuf << 8) | (bytePos < rawData.Length ? rawData[bytePos++] : 0); bitsAvail += 8; }
                bitsAvail -= n;
            }

            (int Sym, int Len)[] BT(int[] codeLens)
            {
                int maxB = 0;
                foreach (var l in codeLens) if (l > maxB) maxB = l;
                if (maxB == 0) return [];
                var blCount = new int[maxB + 1];
                foreach (var l in codeLens) if (l > 0) blCount[l]++;
                var nextCode = new int[maxB + 1];
                int code = 0; blCount[0] = 0;
                for (int b = 1; b <= maxB; b++) { code = (code + blCount[b - 1]) << 1; nextCode[b] = code; }
                var codes = new int[codeLens.Length]; var lens = new int[codeLens.Length];
                for (int i = 0; i < codeLens.Length; i++) if (codeLens[i] > 0) { codes[i] = nextCode[codeLens[i]]++; lens[i] = codeLens[i]; }
                int tableSize = 1 << maxB;
                var tbl = new (int, int)[tableSize];
                for (int i = 0; i < tableSize; i++) tbl[i] = (-1, 0);
                for (int s = 0; s < codeLens.Length; s++)
                {
                    if (lens[s] == 0) continue;
                    int pad = maxB - lens[s]; int baseIdx = codes[s] << pad; int cnt = 1 << pad;
                    for (int j = 0; j < cnt; j++) tbl[baseIdx + j] = (s, lens[s]);
                }
                return tbl;
            }

            int DS((int Sym, int Len)[] table)
            {
                int maxB = 0; int sz = table.Length; while (sz > 1) { sz >>= 1; maxB++; }
                int bits = LP(maxB); var (sym, len) = table[bits];
                if (sym < 0) throw new Exception("Invalid Huffman");
                LS(len); return sym;
            }

            bool success = true;
            try
            {
                while (outPos < entry.DecompressedSize)
                {
                    LR(1); // block flag
                    var ll = new int[285]; for (int i = 0; i < 285; i++) ll[i] = LR(4);
                    var dl = new int[30]; for (int i = 0; i < 30; i++) dl[i] = LR(4);
                    var lt = BT(ll); var dt = BT(dl);

                    bool blockDone = false;
                    while (!blockDone && outPos < entry.DecompressedSize)
                    {
                        int sym = DS(lt);
                        if (sym < 256) output[outPos++] = (byte)sym;
                        else if (sym == 256) blockDone = true;
                        else
                        {
                            int li = sym - 257;
                            int length;
                            if (li < 8)
                                length = li + 3; // match game logic: sVar7 + 3
                            else if (lenExtraFixed[li] == 0)
                                length = 227; // match game logic: fixed 0xE3
                            else
                                length = lenBaseFixed[li] + LR(lenExtraFixed[li]);

                            int ds = DS(dt);
                            int dist;
                            if (ds < 4)
                                dist = ds + 1;
                            else
                                dist = distBaseH[ds] + LR(distExtraH[ds]);

                            int src = outPos - dist;
                            for (int i = 0; i < length && outPos < entry.DecompressedSize; i++)
                                output[outPos++] = output[src + i];
                        }
                    }
                }
            }
            catch (Exception ex) { success = false; Console.WriteLine($"  Entry {idx}: EXCEPTION: {ex.Message}"); }

            if (success)
            {
                bool sizeMatch = output.Length == refData.Length;
                if (!sizeMatch)
                {
                    Console.WriteLine($"  Entry {idx}: SIZE MISMATCH ours={output.Length} ref={refData.Length}");
                    failCount++;
                }
                else
                {
                    int firstDiff = -1; int diffs = 0;
                    for (int j = 0; j < output.Length; j++)
                        if (output[j] != refData[j]) { if (firstDiff == -1) firstDiff = j; diffs++; }
                    if (diffs == 0)
                    {
                        Console.WriteLine($"  Entry {idx}: PERFECT MATCH!");
                        passCount++;
                    }
                    else
                    {
                        Console.WriteLine($"  Entry {idx}: {diffs} mismatches, first at 0x{firstDiff:X}");
                        failCount++;
                    }
                }
            }
            else failCount++;
        }

        Console.WriteLine($"\n  Result: {passCount} passed, {failCount} failed of {passCount + failCount}");
        if (passCount > 0 && failCount == 0)
            Console.WriteLine("  >>> HYPOTHESIS CONFIRMED: Symbol 284 has 0 extra bits, fixed length 227! <<<");
    }

    // Now test byte-alignment hypothesis on entry 8
    Console.WriteLine("\n=== Byte-Alignment Hypothesis Test (Entry 8) ===\n");
    {
        int testIdx = 8;
        var entry = entries[testIdx];
        rd.BaseStream.Seek(dataStart + entry.Offset, SeekOrigin.Begin);
        var rawData = rd.ReadBytes(entry.Size);
        var refFile = Path.Combine(moddedRef, $"{testIdx:x8}.dat");
        var refData = File.ReadAllBytes(refFile);

        // Test: decompress with byte-alignment between blocks
        int bytePos = 0, bitBuf = 0, bitsAvail = 0;
        int outPos = 0;
        var output = new byte[entry.DecompressedSize];

        int LocalReadBits(int n)
        {
            while (bitsAvail < n)
            {
                bitBuf = (bitBuf << 8) | (bytePos < rawData.Length ? rawData[bytePos++] : 0);
                bitsAvail += 8;
            }
            bitsAvail -= n;
            return (bitBuf >> bitsAvail) & ((1 << n) - 1);
        }

        int LocalPeekBits(int n)
        {
            while (bitsAvail < n)
            {
                bitBuf = (bitBuf << 8) | (bytePos < rawData.Length ? rawData[bytePos++] : 0);
                bitsAvail += 8;
            }
            return (bitBuf >> (bitsAvail - n)) & ((1 << n) - 1);
        }

        void LocalSkipBits(int n)
        {
            while (bitsAvail < n)
            {
                bitBuf = (bitBuf << 8) | (bytePos < rawData.Length ? rawData[bytePos++] : 0);
                bitsAvail += 8;
            }
            bitsAvail -= n;
        }

        int[] lenExtra = [0,0,0,0,0,0,0,0, 1,1,1,1, 2,2,2,2, 3,3,3,3, 4,4,4,4, 5,5,5,5];
        int[] lenBase = [3,4,5,6,7,8,9,10, 11,13,15,17, 19,23,27,31, 35,43,51,59, 67,83,99,115, 131,163,195,227];
        int[] distExtra = [0,0,0,0,1,1,2,2, 3,3,4,4,5,5,6,6, 7,7,8,8,9,9,10,10, 11,11,12,12,13,13];
        int[] distBase = [1,2,3,4,5,7,9,13, 17,25,33,49,65,97,129,193, 257,385,513,769,1025,1537,2049,3073, 4097,6145,8193,12289,16385,24577];

        (int Sym, int Len)[] BuildTable(int[] codeLens)
        {
            int maxB = 0;
            foreach (var l in codeLens) if (l > maxB) maxB = l;
            if (maxB == 0) return [];
            var blCount = new int[maxB + 1];
            foreach (var l in codeLens) if (l > 0) blCount[l]++;
            var nextCode = new int[maxB + 1];
            int code = 0;
            blCount[0] = 0;
            for (int b = 1; b <= maxB; b++)
            {
                code = (code + blCount[b - 1]) << 1;
                nextCode[b] = code;
            }
            var codes = new int[codeLens.Length];
            var lens = new int[codeLens.Length];
            for (int i = 0; i < codeLens.Length; i++)
                if (codeLens[i] > 0) { codes[i] = nextCode[codeLens[i]]++; lens[i] = codeLens[i]; }
            int tableSize = 1 << maxB;
            var tbl = new (int, int)[tableSize];
            for (int i = 0; i < tableSize; i++) tbl[i] = (-1, 0);
            for (int s = 0; s < codeLens.Length; s++)
            {
                if (lens[s] == 0) continue;
                int pad = maxB - lens[s];
                int baseIdx = codes[s] << pad;
                int cnt = 1 << pad;
                for (int j = 0; j < cnt; j++) tbl[baseIdx + j] = (s, lens[s]);
            }
            return tbl;
        }

        int DecodeSym((int Sym, int Len)[] table)
        {
            int maxB = 0;
            int sz = table.Length;
            while (sz > 1) { sz >>= 1; maxB++; }
            int bits = LocalPeekBits(maxB);
            var (sym, len) = table[bits];
            if (sym < 0) throw new Exception($"Invalid Huffman code: bits={bits:X}, maxBits={maxB}");
            LocalSkipBits(len);
            return sym;
        }

        int blockNum = 0;
        bool success = true;
        try
        {
            while (outPos < entry.DecompressedSize)
            {
                // BYTE-ALIGN: skip remaining bits in current byte
                if (bitsAvail > 0 && bitsAvail % 8 != 0)
                {
                    int skipBits = bitsAvail % 8;
                    Console.WriteLine($"  Block {blockNum}: byte-aligning, skipping {skipBits} bits (bitsAvail was {bitsAvail})");
                    bitsAvail -= skipBits;
                }

                int flag = LocalReadBits(1);
                var litLens = new int[285];
                for (int i = 0; i < 285; i++) litLens[i] = LocalReadBits(4);
                var dstLens = new int[30];
                for (int i = 0; i < 30; i++) dstLens[i] = LocalReadBits(4);

                var litTable = BuildTable(litLens);
                var dstTable = BuildTable(dstLens);

                bool blockDone = false;
                while (!blockDone && outPos < entry.DecompressedSize)
                {
                    int sym = DecodeSym(litTable);
                    if (sym < 256) output[outPos++] = (byte)sym;
                    else if (sym == 256) blockDone = true;
                    else
                    {
                        int li = sym - 257;
                        int length = lenBase[li] + (lenExtra[li] > 0 ? LocalReadBits(lenExtra[li]) : 0);
                        int ds = DecodeSym(dstTable);
                        int dist = distBase[ds] + (distExtra[ds] > 0 ? LocalReadBits(distExtra[ds]) : 0);
                        int src = outPos - dist;
                        for (int i = 0; i < length && outPos < entry.DecompressedSize; i++)
                            output[outPos++] = output[src + i];
                    }
                }
                blockNum++;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  EXCEPTION: {ex.Message}");
            success = false;
        }

        if (success)
        {
            int firstDiff = -1;
            int diffs = 0;
            for (int j = 0; j < Math.Min(output.Length, refData.Length); j++)
            {
                if (output[j] != refData[j]) { if (firstDiff == -1) firstDiff = j; diffs++; }
            }
            if (diffs == 0)
                Console.WriteLine($"  BYTE-ALIGNED: PERFECT MATCH! {output.Length} bytes");
            else
                Console.WriteLine($"  BYTE-ALIGNED: {diffs} mismatches, first at 0x{firstDiff:X}");
        }

        // Also test: skip to next byte boundary BEFORE the 1-bit flag
        Console.WriteLine("\n  --- Test: Various bit-skip amounts between blocks ---");
        for (int skipAmount = 0; skipAmount <= 8; skipAmount++)
        {
            bytePos = 0; bitBuf = 0; bitsAvail = 0;
            outPos = 0;
            Array.Clear(output);
            blockNum = 0;
            success = true;

            try
            {
                while (outPos < entry.DecompressedSize)
                {
                    // Skip some bits between blocks (except first block)
                    if (blockNum > 0 && skipAmount > 0)
                    {
                        if (skipAmount == 8)
                        {
                            // Full byte-align: skip remaining partial byte bits
                            int skip = bitsAvail % 8;
                            if (skip > 0) LocalReadBits(skip);
                        }
                        else
                        {
                            // Skip fixed number of bits
                            LocalReadBits(skipAmount);
                        }
                    }

                    int flag = LocalReadBits(1);
                    var litLens2 = new int[285];
                    for (int i = 0; i < 285; i++) litLens2[i] = LocalReadBits(4);
                    var dstLens2 = new int[30];
                    for (int i = 0; i < 30; i++) dstLens2[i] = LocalReadBits(4);

                    // Check Kraft
                    var blc = new int[16];
                    int mx = 0;
                    foreach (var cl in litLens2) { blc[cl]++; if (cl > mx) mx = cl; }
                    double kraft = 0;
                    for (int c = 1; c <= mx; c++) kraft += blc[c] / Math.Pow(2, c);
                    if (kraft > 1.01 || kraft < 0.99) { success = false; break; }

                    var litTable2 = BuildTable(litLens2);
                    var dstTable2 = BuildTable(dstLens2);

                    bool blockDone = false;
                    while (!blockDone && outPos < entry.DecompressedSize)
                    {
                        int sym = DecodeSym(litTable2);
                        if (sym < 256) output[outPos++] = (byte)sym;
                        else if (sym == 256) blockDone = true;
                        else
                        {
                            int li = sym - 257;
                            int length = lenBase[li] + (lenExtra[li] > 0 ? LocalReadBits(lenExtra[li]) : 0);
                            int ds = DecodeSym(dstTable2);
                            int dist = distBase[ds] + (distExtra[ds] > 0 ? LocalReadBits(distExtra[ds]) : 0);
                            int src = outPos - dist;
                            for (int i = 0; i < length && outPos < entry.DecompressedSize; i++)
                                output[outPos++] = output[src + i];
                        }
                    }
                    blockNum++;
                }
            }
            catch { success = false; }

            if (success)
            {
                int firstDiff = -1;
                int diffs = 0;
                for (int j = 0; j < Math.Min(output.Length, refData.Length); j++)
                {
                    if (output[j] != refData[j]) { if (firstDiff == -1) firstDiff = j; diffs++; }
                }
                string skipDesc = skipAmount == 8 ? "byte-align" : $"skip {skipAmount} bits";
                if (diffs == 0)
                    Console.WriteLine($"  {skipDesc}: PERFECT MATCH!");
                else
                    Console.WriteLine($"  {skipDesc}: {diffs} mismatches, first at 0x{firstDiff:X}");
            }
            else
            {
                string skipDesc = skipAmount == 8 ? "byte-align" : $"skip {skipAmount} bits";
                Console.WriteLine($"  {skipDesc}: invalid tree (Kraft != 1.0) or exception at block {blockNum}");
            }
        }
    }

    // Investigate entry 33 size mismatch
    Console.WriteLine("\n=== Entry 33 Size Mismatch Investigation ===\n");
    {
        int testIdx = 33;
        var entry = entries[testIdx];
        rd.BaseStream.Seek(dataStart + entry.Offset, SeekOrigin.Begin);
        var rawData = rd.ReadBytes(entry.Size);
        var refFile = Path.Combine(moddedRef, $"{testIdx:x8}.dat");
        var refData = File.ReadAllBytes(refFile);

        Console.WriteLine($"Entry {testIdx}: compSize={entry.Size}, decompSize(COMP)={entry.DecompressedSize}, algo={entry.Algo}");
        Console.WriteLine($"QuickBMS ref size: {refData.Length}");
        Console.WriteLine($"Difference: {refData.Length - entry.DecompressedSize} bytes");

        // Try decompressing with QuickBMS's size instead of COMP table size
        try
        {
            var result1 = HuffmanLZ77Decompressor.Decompress(rawData, entry.DecompressedSize);
            Console.WriteLine($"Decompress with COMP size ({entry.DecompressedSize}): OK, {result1.Length} bytes");

            // Check how many bytes match
            int matchCount = 0;
            for (int j = 0; j < Math.Min(result1.Length, refData.Length); j++)
                if (result1[j] == refData[j]) matchCount++;
            Console.WriteLine($"  Matching bytes: {matchCount} of {Math.Min(result1.Length, refData.Length)}");

            // Show end of our output vs end of reference
            int showFrom = Math.Max(0, entry.DecompressedSize - 16);
            Console.Write($"  Our last 16 bytes: ");
            for (int j = showFrom; j < result1.Length; j++) Console.Write($"{result1[j]:X2} ");
            Console.WriteLine();
            Console.Write($"  Ref last 16 bytes: ");
            for (int j = Math.Max(0, refData.Length - 16); j < refData.Length; j++) Console.Write($"{refData[j]:X2} ");
            Console.WriteLine();

            // Show the extra 4 bytes in reference
            if (refData.Length > entry.DecompressedSize)
            {
                Console.Write($"  Extra bytes in ref (at offset {entry.DecompressedSize}): ");
                for (int j = entry.DecompressedSize; j < refData.Length; j++) Console.Write($"{refData[j]:X2} ");
                Console.WriteLine();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Decompress error: {ex.Message}");
        }

        // Try decompressing with reference size
        try
        {
            var result2 = HuffmanLZ77Decompressor.Decompress(rawData, refData.Length);
            bool match = result2.AsSpan().SequenceEqual(refData.AsSpan());
            Console.WriteLine($"\nDecompress with ref size ({refData.Length}): {(match ? "PERFECT MATCH!" : "mismatches")}");
            if (!match)
            {
                int firstDiff = -1;
                for (int j = 0; j < result2.Length; j++)
                    if (result2[j] != refData[j]) { firstDiff = j; break; }
                Console.WriteLine($"  First diff at 0x{firstDiff:X}");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Decompress with ref size error: {ex.Message}");
        }

        // Check: is COMP decompressed size always correct for official file?
        var officialDat = Path.Combine(basePath, "tools", "madden-08-roster-browser", "Madden08.Server", "samples", "original", "GAMEDATA.dat");
        var officialRef = Path.Combine(basePath, "tools", "quickoutput", "GAMEDATA_official");
        var (oEntries, oDataStart) = TerfReader.ReadMetadataOnly(officialDat);
        var oEntry = oEntries[testIdx];
        var oRefFile = Path.Combine(officialRef, $"{testIdx:x8}.dat");
        if (File.Exists(oRefFile))
        {
            var oRefData = File.ReadAllBytes(oRefFile);
            Console.WriteLine($"\nOfficial entry {testIdx}: decompSize(COMP)={oEntry.DecompressedSize}, ref size={oRefData.Length}");
            Console.WriteLine($"  Size match: {oEntry.DecompressedSize == oRefData.Length}");
        }
    }

    Console.WriteLine("\n=== Trace Complete ===");
    return;
}

// Deep analysis of compressed stream format: dotnet run -- analyze
if (args.Length > 0 && args[0].Equals("analyze", StringComparison.OrdinalIgnoreCase))
{
    var basePath = @"C:\Users\Mark\Development\fatboy-football";
    var datPath = Path.Combine(basePath, "tools", "madden-08-roster-browser", "Madden08.Server", "samples", "original", "GAMEDATA.dat");
    var refDir = Path.Combine(basePath, "tools", "quickoutput", "GAMEDATA_official");

    Console.WriteLine("=== Compressed Stream Format Analysis ===\n");

    var (entries, dataChunkStart) = TerfReader.ReadMetadataOnly(datPath);
    Console.WriteLine($"DATA chunk starts at 0x{dataChunkStart:X} in file");

    // Read entry 0 raw compressed data
    using var fs = File.OpenRead(datPath);
    using var reader = new BinaryReader(fs);

    var entry = entries[0];
    Console.WriteLine($"\nEntry 0: offset={entry.Offset} (0x{entry.Offset:X}), size={entry.Size}, algo={entry.Algo}, decompSize={entry.DecompressedSize}");

    var absOffset = dataChunkStart + entry.Offset;
    Console.WriteLine($"Absolute offset: 0x{absOffset:X}");

    // Read the DATA chunk header itself
    reader.BaseStream.Seek(dataChunkStart, SeekOrigin.Begin);
    var dataTag = reader.ReadBytes(8);
    Console.WriteLine($"\nDATA chunk header: {BitConverter.ToString(dataTag)}");
    Console.WriteLine($"  Tag: {System.Text.Encoding.ASCII.GetString(dataTag, 0, 4)}");
    Console.WriteLine($"  Size: {BitConverter.ToInt32(dataTag, 4)} (0x{BitConverter.ToInt32(dataTag, 4):X})");

    // Read compressed data
    reader.BaseStream.Seek(absOffset, SeekOrigin.Begin);
    var rawData = reader.ReadBytes(entry.Size);
    Console.WriteLine($"\nCompressed data (first 64 bytes):");
    for (int row = 0; row < 4; row++)
    {
        var offset = row * 16;
        Console.Write($"  +{offset:X3}: ");
        for (int col = 0; col < 16 && offset + col < rawData.Length; col++)
            Console.Write($"{rawData[offset + col]:X2} ");
        Console.WriteLine();
    }

    // Read reference decompressed data
    var refFile = Path.Combine(refDir, "00000000.dat");
    var refData = File.ReadAllBytes(refFile);
    Console.WriteLine($"\nReference data (first 64 bytes):");
    for (int row = 0; row < 4; row++)
    {
        var offset = row * 16;
        Console.Write($"  +{offset:X3}: ");
        for (int col = 0; col < 16 && offset + col < refData.Length; col++)
            Console.Write($"{refData[offset + col]:X2} ");
        Console.WriteLine();
    }

    // Count byte frequencies in reference data for first block (16384 symbols)
    var blockSize = Math.Min(16384, refData.Length);
    var freq = new int[286]; // 0-255 = literal, 256 = end-of-block
    for (int i = 0; i < blockSize; i++)
        freq[refData[i]]++;
    freq[256] = 1; // end-of-block appears once

    Console.WriteLine($"\nByte frequency analysis of first {blockSize} decompressed bytes:");
    Console.WriteLine($"  Most common bytes:");
    var sortedFreqs = Enumerable.Range(0, 256)
        .Where(i => freq[i] > 0)
        .OrderByDescending(i => freq[i])
        .Take(15);
    foreach (var i in sortedFreqs)
        Console.WriteLine($"    0x{i:X2} ({(char)(i >= 32 && i < 127 ? i : '.')}) : {freq[i]} times");

    int nonZeroSymbols = Enumerable.Range(0, 257).Count(i => freq[i] > 0);
    Console.WriteLine($"  Non-zero symbols: {nonZeroSymbols} of 257 (lit/len only)");

    // Try different interpretations of the first bytes
    Console.WriteLine("\n=== Testing Different Stream Format Hypotheses ===\n");

    void AnalyzeCodeLengths(string label, int[] codeLengths)
    {
        var counts = new int[32];
        int maxLen = 0;
        foreach (var cl in codeLengths) { counts[cl]++; if (cl > maxLen) maxLen = cl; }
        Console.Write($"  blCount: ");
        for (int c = 0; c <= Math.Min(maxLen, 20); c++) Console.Write($"[{c}]={counts[c]} ");
        Console.WriteLine();
        double kraft = 0;
        for (int c = 1; c <= maxLen; c++) kraft += counts[c] / Math.Pow(2, c);
        int nonZero = 0; for (int c = 1; c <= maxLen; c++) nonZero += counts[c];
        Console.WriteLine($"  maxBits={maxLen}, nonZero={nonZero}, Kraft={kraft:F6} {(kraft <= 1.0 ? "VALID!" : "INVALID")}");
    }

    // H1: 4-bit code lengths starting at bit 0
    Console.WriteLine("H1: 4-bit code lengths @ bit 0 (current impl):");
    AnalyzeCodeLengths("H1", ReadBitsFromArray(rawData, 0, 4, 285));

    // H2-H5: skip N bits first
    for (int skip = 1; skip <= 16; skip++)
    {
        var cls = ReadBitsFromArray(rawData, skip, 4, 285);
        var counts = new int[16];
        int maxLen = 0;
        foreach (var cl in cls) { counts[cl]++; if (cl > maxLen) maxLen = cl; }
        double kraft = 0;
        for (int c = 1; c <= maxLen; c++) kraft += counts[c] / Math.Pow(2, c);
        if (kraft <= 1.0)
        {
            Console.WriteLine($"\nH2: 4-bit code lengths @ bit {skip} — KRAFT={kraft:F6} VALID!");
            AnalyzeCodeLengths("", cls);
        }
    }

    // H3: 3-bit code lengths
    Console.WriteLine("\nH3: 3-bit code lengths @ bit 0:");
    AnalyzeCodeLengths("H3", ReadBitsFromArray(rawData, 0, 3, 285));

    // H4: 5-bit code lengths
    Console.WriteLine("\nH4: 5-bit code lengths @ bit 0:");
    AnalyzeCodeLengths("H4", ReadBitsFromArray(rawData, 0, 5, 285));

    // H5: DEFLATE-style header
    Console.WriteLine("\nH5: DEFLATE-style dynamic header:");
    {
        var hdr = ReadBitsFromArray(rawData, 0, 5, 2);
        int hlit = hdr[0] + 257;
        int hdist = hdr[1] + 1; // need to re-read remaining bits
        var hclenBits = ReadBitsFromArray(rawData, 10, 4, 1);
        int hclen = hclenBits[0] + 4;
        Console.WriteLine($"  HLIT={hlit}, HDIST={hdist}, HCLEN={hclen}");
    }

    // H6: Check if first 2 bytes are a block type + count
    Console.WriteLine("\nH6: First bytes as block header:");
    Console.WriteLine($"  Byte 0 = 0x{rawData[0]:X2} = {rawData[0]}");
    Console.WriteLine($"  Byte 1 = 0x{rawData[1]:X2} = {rawData[1]}");
    Console.WriteLine($"  First 16-bit LE = {BitConverter.ToUInt16(rawData, 0)} (0x{BitConverter.ToUInt16(rawData, 0):X4})");
    Console.WriteLine($"  First 16-bit BE = {(rawData[0] << 8) | rawData[1]} (0x{(rawData[0] << 8) | rawData[1]:X4})");

    // H7: 4-bit code lengths with LOW nibble first
    Console.WriteLine("\nH7: 4-bit code lengths, low nibble first:");
    {
        var cls = new int[285];
        for (int i = 0; i < 285; i++)
        {
            int byteIdx = i / 2;
            cls[i] = (i % 2 == 0) ? (rawData[byteIdx] & 0x0F) : ((rawData[byteIdx] >> 4) & 0x0F);
        }
        AnalyzeCodeLengths("H7", cls);
    }

    // H8: Brute-force search — try all start offsets from 0..256 bits for valid Kraft sum
    Console.WriteLine("\nH8: Brute-force search for valid 4-bit tree header (0..512 bit offsets):");
    int foundCount = 0;
    for (int startBit = 0; startBit <= 512 && foundCount < 5; startBit++)
    {
        var cls = ReadBitsFromArray(rawData, startBit, 4, 285);
        var counts = new int[16];
        int maxLen = 0;
        foreach (var cl in cls) { counts[cl]++; if (cl > maxLen) maxLen = cl; }
        double kraft = 0;
        for (int c = 1; c <= maxLen; c++) kraft += counts[c] / Math.Pow(2, c);
        if (kraft > 0.5 && kraft <= 1.0)
        {
            Console.WriteLine($"  START BIT {startBit}: Kraft={kraft:F6}, maxBits={maxLen}");
            foundCount++;
        }
    }

    // Detailed analysis of modded entry 8 (first failure)
    Console.WriteLine("\n=== Detailed Analysis of Modded GAMEDATA Entry 8 ===");
    var moddedDatPath = Path.Combine(basePath, "tools", "madden-08-roster-browser", "Madden08.Server", "samples", "modded", "GAMEDATA.dat");
    var moddedRefDir = Path.Combine(basePath, "tools", "quickoutput", "GAMEDATA_modded");
    if (File.Exists(moddedDatPath))
    {
        var (mEntries, mDataStart) = TerfReader.ReadMetadataOnly(moddedDatPath);
        using var mfs = File.OpenRead(moddedDatPath);
        using var mrd = new BinaryReader(mfs);

        // Check entry 8
        int testIdx = 8;
        var mEntry = mEntries[testIdx];
        mrd.BaseStream.Seek(mDataStart + mEntry.Offset, SeekOrigin.Begin);
        var mRaw = mrd.ReadBytes(mEntry.Size);
        var mRef = File.ReadAllBytes(Path.Combine(moddedRefDir, $"{testIdx:x8}.dat"));

        Console.WriteLine($"Entry {testIdx}: size={mEntry.Size}, decompSize={mEntry.DecompressedSize}, algo={mEntry.Algo}");
        Console.WriteLine($"Reference size: {mRef.Length}");

        // Decompress with block-by-block tracking
        Console.WriteLine("\nBlock-by-block decompression trace:");
        int bytePos = 0, bitBuf = 0, bitsAvail = 0;
        int LocalReadBits(int n)
        {
            while (bitsAvail < n)
            {
                bitBuf = (bitBuf << 8) | (bytePos < mRaw.Length ? mRaw[bytePos++] : 0);
                bitsAvail += 8;
            }
            bitsAvail -= n;
            return (bitBuf >> bitsAvail) & ((1 << n) - 1);
        }

        int outPos = 0;
        int blockNum = 0;
        int firstMismatchBlock = -1;
        while (outPos < mEntry.DecompressedSize && blockNum < 20)
        {
            int blockFlag = LocalReadBits(1);
            int blockStartOut = outPos;

            // Read 285 lit/len + 30 dist code lengths
            var litLens = new int[285];
            for (int i = 0; i < 285; i++) litLens[i] = LocalReadBits(4);
            var distLens = new int[30];
            for (int i = 0; i < 30; i++) distLens[i] = LocalReadBits(4);

            // Check Kraft sum
            var blc = new int[16];
            int maxB = 0;
            foreach (var cl in litLens) { blc[cl]++; if (cl > maxB) maxB = cl; }
            double k = 0;
            for (int c = 1; c <= maxB; c++) k += blc[c] / Math.Pow(2, c);

            // Use actual decompressor on this data to count symbols
            try
            {
                var blockResult = HuffmanLZ77Decompressor.Decompress(mRaw, mEntry.DecompressedSize);
                // Find where first mismatch is
                int firstDiff = -1;
                for (int j = 0; j < Math.Min(blockResult.Length, mRef.Length); j++)
                {
                    if (blockResult[j] != mRef[j]) { firstDiff = j; break; }
                }
                Console.WriteLine($"  Full decompress: firstDiff at byte {firstDiff} (0x{firstDiff:X}), Kraft={k:F4}, flag={blockFlag}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  Full decompress error: {ex.Message}");
            }
            break; // Only need one pass of the full decompressor
        }
    }

    // Also check entries that use algo 1 (silence) as control
    Console.WriteLine("\n=== Algo 1 (Silence) Entry Check ===");
    for (int i = 0; i < entries.Count; i++)
    {
        if (entries[i].Algo == 1)
        {
            Console.WriteLine($"Entry {i}: algo=1 (silence), size={entries[i].Size}, decompSize={entries[i].DecompressedSize}");
            reader.BaseStream.Seek(dataChunkStart + entries[i].Offset, SeekOrigin.Begin);
            var silData = reader.ReadBytes(Math.Min(32, entries[i].Size));
            Console.WriteLine($"  First bytes: {BitConverter.ToString(silData)}");

            // Try silence decompression
            reader.BaseStream.Seek(dataChunkStart + entries[i].Offset, SeekOrigin.Begin);
            var fullSilData = reader.ReadBytes(entries[i].Size);
            try
            {
                var decomp = TdcbSilenceDecompressor.Decompress(fullSilData, entries[i].DecompressedSize);
                var silRef = Path.Combine(refDir, $"{i:x8}.dat");
                if (File.Exists(silRef))
                {
                    var silRefData = File.ReadAllBytes(silRef);
                    bool match = decomp.Length == silRefData.Length && decomp.AsSpan().SequenceEqual(silRefData);
                    Console.WriteLine($"  Silence decomp: {decomp.Length} bytes, match={match}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  Silence decomp failed: {ex.Message}");
            }
            break;
        }
    }

    Console.WriteLine("\n=== Analysis Complete ===");
    return;

    // Local helper functions
    static int[] ReadBitsFromArray(byte[] data, int startBit, int bitsPerValue, int count)
    {
        int bytePos = 0;
        int bitBuf = 0;
        int bitsAvail = 0;

        int ReadBits(int n)
        {
            while (bitsAvail < n)
            {
                bitBuf = (bitBuf << 8) | (bytePos < data.Length ? data[bytePos++] : 0);
                bitsAvail += 8;
            }
            bitsAvail -= n;
            return (bitBuf >> bitsAvail) & ((1 << n) - 1);
        }

        // Skip startBit bits
        if (startBit > 0) ReadBits(startBit);

        var result = new int[count];
        for (int i = 0; i < count; i++)
            result[i] = ReadBits(bitsPerValue);
        return result;
    }
}

// Verify decompressors against QuickBMS reference output: dotnet run -- verify
if (args.Length > 0 && args[0].Equals("verify", StringComparison.OrdinalIgnoreCase))
{
    var basePath = @"C:\Users\Mark\Development\fatboy-football";
    var samplesBase = Path.Combine(basePath, "tools", "madden-08-roster-browser", "Madden08.Server", "samples");
    var quickOutputBase = Path.Combine(basePath, "tools", "quickoutput");

    Console.WriteLine("=== Decompressor Verification Against QuickBMS Reference ===\n");

    // Test configurations: (dat file, quickbms reference dir)
    var tests = new[]
    {
        (
            Name: "GAMEDATA.dat (official)",
            DatPath: Path.Combine(samplesBase, "original", "GAMEDATA.dat"),
            RefDir: Path.Combine(quickOutputBase, "GAMEDATA_official")
        ),
        (
            Name: "GAMEDATA.dat (modded)",
            DatPath: Path.Combine(samplesBase, "modded", "GAMEDATA.dat"),
            RefDir: Path.Combine(quickOutputBase, "GAMEDATA_modded")
        ),
    };

    int totalTests = 0;
    int totalPassed = 0;
    int totalFailed = 0;
    int totalSkipped = 0;

    foreach (var test in tests)
    {
        Console.WriteLine($"--- {test.Name} ---");

        if (!File.Exists(test.DatPath))
        {
            Console.WriteLine($"  SKIP: File not found: {test.DatPath}");
            continue;
        }
        if (!Directory.Exists(test.RefDir))
        {
            Console.WriteLine($"  SKIP: Reference dir not found: {test.RefDir}");
            continue;
        }

        // Read TERF metadata
        var (entries, dataChunkStart) = TerfReader.ReadMetadataOnly(test.DatPath);
        Console.WriteLine($"  Entries: {entries.Count}, DATA chunk at offset 0x{dataChunkStart:X}");

        // Read raw compressed data for each entry
        using var fs = File.OpenRead(test.DatPath);
        using var reader = new BinaryReader(fs);

        int passed = 0, failed = 0, skipped = 0;

        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            totalTests++;

            // Find reference file (QuickBMS uses hex naming: 00000000.dat, 00000001.dat, etc.)
            var refFile = Path.Combine(test.RefDir, $"{i:x8}.dat");
            if (!File.Exists(refFile))
            {
                // Try without extension
                refFile = Path.Combine(test.RefDir, $"{i:x8}");
                if (!File.Exists(refFile))
                {
                    skipped++;
                    totalSkipped++;
                    continue;
                }
            }

            var referenceData = File.ReadAllBytes(refFile);

            // Read raw compressed bytes from TERF
            var absoluteOffset = dataChunkStart + entry.Offset;
            reader.BaseStream.Seek(absoluteOffset, SeekOrigin.Begin);
            var rawData = reader.ReadBytes(entry.Size);

            // Determine decompressor and run it
            byte[] ourResult;
            string method;

            if (entry.Algo == 0)
            {
                // Uncompressed - raw data should match reference
                ourResult = rawData;
                method = "raw";
            }
            else if (entry.Algo == 1)
            {
                // TDCB Silence
                try
                {
                    ourResult = TdcbSilenceDecompressor.Decompress(rawData, entry.DecompressedSize);
                    method = "silence";
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  [{i,3}] FAIL (silence exception): {ex.Message}");
                    failed++;
                    totalFailed++;
                    continue;
                }
            }
            else if (entry.Algo == 5)
            {
                // Huffman+LZ77
                // Check if data is already decompressed (TDB/MMAP signature)
                if (rawData.Length >= 2 && rawData[0] == (byte)'D' && rawData[1] == (byte)'B')
                {
                    ourResult = rawData;
                    method = "already-tdb";
                }
                else if (rawData.Length >= 4 && rawData[0] == 'M' && rawData[1] == 'M' && rawData[2] == 'A' && rawData[3] == 'P')
                {
                    ourResult = rawData;
                    method = "already-mmap";
                }
                else
                {
                    try
                    {
                        ourResult = HuffmanLZ77Decompressor.Decompress(rawData, entry.DecompressedSize);
                        method = "huffman-lz77";
                    }
                    catch (Exception ex)
                    {
                        if (i == 0) // Detailed debug for first failure
                        {
                            Console.WriteLine($"  [{i,3}] FAIL (huffman exception): {ex.Message}");
                            Console.WriteLine($"         rawData.Length={rawData.Length}, decompSize={entry.DecompressedSize}, algo={entry.Algo}");
                            Console.WriteLine($"         offset={entry.Offset}, absOffset=0x{dataChunkStart + entry.Offset:X}");
                            Console.WriteLine($"         first 32 bytes: {BitConverter.ToString(rawData.Take(32).ToArray())}");
                            Console.WriteLine($"         refData.Length={referenceData.Length}");
                            Console.WriteLine($"         ref first 32: {BitConverter.ToString(referenceData.Take(32).ToArray())}");

                            // Trace first block's code lengths
                            Console.WriteLine($"         --- Tree header analysis ---");
                            int maxCL = 0;
                            var clCounts = new int[16];
                            // Read 285 4-bit code lengths from MSB-first bitstream
                            for (int sym = 0; sym < 285; sym++)
                            {
                                int byteIdx = sym / 2;
                                int cl;
                                if (sym % 2 == 0)
                                    cl = (rawData[byteIdx] >> 4) & 0x0F;
                                else
                                    cl = rawData[byteIdx] & 0x0F;
                                clCounts[cl]++;
                                if (cl > maxCL) maxCL = cl;
                            }
                            Console.Write("         blCount: ");
                            for (int c = 0; c <= maxCL; c++)
                                Console.Write($"[{c}]={clCounts[c]} ");
                            Console.WriteLine();

                            // Kraft inequality check
                            double kraft = 0;
                            for (int c = 1; c <= maxCL; c++)
                                kraft += clCounts[c] / Math.Pow(2, c);
                            Console.WriteLine($"         maxBits={maxCL}, Kraft sum={kraft:F6} (must be <= 1.0)");

                            // Check if first code at each length overflows
                            var nextCode = new int[maxCL + 1];
                            int code = 0;
                            for (int bits = 1; bits <= maxCL; bits++)
                            {
                                code = (code + clCounts[bits - 1]) << 1;
                                nextCode[bits] = code;
                            }
                            // Note: clCounts[0] is the count of unused symbols
                            Console.Write("         nextCode (with blCount[0]): ");
                            for (int c = 1; c <= Math.Min(maxCL, 6); c++)
                                Console.Write($"[{c}]={nextCode[c]} ");
                            Console.WriteLine("...");

                            // Now without blCount[0]
                            code = 0;
                            var savedCL0 = clCounts[0];
                            clCounts[0] = 0;
                            for (int bits = 1; bits <= maxCL; bits++)
                            {
                                code = (code + clCounts[bits - 1]) << 1;
                                nextCode[bits] = code;
                            }
                            Console.Write("         nextCode (blCount[0]=0): ");
                            for (int c = 1; c <= Math.Min(maxCL, 6); c++)
                                Console.Write($"[{c}]={nextCode[c]} (max {(1<<c)-1}) ");
                            Console.WriteLine("...");
                            clCounts[0] = savedCL0;

                            Console.WriteLine($"         stacktrace: {ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
                        }
                        else if (i <= 2)
                        {
                            Console.WriteLine($"  [{i,3}] FAIL (huffman exception): {ex.Message} raw={rawData.Length}b decomp={entry.DecompressedSize}");
                        }
                        else if (i == 3)
                        {
                            Console.WriteLine($"  ... (suppressing further huffman exceptions)");
                        }
                        failed++;
                        totalFailed++;
                        continue;
                    }
                }
            }
            else
            {
                skipped++;
                totalSkipped++;
                continue;
            }

            // Compare
            bool sizeMatch = ourResult.Length == referenceData.Length;
            bool byteMatch = sizeMatch && ourResult.AsSpan().SequenceEqual(referenceData.AsSpan());

            if (byteMatch)
            {
                passed++;
                totalPassed++;
            }
            else
            {
                failed++;
                totalFailed++;

                if (!sizeMatch)
                {
                    Console.WriteLine($"  [{i,3}] FAIL ({method}): size mismatch — ours={ourResult.Length}, ref={referenceData.Length} (expected={entry.DecompressedSize}, algo={entry.Algo})");
                }
                else
                {
                    // Find first mismatch
                    int firstDiff = -1;
                    int diffCount = 0;
                    for (int j = 0; j < ourResult.Length; j++)
                    {
                        if (ourResult[j] != referenceData[j])
                        {
                            if (firstDiff == -1) firstDiff = j;
                            diffCount++;
                        }
                    }
                    Console.WriteLine($"  [{i,3}] FAIL ({method}): {diffCount} byte mismatches, first at offset 0x{firstDiff:X} — ours=0x{ourResult[firstDiff]:X2}, ref=0x{referenceData[firstDiff]:X2}");
                }
            }
        }

        Console.WriteLine($"  Result: {passed} passed, {failed} failed, {skipped} skipped (of {entries.Count})\n");
    }

    Console.WriteLine("=== Summary ===");
    Console.WriteLine($"Total: {totalPassed} passed, {totalFailed} failed, {totalSkipped} skipped (of {totalTests} entries)");

    if (totalFailed == 0)
        Console.WriteLine("\nAll decompressor outputs match QuickBMS reference byte-for-byte!");
    else
        Console.WriteLine($"\n{totalFailed} entries need investigation.");

    return;
}

// Test RefPack compression roundtrip: dotnet run -- testcomp
if (args.Length > 0 && args[0].Equals("testcomp", StringComparison.OrdinalIgnoreCase))
{
    Console.WriteLine("=== RefPack Compression Roundtrip Test ===\n");

    // Test 1: Simple data
    Console.WriteLine("Test 1: Simple repeated data (0,1,2,...255,0,1,2,...)");
    var simpleData = new byte[1000];
    for (int i = 0; i < simpleData.Length; i++)
        simpleData[i] = (byte)(i % 256);

    var compressed1 = RefPackCompressor.Compress(simpleData);
    Console.WriteLine($"  Original: {simpleData.Length} bytes");
    Console.WriteLine($"  Compressed: {compressed1.Length} bytes");
    Console.WriteLine($"  Ratio: {(double)compressed1.Length / simpleData.Length:P1}");
    Console.WriteLine($"  First 20 bytes compressed: {BitConverter.ToString(compressed1.Take(20).ToArray())}");

    var decompressed1 = EAMaddenRefPack.Decompress(compressed1, simpleData.Length);
    bool match1 = simpleData.SequenceEqual(decompressed1);
    Console.WriteLine($"  Roundtrip match: {match1}");
    if (!match1)
    {
        for (int i = 0; i < Math.Min(20, simpleData.Length); i++)
        {
            if (simpleData[i] != decompressed1[i])
                Console.WriteLine($"    Mismatch at {i}: expected {simpleData[i]:X2}, got {decompressed1[i]:X2}");
        }
    }

    // Test 2: Highly compressible data (all zeros)
    Console.WriteLine("\nTest 2: All zeros (highly compressible)");
    var zeros = new byte[10000];
    var compressed2 = RefPackCompressor.Compress(zeros);
    Console.WriteLine($"  Original: {zeros.Length} bytes");
    Console.WriteLine($"  Compressed: {compressed2.Length} bytes");
    Console.WriteLine($"  Ratio: {(double)compressed2.Length / zeros.Length:P1}");

    var decompressed2 = EAMaddenRefPack.Decompress(compressed2, zeros.Length);
    bool match2 = zeros.SequenceEqual(decompressed2);
    Console.WriteLine($"  Roundtrip match: {match2}");

    // Test 3: Random data (hard to compress)
    Console.WriteLine("\nTest 3: Random data (incompressible)");
    var random = new byte[1000];
    new Random(42).NextBytes(random);
    var compressed3 = RefPackCompressor.Compress(random);
    Console.WriteLine($"  Original: {random.Length} bytes");
    Console.WriteLine($"  Compressed: {compressed3.Length} bytes");
    Console.WriteLine($"  Ratio: {(double)compressed3.Length / random.Length:P1}");

    var decompressed3 = EAMaddenRefPack.Decompress(compressed3, random.Length);
    bool match3 = random.SequenceEqual(decompressed3);
    Console.WriteLine($"  Roundtrip match: {match3}");
    if (!match3)
    {
        int mismatches = 0;
        for (int i = 0; i < random.Length; i++)
        {
            if (random[i] != decompressed3[i])
            {
                if (mismatches < 10)
                    Console.WriteLine($"    Mismatch at {i}: expected {random[i]:X2}, got {decompressed3[i]:X2}");
                mismatches++;
            }
        }
        Console.WriteLine($"    Total mismatches: {mismatches}");
    }

    // Test 4: Real TDB data from file
    Console.WriteLine("\nTest 4: Real TDB data from GAMEDATA");
    var inputPath = @"C:\Users\Mark\Development\fatboy-football\tools\madden-08-roster-browser\Madden08.Server\samples\GAMEDATA-modded-good.dat";
    if (File.Exists(inputPath))
    {
        var entries = TerfReader.Read(inputPath);
        var entry0 = entries[0];

        Console.WriteLine($"  Entry 0 decompressed size: {entry0.Data.Length} bytes");
        Console.WriteLine($"  First 20 bytes: {BitConverter.ToString(entry0.Data.Take(20).ToArray())}");

        // Check where the first non-zero byte is
        int firstNonZero = -1;
        for (int i = 0; i < entry0.Data.Length; i++)
        {
            if (entry0.Data[i] != 0)
            {
                firstNonZero = i;
                break;
            }
        }
        Console.WriteLine($"  First non-zero byte at position: {firstNonZero}");
        if (firstNonZero >= 0 && firstNonZero < entry0.Data.Length - 20)
        {
            Console.WriteLine($"  Bytes around first non-zero ({firstNonZero}): {BitConverter.ToString(entry0.Data.Skip(firstNonZero - 5).Take(20).ToArray())}");
        }

        // Check bytes around position 349
        Console.WriteLine($"  Original bytes at 345-355: {BitConverter.ToString(entry0.Data.Skip(345).Take(10).ToArray())}");

        var compressed4 = RefPackCompressor.Compress(entry0.Data);
        Console.WriteLine($"  Our compressed size: {compressed4.Length} bytes");
        Console.WriteLine($"  First 30 bytes of compressed: {BitConverter.ToString(compressed4.Take(30).ToArray())}");

        var decompressed4 = EAMaddenRefPack.Decompress(compressed4, entry0.Data.Length);
        Console.WriteLine($"  Decompressed size: {decompressed4.Length} bytes");
        Console.WriteLine($"  First 20 bytes after roundtrip: {BitConverter.ToString(decompressed4.Take(20).ToArray())}");
        Console.WriteLine($"  Decompressed bytes at 345-355: {BitConverter.ToString(decompressed4.Skip(345).Take(10).ToArray())}");

        bool match4 = entry0.Data.SequenceEqual(decompressed4);
        Console.WriteLine($"  Roundtrip match: {match4}");

        if (!match4)
        {
            int mismatches = 0;
            int firstMismatch = -1;
            for (int i = 0; i < entry0.Data.Length; i++)
            {
                if (entry0.Data[i] != decompressed4[i])
                {
                    if (firstMismatch == -1) firstMismatch = i;
                    if (mismatches < 5)
                        Console.WriteLine($"    Mismatch at {i}: expected {entry0.Data[i]:X2}, got {decompressed4[i]:X2}");
                    mismatches++;
                }
            }
            Console.WriteLine($"    Total mismatches: {mismatches}, first at position {firstMismatch}");
        }
    }
    else
    {
        Console.WriteLine($"  File not found: {inputPath}");
    }

    Console.WriteLine("\n=== Test Complete ===");
    return;
}

// Test TERF write fix: dotnet run -- testfix [inputPath] [outputPath]
// Add --no-modify to skip the byte modification (just recompress)
if (args.Length > 0 && args[0].Equals("testfix", StringComparison.OrdinalIgnoreCase))
{
    var inputPath = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : @"C:\Users\Mark\Development\fatboy-football\tools\madden-08-roster-browser\Madden08.Server\samples\GAMEDATA-modded-good.dat";
    var outputPath = args.Length > 2 && !args[2].StartsWith("--") ? args[2] : @"C:\Users\Mark\Development\fatboy-football\tools\madden-08-roster-browser\Madden08.Server\samples\GAMEDATA-test-fix.dat";
    var noModify = args.Contains("--no-modify");

    Console.WriteLine("=== TERF Write Fix Test ===");
    Console.WriteLine($"Input:  {inputPath}");
    Console.WriteLine($"Output: {outputPath}");
    Console.WriteLine($"Modify: {!noModify}");

    if (!File.Exists(inputPath))
    {
        Console.WriteLine($"ERROR: Input file not found: {inputPath}");
        return;
    }

    var inputInfo = new FileInfo(inputPath);
    Console.WriteLine($"Input file size: {inputInfo.Length:N0} bytes");

    // Read the TERF file
    Console.WriteLine("\nReading TERF entries...");
    var entries = TerfReader.Read(inputPath);
    Console.WriteLine($"Read {entries.Count} entries");

    // Show entry info (first 5)
    Console.WriteLine("\nEntry details (first 5):");
    for (int i = 0; i < Math.Min(5, entries.Count); i++)
    {
        var e = entries[i];
        Console.WriteLine($"  [{i}] Size={e.Size}, Algo={e.Algo}, DecompSize={e.DecompressedSize}, DataLen={e.Data.Length}");
    }

    // Make a tiny modification to entry 0 - change one byte in a non-critical area
    if (!noModify && entries.Count > 0 && entries[0].Data.Length > 200)
    {
        var data = (byte[])entries[0].Data.Clone(); // Clone to avoid modifying original
        var pos = 200; // Position that shouldn't break TDB header
        var originalByte = data[pos];
        data[pos] = (byte)((originalByte + 1) % 256);
        Console.WriteLine($"\nModified entry 0 byte at position {pos}: 0x{originalByte:X2} -> 0x{data[pos]:X2}");
        entries[0] = entries[0] with { Data = data };
    }
    else if (noModify)
    {
        Console.WriteLine("\nNo modifications made (--no-modify flag set)");
    }

    // Write the modified file
    Console.WriteLine($"\nWriting modified TERF to: {outputPath}");
    TerfWriter.Write(outputPath, entries);

    var outputInfo = new FileInfo(outputPath);
    Console.WriteLine($"Output file size: {outputInfo.Length:N0} bytes");
    Console.WriteLine($"Size difference: {outputInfo.Length - inputInfo.Length:+#;-#;0} bytes");

    // Verify by re-reading
    Console.WriteLine("\nVerifying by re-reading...");
    var verifyEntries = TerfReader.Read(outputPath);
    Console.WriteLine($"Re-read {verifyEntries.Count} entries");

    Console.WriteLine("\nVerified entry details (first 5):");
    for (int i = 0; i < Math.Min(5, verifyEntries.Count); i++)
    {
        var e = verifyEntries[i];
        Console.WriteLine($"  [{i}] Size={e.Size}, Algo={e.Algo}, DecompSize={e.DecompressedSize}, DataLen={e.Data.Length}");
    }

    // Check if modified byte is preserved
    if (verifyEntries.Count > 0 && verifyEntries[0].Data.Length > 200)
    {
        var verifyByte = verifyEntries[0].Data[200];
        Console.WriteLine($"\nVerified modified byte at position 200: 0x{verifyByte:X2}");
    }

    // Full data integrity check - compare decompressed data to original
    Console.WriteLine("\n=== Full Data Integrity Check ===");
    var originalEntries = TerfReader.Read(inputPath);
    int allMatch = 0;
    int mismatchCount = 0;
    for (int i = 0; i < Math.Min(originalEntries.Count, verifyEntries.Count); i++)
    {
        var orig = originalEntries[i].Data;
        var verify = verifyEntries[i].Data;

        if (orig.Length != verify.Length)
        {
            Console.WriteLine($"  Entry {i}: LENGTH MISMATCH {orig.Length} vs {verify.Length}");
            mismatchCount++;
            continue;
        }

        bool match = true;
        if (!noModify && i == 0)
        {
            // Entry 0 was modified at position 200, so skip that byte
            for (int j = 0; j < orig.Length; j++)
            {
                if (j == 200) continue; // Skip modified byte
                if (orig[j] != verify[j])
                {
                    Console.WriteLine($"  Entry {i}: DATA MISMATCH at position {j}");
                    match = false;
                    mismatchCount++;
                    break;
                }
            }
        }
        else
        {
            match = orig.SequenceEqual(verify);
            if (!match)
            {
                // Find first mismatch position
                int firstMismatch = -1;
                for (int j = 0; j < orig.Length; j++)
                {
                    if (orig[j] != verify[j])
                    {
                        firstMismatch = j;
                        break;
                    }
                }
                Console.WriteLine($"  Entry {i}: DATA MISMATCH at position {firstMismatch}, expected {orig[firstMismatch]:X2} got {verify[firstMismatch]:X2}");
                mismatchCount++;
            }
        }

        if (match) allMatch++;
    }
    Console.WriteLine($"  Entries with matching data: {allMatch}/{originalEntries.Count}");
    if (mismatchCount == 0)
    {
        Console.WriteLine("  ✓ All entries verified successfully!");
    }

    // Deep dive on first mismatching entry
    if (mismatchCount > 0)
    {
        Console.WriteLine("\n=== Deep Dive on Entry 12 ===");
        var entry12 = originalEntries[12];
        Console.WriteLine($"  Entry 12 original size: {entry12.Data.Length} bytes");
        Console.WriteLine($"  Entry 12 original Algo: {entry12.Algo}");
        Console.WriteLine($"  Entry 12 original compressed Size: {entry12.Size}");

        // Test compression roundtrip directly
        Console.WriteLine("  Testing direct compression roundtrip...");
        var compressed12 = RefPackCompressor.Compress(entry12.Data);
        Console.WriteLine($"  Compressed to: {compressed12.Length} bytes");
        var decompressed12 = EAMaddenRefPack.Decompress(compressed12, entry12.Data.Length);
        Console.WriteLine($"  Decompressed to: {decompressed12.Length} bytes");

        bool directMatch = entry12.Data.SequenceEqual(decompressed12);
        Console.WriteLine($"  Direct roundtrip match: {directMatch}");

        if (!directMatch)
        {
            int firstMismatch = -1;
            for (int j = 0; j < entry12.Data.Length; j++)
            {
                if (entry12.Data[j] != decompressed12[j])
                {
                    firstMismatch = j;
                    break;
                }
            }
            Console.WriteLine($"  First mismatch at: {firstMismatch}");
            Console.WriteLine($"  Original bytes around mismatch: {BitConverter.ToString(entry12.Data.Skip(firstMismatch - 5).Take(20).ToArray())}");
            Console.WriteLine($"  Decomp bytes around mismatch: {BitConverter.ToString(decompressed12.Skip(firstMismatch - 5).Take(20).ToArray())}");
        }
    }

    Console.WriteLine("\n=== Test Complete ===");
    Console.WriteLine($"Output file ready for game testing: {outputPath}");
    return;
}

// Check for command-line arguments
if (args.Length > 0 && args[0].Equals("terf", StringComparison.OrdinalIgnoreCase))
{
    // Pass optional file path: dotnet run -- terf [filepath|scan]
    var terfPath = args.Length > 1 ? args[1] : null;
    ExploreTerf.Run(terfPath);
    return;
}

// Extract specific entry: dotnet run -- extract <datfile> <entryIndex> <outputPath>
if (args.Length >= 4 && args[0].Equals("extract", StringComparison.OrdinalIgnoreCase))
{
    var datFile = args[1];
    var entryIndex = int.Parse(args[2]);
    var outputPath = args[3];
    ExploreTerf.ExtractEntry(datFile, entryIndex, outputPath);
    return;
}

// Explore playbook .db file: dotnet run -- playbook <filepath>
if (args.Length >= 2 && args[0].Equals("playbook", StringComparison.OrdinalIgnoreCase))
{
    var pbPath = args[1];
    ExplorePlaybook.Run(pbPath);
    return;
}

var filePath = @"C:\Users\Mark\Development\fatboy-football\tools\madden-08-roster-browser\2025OFFSEASON.fra";

if (!File.Exists(filePath))
{
    Console.WriteLine($"File not found: {filePath}");
    return;
}

Console.WriteLine("=================================================");
Console.WriteLine("Madden 08 Franchise File - Playbook Table Explorer");
Console.WriteLine("=================================================");
Console.WriteLine($"File: {filePath}");
Console.WriteLine();

try
{
    using var api = MaddenAPI.Open(filePath);

    // First, list all tables in the franchise file
    var allTables = api.GetTables();
    Console.WriteLine($"Total tables in franchise file: {allTables.Count}");
    Console.WriteLine();

    // Filter for potential playbook-related tables
    Console.WriteLine("Tables potentially related to playbooks/plays (contain P, S, T or stats-like names):");
    Console.WriteLine("-----------");
    var potentialPlaybookTables = allTables
        .Where(t => t.Name.StartsWith("P") || t.Name.StartsWith("S") ||
                    t.Name.Contains("PB") || t.Name.Contains("PL") ||
                    t.Name.Contains("SP") || t.Name.Contains("TS") ||
                    t.RecordCount > 500)
        .OrderBy(t => t.Name);

    foreach (var table in potentialPlaybookTables)
    {
        Console.WriteLine($"  {table.Name,-8} Records: {table.RecordCount,5}  Fields: {table.FieldCount,2}");
    }
    Console.WriteLine();

    // Playbook-related tables to explore
    var playbookTables = new[]
    {
        // Core playbook definition tables
        "MFBP",  // Master Formation Playbook
        "TSBP",  // Team Sub-Playbook
        "LPBP",  // List Playbook Plays
        "IABP",  // Index/Assignment Playbook
        "ABOP",  // Audible Options
        "SBPP",  // Special Plays
        "PTES",  // Play Type Entries
        "LYLP",  // Play List
        "PBFM",  // Playbook Formations
        "PLYL",  // Play Layout
        // Franchise playbook-related
        "TSPB",  // Team Playbook assignment
        "BDEF",  // Base Defense
        "BOFF",  // Base Offense
        "BOLN",  // Offensive Line?
        "BTES",  // Base Tests?
        "COCH",  // Coach (has playbook IDs)
        // Player stats related to plays
        "PLRT",  // Player Route/Transaction
        "PSDE",  // Player Stats Defense
        "PSOF",  // Player Stats Offense
        "PPBS",  // Pro Bowl Stats
        // Other potential
        "SETL",  // Settings List
        "SETP",  // Setup Position
        "PBST",  // Playbook Setup
    };

    Console.WriteLine("=================================================");
    Console.WriteLine("Exploring Playbook-Related Tables");
    Console.WriteLine("=================================================");
    Console.WriteLine();

    foreach (var tableName in playbookTables)
    {
        var tableInfo = allTables.FirstOrDefault(t => t.Name.Equals(tableName, StringComparison.OrdinalIgnoreCase));

        if (tableInfo == null)
        {
            Console.WriteLine($"Table [{tableName}]: NOT FOUND in franchise file");
            Console.WriteLine();
            continue;
        }

        Console.WriteLine($"=== Table: {tableName} ===");
        Console.WriteLine($"Records: {tableInfo.RecordCount}, Fields: {tableInfo.FieldCount}");
        Console.WriteLine();

        try
        {
            var records = api.GetTableRecords(tableName);

            if (records.Count == 0)
            {
                Console.WriteLine("  (No records)");
                Console.WriteLine();
                continue;
            }

            // Get field names from first record
            var fieldNames = records[0].Keys.ToList();
            Console.WriteLine("Fields:");
            foreach (var field in fieldNames)
            {
                Console.WriteLine($"  - {field}");
            }
            Console.WriteLine();

            // Show sample records (up to 10)
            var sampleCount = Math.Min(records.Count, 10);
            Console.WriteLine($"Sample data (first {sampleCount} of {records.Count} records):");
            Console.WriteLine(new string('-', 80));

            for (int i = 0; i < sampleCount; i++)
            {
                var record = records[i];
                Console.WriteLine($"Record #{i}:");
                foreach (var kvp in record)
                {
                    var value = kvp.Value;
                    string displayValue;

                    if (value is string s)
                    {
                        displayValue = string.IsNullOrEmpty(s) ? "(empty)" : $"\"{s}\"";
                    }
                    else if (value is int intVal)
                    {
                        // Show both decimal and hex for integers
                        displayValue = $"{intVal} (0x{intVal:X})";
                    }
                    else
                    {
                        displayValue = value?.ToString() ?? "(null)";
                    }

                    Console.WriteLine($"  {kvp.Key,-12}: {displayValue}");
                }
                Console.WriteLine();
            }

            // If there are more records, show a summary of unique values for key fields
            if (records.Count > 10)
            {
                Console.WriteLine($"... and {records.Count - 10} more records");
                Console.WriteLine();

                // Show value distribution for some fields
                Console.WriteLine("Value distributions for key fields:");
                foreach (var field in fieldNames.Take(5))  // First 5 fields
                {
                    var values = records.Select(r => r[field]).ToList();
                    var uniqueValues = values.Distinct().ToList();

                    if (uniqueValues.Count <= 20)
                    {
                        var grouped = values.GroupBy(v => v).OrderByDescending(g => g.Count()).Take(10);
                        Console.WriteLine($"  {field}: {uniqueValues.Count} unique values");
                        foreach (var g in grouped)
                        {
                            var displayVal = g.Key is string str && string.IsNullOrEmpty(str) ? "(empty)" : g.Key?.ToString();
                            Console.WriteLine($"    {displayVal}: {g.Count()} occurrences");
                        }
                    }
                    else
                    {
                        var minVal = values.Where(v => v is int).Cast<int>().DefaultIfEmpty().Min();
                        var maxVal = values.Where(v => v is int).Cast<int>().DefaultIfEmpty().Max();
                        Console.WriteLine($"  {field}: {uniqueValues.Count} unique values (range: {minVal} to {maxVal})");
                    }
                }
            }

            Console.WriteLine();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  Error reading table: {ex.Message}");
            Console.WriteLine();
        }
    }

    Console.WriteLine("=================================================");
    Console.WriteLine("Exploration Complete");
    Console.WriteLine("=================================================");
}
catch (Exception ex)
{
    Console.WriteLine($"Error: {ex.Message}");
    Console.WriteLine(ex.StackTrace);
}
