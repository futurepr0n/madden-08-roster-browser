import sys
import struct

def parse_dds(path):
    with open(path, 'rb') as f:
        data = f.read(128)
    
    if data[0:4] != b'DDS ':
        print("Not a DDS file")
        return

    # Unpack header (assuming little endian)
    # 4s (Magic) + I (Size) + I (Flags) + I (Height) + I (Width) + I (Pitch) + I (Depth) + I (MipMaps) + 11I (Reserved)
    # PixelFormat (32 bytes): I (Size) + I (Flags) + 4s (FourCC) + I (RGBBitCount) + I (RMask) + I (GMask) + I (BMask) + I (AMask)
    # header (124) + magic (4) = 128
    # Magic (4s)
    # Size (I)
    # Flags (I)
    # Height (I)
    # Width (I)
    # Pitch (I)
    # Depth (I)
    # MipMaps (I)
    # Reserved1 (11I) = 44 bytes
    # PF_Size (I)
    # PF_Flags (I)
    # PF_FourCC (4s)
    # PF_RGBBitCount (I)
    # PF_RMask (I)
    # PF_GMask (I)
    # PF_BMask (I)
    # PF_AMask (I)
    # Caps (I)
    # Caps2 (I)
    # Caps3 (I)
    # Caps4 (I)
    # Reserved2 (I)
    
    # 4s + 7I + 11I + 2I + 4s + 5I + 5I = 4s + 30I + 4s
    # Total size = 4 + 120 + 4 = 128 bytes.
    header = struct.unpack('<4s7I11I2I4s5I5I', data[0:128])
    
    print(f"Magic: {header[0]}")
    print(f"Size: {header[1]}")
    print(f"Flags: {header[2]:08X}")
    print(f"Height: {header[3]}")
    print(f"Width: {header[4]}")
    print(f"Pitch: {header[5]}")
    print(f"MipMaps: {header[7]}")
    
    # Pixel Format
    pf_size = header[19]
    pf_flags = header[20]
    pf_fourcc = header[21]
    pf_bitcount = header[22]
    pf_rmask = header[23]
    pf_gmask = header[24]
    pf_bmask = header[25]
    pf_amask = header[26]
    
    print("\nPixel Format:")
    print(f"  Size: {pf_size}")
    print(f"  Flags: {pf_flags:08X}")
    print(f"  FourCC: {pf_fourcc}")
    print(f"  BitCount: {pf_bitcount}")
    print(f"  R Mask: {pf_rmask:08X}")
    print(f"  G Mask: {pf_gmask:08X}")
    print(f"  B Mask: {pf_bmask:08X}")
    print(f"  A Mask: {pf_amask:08X}")

parse_dds(sys.argv[1])
