using System;
using System.IO;

namespace MaddenTool
{
    class Program
    {
        static void Main(string[] args)
        {
            var fileName = "extracted_bears.mmap";
            if (!File.Exists(fileName)) return;
            var data = File.ReadAllBytes(fileName);
            
            Console.WriteLine("Scanning palette region (86000+) for Bears colors...");
            
            // Navy: 0B 16 2A (RGB)
            // Orange: C8 38 03 (RGB)
            
            // We search for just the 3 color bytes, consecutive
            // But they might be spaced by Alpha.
            // Format 1: R G B A
            // Format 2: B G R A
            // Format 3: A R G B
            
            for (int i = 86000; i < data.Length - 4; i++) {
                // Check for Navy
                // RGB
                if (data[i] == 0x0B && data[i+1] == 0x16 && data[i+2] == 0x2A) Console.WriteLine($"Found Navy RGB at {i}");
                // BGR
                if (data[i] == 0x2A && data[i+1] == 0x16 && data[i+2] == 0x0B) Console.WriteLine($"Found Navy BGR at {i}");
                
                // Orange
                // RGB
                if (data[i] == 0xC8 && data[i+1] == 0x38 && data[i+2] == 0x03) Console.WriteLine($"Found Orange RGB at {i}");
                 // BGR
                if (data[i] == 0x03 && data[i+1] == 0x38 && data[i+2] == 0xC8) Console.WriteLine($"Found Orange BGR at {i}");
                
                // Check if spaced by Alpha (X, A, Y, A...) unlikely
            }
        }
    }
}
