using Madden08.API.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Madden08.API.Tests.IO;

[TestClass]
public class EAMaddenRefPackTests
{
    [TestMethod]
    public void Decompress_LiteralOnlyE0Command_DecompressesCorrectly()
    {
        // Classic RefPack: E0..FB = literal-only command
        // 0xE0 = ((0xE0 & 0x1F) << 2) + 4 = (0 << 2) + 4 = 4 literal bytes
        // followed by "TEST" then stop code 0xFC
        byte[] compressed = { 0xE0, (byte)'T', (byte)'E', (byte)'S', (byte)'T', 0xFC };
        int expectedSize = 4;

        byte[] result = EAMaddenRefPack.Decompress(compressed, expectedSize);

        Assert.AreEqual(expectedSize, result.Length);
        Assert.AreEqual("TEST", System.Text.Encoding.ASCII.GetString(result));
    }

    [TestMethod]
    public void Decompress_StopCodeFC_StopsDecompression()
    {
        // 0xFC = stop code with 0 trailing literals
        // 0xE0 = 4 literal bytes, then 0xFC stop
        byte[] compressed = { 0xE0, (byte)'H', (byte)'E', (byte)'L', (byte)'P', 0xFC, 0xFF, 0xFF };
        int expectedSize = 4;

        byte[] result = EAMaddenRefPack.Decompress(compressed, expectedSize);

        Assert.AreEqual(expectedSize, result.Length);
        Assert.AreEqual("HELP", System.Text.Encoding.ASCII.GetString(result));
    }

    [TestMethod]
    public void Decompress_StopCodeFD_CopiesOneTrailingLiteral()
    {
        // 0xFD = stop code with 1 trailing literal (0xFD & 0x03 = 1)
        byte[] compressed = { 0xE0, (byte)'A', (byte)'B', (byte)'C', (byte)'D', 0xFD, (byte)'E' };
        int expectedSize = 5;

        byte[] result = EAMaddenRefPack.Decompress(compressed, expectedSize);

        Assert.AreEqual(expectedSize, result.Length);
        Assert.AreEqual("ABCDE", System.Text.Encoding.ASCII.GetString(result));
    }

    [TestMethod]
    public void Decompress_WithRefPackHeader_SkipsHeader()
    {
        // Test with 0xFB header (4 bytes): 0xFB + 3 bytes size
        // Then 0xE0 literal command with "OK" + 2 padding bytes, then stop
        byte[] compressed = { 0xFB, 0x04, 0x00, 0x00, 0xE0, (byte)'O', (byte)'K', (byte)'!', (byte)'!', 0xFC };
        int expectedSize = 4;

        byte[] result = EAMaddenRefPack.Decompress(compressed, expectedSize);

        Assert.AreEqual(expectedSize, result.Length);
        Assert.AreEqual("OK!!", System.Text.Encoding.ASCII.GetString(result));
    }

    [TestMethod]
    public void Decompress_WithStandardHeader_SkipsHeader()
    {
        // Test with 0x10 0xFB header (5 bytes)
        byte[] compressed = { 0x10, 0xFB, 0x04, 0x00, 0x00, 0xE0, (byte)'Y', (byte)'E', (byte)'S', (byte)'!', 0xFC };
        int expectedSize = 4;

        byte[] result = EAMaddenRefPack.Decompress(compressed, expectedSize);

        Assert.AreEqual(expectedSize, result.Length);
        Assert.AreEqual("YES!", System.Text.Encoding.ASCII.GetString(result));
    }

    [TestMethod]
    public void IsTdbSignature_ValidSignature_ReturnsTrue()
    {
        byte[] data = { (byte)'D', (byte)'B', 0x00, 0x00 };
        Assert.IsTrue(EAMaddenRefPack.IsTdbSignature(data));
    }

    [TestMethod]
    public void IsTdbSignature_InvalidSignature_ReturnsFalse()
    {
        byte[] data = { (byte)'X', (byte)'Y', 0x00, 0x00 };
        Assert.IsFalse(EAMaddenRefPack.IsTdbSignature(data));
    }

    [TestMethod]
    public void IsMmapSignature_ValidSignature_ReturnsTrue()
    {
        byte[] data = { (byte)'M', (byte)'M', (byte)'A', (byte)'P' };
        Assert.IsTrue(EAMaddenRefPack.IsMmapSignature(data));
    }

    [TestMethod]
    public void IsMmapSignature_InvalidSignature_ReturnsFalse()
    {
        byte[] data = { (byte)'D', (byte)'D', (byte)'S', (byte)' ' };
        Assert.IsFalse(EAMaddenRefPack.IsMmapSignature(data));
    }

    [TestMethod]
    public void IsZlibCompressed_ValidHeader_ReturnsTrue()
    {
        byte[] data = { 0x78, 0x9C, 0x00, 0x00 };
        Assert.IsTrue(EAMaddenRefPack.IsZlibCompressed(data));
    }

    [TestMethod]
    public void IsZlibCompressed_InvalidHeader_ReturnsFalse()
    {
        byte[] data = { 0xFB, 0x00, 0x00, 0x00 };
        Assert.IsFalse(EAMaddenRefPack.IsZlibCompressed(data));
    }

    [TestMethod]
    public void IsRefPackCompressed_FBHeader_ReturnsTrue()
    {
        byte[] data = { 0xFB, 0x00, 0x00, 0x00 };
        Assert.IsTrue(EAMaddenRefPack.IsRefPackCompressed(data));
    }

    [TestMethod]
    public void IsRefPackCompressed_StandardHeader_ReturnsTrue()
    {
        byte[] data = { 0x10, 0xFB, 0x00, 0x00, 0x00 };
        Assert.IsTrue(EAMaddenRefPack.IsRefPackCompressed(data));
    }

    [TestMethod]
    public void Decompress_ShortMatch_00to7F()
    {
        // 00..7F: 2-byte command (short match with optional literals)
        // Format: literalLen = b0 & 0x03, matchLen = ((b0 & 0x1C) >> 2) + 3, offset = ((b0 & 0x60) << 3) + b1 + 1
        // First output 4 literal bytes with E0 command, then use short match
        // 0xE0 = 4 literals "ABCD"
        // 0x00 0x03 = 0 literals, match 3 bytes ((0 & 0x1C) >> 2 + 3 = 3), offset = (0 << 3) + 3 + 1 = 4
        // This copies 3 bytes from offset 4 back = "ABC"
        byte[] compressed = { 0xE0, (byte)'A', (byte)'B', (byte)'C', (byte)'D', 0x00, 0x03, 0xFC };
        int expectedSize = 7;

        byte[] result = EAMaddenRefPack.Decompress(compressed, expectedSize);

        Assert.AreEqual(expectedSize, result.Length);
        Assert.AreEqual("ABCDABC", System.Text.Encoding.ASCII.GetString(result));
    }

    [TestMethod]
    public void Decompress_MediumMatch_80toBF()
    {
        // 80..BF: 3-byte command (medium match)
        // literalLen = (b1 >> 6) & 0x03, matchLen = (b0 & 0x3F) + 4, offset = ((b1 & 0x3F) << 8) + b2 + 1
        // 0xE0 = 4 literals "AAAA"
        // 0x80 0x03 0x03 = 0 literals (0x03 >> 6 = 0), match 4 bytes (0x80 & 0x3F + 4 = 4), offset = (3 << 8) + 3 + 1 = 0x304 = 772
        // But that offset is too big! Let's use:
        // 0x80 0x00 0x03 = 0 literals, match 4 bytes, offset = (0 << 8) + 3 + 1 = 4
        byte[] compressed = { 0xE0, (byte)'W', (byte)'X', (byte)'Y', (byte)'Z', 0x80, 0x00, 0x03, 0xFC };
        int expectedSize = 8;

        byte[] result = EAMaddenRefPack.Decompress(compressed, expectedSize);

        Assert.AreEqual(expectedSize, result.Length);
        Assert.AreEqual("WXYZWXYZ", System.Text.Encoding.ASCII.GetString(result));
    }
}
