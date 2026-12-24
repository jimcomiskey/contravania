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
    const int PaletteCycleCounts = 0xD181;
    const int Palette2Cycle = 0xD196;
    const int LevelHeaders = 0xB319;
    const int LevelHeaderBank = 2;
    const int LevelHeaderSize = 32;
    const int AltGraphicsTable = 0xCD2C;
    const int AltGraphicsBank = 2;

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

    // Background palette animation. The game advances LEVEL_PALETTE_CYCLE every 8 frames (wrapping at the count below)
    // and rewrites background palette 3 from the level header's four cycle indices, and background palette 2 (the red
    // flashing lights) from the shared level_palette_2_index table.
    public const int PaletteCycleFrames = 8;

    byte LevelHeaderByte(int addr) => prg[LevelHeaderBank * 0x4000 + (addr - 0x8000)];

    // LEVEL_SOLID_BG_COLLISION_CHECK (level header +$19): non-zero when the level's weapon items bounce off solid walls (the Jungle's do not).
    const int SolidCollisionCheckOffset = 0x19;
    public bool ItemsCollideWithWalls(int stage) => LevelHeaderByte(LevelHeaders + stage * LevelHeaderSize + SolidCollisionCheckOffset) != 0;

    byte[] ColorsOf(int index) => new byte[] {
        0x0F,
        Fixed(PaletteColors + index * 3),
        Fixed(PaletteColors + index * 3 + 1),
        Fixed(PaletteColors + index * 3 + 2),
    };

    // Number of distinct palette states the stage's background cycles through (4, or 3 for Waterfall).
    public int PaletteCycleCount(int stage) => Fixed(PaletteCycleCounts + stage);

    // Returns background palettes 0-3 for one state of the cycle. The level header (bank 2) holds the palettes in effect
    // until the alternate-graphics screen; past it the game switches to the $D19E record (altGraphics).
    public byte[][] GetBackgroundPalettes(int stage, int cycle, bool altGraphics = false) {
        int header = LevelHeaders + stage * LevelHeaderSize;
        int record = PaletteRecords + stage * 15;
        var result = new byte[4][];
        for (int p = 0; p < 4; p++) result[p] = ColorsOf(altGraphics ? Fixed(record + 7 + p) : LevelHeaderByte(header + 16 + p));
        result[3] = ColorsOf(altGraphics ? Fixed(record + 3 + cycle) : LevelHeaderByte(header + 12 + cycle));

        // The final level never cycles palette 2, and levels 2-7 stop once the alternate graphics have loaded.
        bool flashingLights = stage != 7 && (stage == 0 || !altGraphics);
        if (flashingLights) result[2] = ColorsOf(Fixed(Palette2Cycle + cycle));
        return result;
    }

    // Alternate graphics: when the camera reaches the screen named in the level header (+8), the game streams extra
    // pattern data over part of the CHR (the Jungle boss fortress). 5-byte entry per stage at $CD2C:
    // PPU address (2), bank 2 address (2), count of 32-byte chunks (1). Returns null when the stage has none.
    public (int PpuAddress, byte[] Data)? GetAltGraphics(int stage) {
        int entry = AltGraphicsTable + stage * 5;
        int count = Fixed(entry + 4);
        if (count == 0) return null;
        int ppu = Fixed(entry) | (Fixed(entry + 1) << 8);
        int src = (Fixed(entry + 2) | (Fixed(entry + 3) << 8)) - 0x8000 + AltGraphicsBank * 0x4000;
        return (ppu, prg[src..(src + count * 0x20)]);
    }

    // Returns a copy of the stage's CHR with the alternate graphics applied, or null if the stage has none.
    public byte[]? ApplyAltGraphics(int stage, byte[] chr) {
        var alt = GetAltGraphics(stage);
        if (alt == null) return null;
        var (ppu, data) = alt.Value;
        var result = (byte[])chr.Clone();
        for (int i = 0; i < data.Length && ppu + i < result.Length; i++) result[ppu + i] = data[i];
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
