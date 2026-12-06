// Per-stage data read straight from the fixed bank of Contra's PRG-ROM.
//
// Stage numbers ($30 in RAM): 0 Jungle, 1 Base 1, 2 Waterfall, 3 Base 2, 4 Snow Field,
// 5 Energy Zone, 6 Hangar, 7 Alien Lair, 8 (final screen).
//
// Graphics: pointer table at $C8E3 (2 bytes per stage) -> list of graphics-script entries,
//           loaded in order (later entries overwrite earlier CHR) and terminated by a byte >= $80.
// Palettes: 15-byte record per stage at $D19E; bytes 7..14 are 8 palette indices
//           (4 background then 4 sprite). Each index selects 3 colors at $D227 + index * 3;
//           color 0 of every palette is the universal $0F.
namespace RomExtractor.Core;

public class StageData {
    public const int StageCount = 9;
    public static readonly string[] Names = {
        "Jungle", "Base1", "Waterfall", "Base2", "SnowField", "EnergyZone", "Hangar", "AlienLair", "Final",
    };

    const int GraphicsPointerTable = 0xC8E3;
    const int PaletteRecords = 0xD19E;
    const int PaletteColors = 0xD227;

    readonly byte[] prg;

    public StageData(byte[] prgRom) {
        prg = prgRom;
    }

    byte Fixed(int addr) => prg[prg.Length - 0x4000 + (addr - 0xC000)];

    public List<int> GetGraphicsEntries(int stage) {
        int ptr = Fixed(GraphicsPointerTable + stage * 2) | (Fixed(GraphicsPointerTable + stage * 2 + 1) << 8);
        var entries = new List<int>();
        while (Fixed(ptr) < 0x80) entries.Add(Fixed(ptr++));
        return entries;
    }

    // Returns 8 palettes (0-3 background, 4-7 sprite) of 4 NES color indices each.
    public byte[][] GetPalettes(int stage) {
        var result = new byte[8][];
        for (int p = 0; p < 8; p++) {
            int index = Fixed(PaletteRecords + stage * 15 + 7 + p);
            result[p] = new byte[] {
                0x0F,
                Fixed(PaletteColors + index * 3),
                Fixed(PaletteColors + index * 3 + 1),
                Fixed(PaletteColors + index * 3 + 2),
            };
        }
        return result;
    }

    // Applies the stage's graphics scripts in order to a blank 8KB CHR image.
    public (byte[] Chr, bool[] Written) BuildChr(int stage, GraphicsScripts scripts) {
        var chr = new byte[0x2000];
        var written = new bool[0x2000];
        foreach (int entry in GetGraphicsEntries(stage)) {
            foreach (var block in scripts.Decode(entry)) {
                for (int i = 0; i < block.Data.Length; i++) {
                    int addr = block.PpuAddress + i;
                    if (addr >= 0x2000) continue;
                    chr[addr] = block.Data[i];
                    written[addr] = true;
                }
            }
        }
        return (chr, written);
    }
}
