// Decodes sprite definitions from the ROM's sprite tables and renders them with the sprite pattern tables.
//
// Sprite codes $01-$7F index a table of 2-byte pointers at $B030 in bank 1 and codes $80+ the table that follows it.
// A sprite starts with its tile count, then one 4-byte entry per tile: Y offset, pattern tile, attributes, X offset
// (offsets are signed, relative to the enemy's position). An entry starting with $80 is a jump: its pointer holds the
// remaining tiles, which lets sprites share their lower body. The PPU is in 8x16 sprite mode, so a tile is the
// pair of 8x8 patterns starting at an even index, and the odd bit selects the pattern table.
namespace RomExtractor.Core;

public class SpriteSheets {
    public record Tile(int Y, int Index, int Attribute, int X);

    // Frames are drawn in cells whose center is the sprite's origin, so that mirroring a frame is mirroring its cell.
    // The cell is big enough for the tallest and widest rifle man frames.
    public const int CellWidth = 32, CellHeight = 48, OriginX = 16, OriginY = 32;

    // The rifle man frames in the order of the ROM's sniper_sprite_00 (regular and hiding rifle men) and sniper_sprite_01
    // (the one on the Jungle boss wall): peeking, crouching, rising, aiming straight, aiming up, aiming down and standing.
    public static readonly int[] SniperCodes = { 0x44, 0x45, 0x46, 0x43, 0x42, 0x41, 0x29 };
    public static readonly int[] BossSniperCodes = { 0x44, 0x45, 0x46, 0x2C, 0x42, 0x2D, 0x29 };

    // The running man frames in the order of the ROM's soldier_sprite_codes: six running frames, shooting standing, shooting
    // crouched, a water splash, a puddle, jumping and shot.
    public static readonly int[] SoldierCodes = { 0x3B, 0x3C, 0x3D, 0x3F, 0x3C, 0x3E, 0x40, 0x26, 0x73, 0x18, 0x28, 0x27 };

    // The item strip: the weapon items in the order of the ROM's weapons (rapid, machine, flame, spread, laser, barrier), the
    // falcon in each of the four sprite palettes it flashes through, and the flying capsule. Weapon items draw with sprite
    // palette 1 instead of the palettes of their tiles.
    public static readonly int[] ItemCodes = { 0x33, 0x34, 0x31, 0x2F, 0x32, 0x30, 0x4E, 0x4E, 0x4E, 0x4E, 0x4D };
    public static readonly int[] ItemPalettes = { 1, 1, 1, 1, 1, 1, 0, 1, 2, 3, -1 };
    public const int FalconFrame = 6, FalconPalettes = 4, CapsuleFrame = 10;

    // The strips use the sprite palettes of the stage they are exported for.
    public static string SniperFileName(int stage, bool boss) => $"Sprite_{(boss ? "BossSniper" : "Sniper")}_{StageData.Names[stage]}.png";

    public static string SoldierFileName(int stage) => $"Sprite_Soldier_{StageData.Names[stage]}.png";

    public static string ItemFileName(int stage) => $"Sprite_Items_{StageData.Names[stage]}.png";

    const int SpriteBank = 1, SpriteBankAddress = 0x8000, SpriteTable = 0xB030, SpriteTable1Offset = 0x7F * 2;
    const int HorizontalFlip = 0x40, VerticalFlip = 0x80;

    readonly byte[] prg;

    public SpriteSheets(byte[] prgRom) {
        prg = prgRom;
    }

    byte Read(int address) => prg[SpriteBank * 0x4000 + address - SpriteBankAddress];

    public List<Tile> Decode(int code) {
        int pointer = SpriteTable + (code < 0x80 ? (code - 1) * 2 : SpriteTable1Offset + (code - 0x80) * 2);
        int address = Read(pointer) | (Read(pointer + 1) << 8);
        int count = Read(address++);
        if (count == 0 || count == 0xFE) throw new InvalidDataException($"Sprite {code:X2} is not a regular sprite.");

        var tiles = new List<Tile>();
        for (int i = 0; i < count; i++) {
            if (Read(address) == 0x80) address = Read(address + 1) | (Read(address + 2) << 8);
            tiles.Add(new Tile((sbyte)Read(address), Read(address + 1), Read(address + 2), (sbyte)Read(address + 3)));
            address += 4;
        }
        return tiles;
    }

    // Renders the sprites side by side, each in a cell, facing the way the ROM's sprite definitions draw them.
    // Palettes are the 8 (4 background, then 4 sprite) of the stage the pattern tables belong to.
    // paletteOverrides gives a sprite palette for sprites the ROM draws with one (-1 for the palettes of the tiles).
    public Color[] RenderStrip(int[] codes, byte[] chr, byte[][] palettes, out int width, out int height, int[] paletteOverrides = null) {
        width = CellWidth * codes.Length;
        height = CellHeight;
        var pixels = new Color[width * height];
        var drawn = new bool[pixels.Length];

        for (int s = 0; s < codes.Length; s++) {
            // The NES draws earlier tiles in front of later ones.
            foreach (var tile in Decode(codes[s])) {
                int paletteOverride = paletteOverrides?[s] ?? -1;
                var palette = palettes[4 + (paletteOverride >= 0 ? paletteOverride : tile.Attribute & 3)];
                int pattern = (tile.Index & 1) * 0x1000 + (tile.Index & 0xFE) * 16;
                for (int row = 0; row < 16; row++) {
                    int source = pattern + (row < 8 ? row : row + 8);
                    int y = OriginY + tile.Y + ((tile.Attribute & VerticalFlip) != 0 ? 15 - row : row);
                    for (int col = 0; col < 8; col++) {
                        int value = ((chr[source] >> (7 - col)) & 1) | (((chr[source + 8] >> (7 - col)) & 1) << 1);
                        int x = s * CellWidth + OriginX + tile.X + ((tile.Attribute & HorizontalFlip) != 0 ? 7 - col : col);
                        if (value == 0 || y < 0 || y >= height || x < s * CellWidth || x >= (s + 1) * CellWidth || drawn[y * width + x]) continue;
                        pixels[y * width + x] = NesColors.Get(palette[value]);
                        drawn[y * width + x] = true;
                    }
                }
            }
        }
        return pixels;
    }

    // Writes the sprite strips the game uses on a stage into outDir.
    public static void Export(byte[] prgRom, string outDir, int stage) {
        var stageData = new StageData(prgRom);
        var (chr, _) = stageData.BuildChr(stage, new GraphicsScripts(prgRom));
        var palettes = stageData.GetPalettes(stage);
        var sheets = new SpriteSheets(prgRom);
        foreach (bool boss in new[] { false, true }) {
            var pixels = sheets.RenderStrip(boss ? BossSniperCodes : SniperCodes, chr, palettes, out int width, out int height);
            PngWriter.Save(Path.Combine(outDir, SniperFileName(stage, boss)), pixels, width, height, 1);
        }

        var soldier = sheets.RenderStrip(SoldierCodes, chr, palettes, out int soldierWidth, out int soldierHeight);
        PngWriter.Save(Path.Combine(outDir, SoldierFileName(stage)), soldier, soldierWidth, soldierHeight, 1);

        var items = sheets.RenderStrip(ItemCodes, chr, palettes, out int itemWidth, out int itemHeight, ItemPalettes);
        PngWriter.Save(Path.Combine(outDir, ItemFileName(stage)), items, itemWidth, itemHeight, 1);
    }
}
