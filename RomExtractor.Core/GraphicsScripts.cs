// Static decoder for Contra's PPU graphics scripts (the loader at $C9A3 in the fixed bank).
//
// Table of 27 entries at $C950, 3 bytes each: pointer lo, pointer hi, flags/bank
//   bank = byte2 & 7 (switchable bank mapped at $8000; pointers >= $C000 are in the fixed bank)
//   bit 7 of byte2 = bit-reverse every data byte, and the block header is 4 bytes instead of 2
// Script: repeated blocks of
//   header: PPU address (little endian)
//   commands: $FF = end of script, $7F = end of block (new header follows),
//             $80|n = n literal bytes follow, n (1..$7E) = repeat the next byte n times
namespace RomExtractor.Core;

public class GraphicsScripts {
    public const int EntryCount = 27;
    const int TableAddress = 0xC950;

    public record Block(ushort PpuAddress, byte[] Data);

    readonly byte[] prg;

    public GraphicsScripts(byte[] prgRom) {
        prg = prgRom;
    }

    byte Read(int bank, int addr) {
        return addr >= 0xC000
            ? prg[prg.Length - 0x4000 + (addr - 0xC000)]
            : prg[bank * 0x4000 + (addr - 0x8000)];
    }

    public (int Pointer, int Bank, bool Reverse) GetEntry(int entry) {
        int t = TableAddress + entry * 3;
        int ptr = Read(7, t) | (Read(7, t + 1) << 8);
        int flags = Read(7, t + 2);
        return (ptr, flags & 7, (flags & 0x80) != 0);
    }

    public List<Block> Decode(int entry) {
        var (ptr, bank, reverse) = GetEntry(entry);
        var blocks = new List<Block>();
        var data = new List<byte>();

        while (true) {
            ushort ppu = (ushort)(Read(bank, ptr) | (Read(bank, ptr + 1) << 8));
            ptr += reverse ? 4 : 2;
            data.Clear();

            while (true) {
                int c = Read(bank, ptr);
                if (c == 0xFF) {
                    blocks.Add(new Block(ppu, data.ToArray()));
                    return blocks;
                }
                if (c == 0x7F) {
                    ptr++;
                    break;
                }
                if ((c & 0x80) != 0) {
                    int n = c & 0x7F;
                    for (int i = 1; i <= n; i++) data.Add(Fix(Read(bank, ptr + i), reverse));
                    ptr += n + 1;
                } else {
                    int n = c == 0 ? 256 : c;
                    byte value = Fix(Read(bank, ptr + 1), reverse);
                    for (int i = 0; i < n; i++) data.Add(value);
                    ptr += 2;
                }
            }
            blocks.Add(new Block(ppu, data.ToArray()));
        }
    }

    static byte Fix(byte b, bool reverse) {
        if (!reverse) return b;
        int r = 0;
        for (int i = 0; i < 8; i++) r |= ((b >> i) & 1) << (7 - i);
        return (byte)r;
    }
}
