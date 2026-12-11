using System.Text;
var path = args.Length > 0 ? args[0] : @"C:\Users\Mark\Development\fatboy-football\tools\madden-08-roster-browser\Madden08.Server\samples\GAMEDATA-modded-good.dat";
using var fs = File.OpenRead(path);
using var reader = new BinaryReader(fs);
Console.WriteLine($"File: {path}");
Console.WriteLine($"Total size: {fs.Length}");
while (reader.BaseStream.Position < reader.BaseStream.Length)
{
    var chunkStart = reader.BaseStream.Position;
    var typeBytes = reader.ReadBytes(4);
    if (typeBytes.Length < 4) break;
    var type = Encoding.ASCII.GetString(typeBytes);
    var size = reader.ReadInt32();
    Console.WriteLine($"  Chunk at 0x{chunkStart:X}: {type} size={size} (0x{size:X})");
    if (size <= 0 || size > fs.Length) break;
    reader.BaseStream.Seek(chunkStart + size, SeekOrigin.Begin);
}
Console.WriteLine($"Final position: {reader.BaseStream.Position} (0x{reader.BaseStream.Position:X})");
Console.WriteLine($"Remaining: {fs.Length - reader.BaseStream.Position}");
