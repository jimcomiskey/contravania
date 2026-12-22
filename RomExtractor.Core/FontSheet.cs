// Extracts the ROM's text font: the digits, a period and the capital letters the title screen draws its credits with.
//
// Graphics script 1 loads the title screen graphics, and the font sits in pattern table 1 (PPU $1000) the way ASCII
// does: '0'-'9' are tiles $30-$39, '.' is tile $40, 'A'-'Z' are tiles $41-$5A. Every glyph is one 8x8 tile.
namespace RomExtractor.Core;

public static class FontSheet {
    public const string FileName = "Font.png";

    // The glyphs in the order they are laid out in the exported sheet, row after row.
    public const string Characters = "0123456789.ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    public const int GlyphSize = 8, Columns = 16;

    const int TitleGraphicsEntry = 1, PatternTable1 = 0x1000;

    static int TileOf(char c) => c == '.' ? 0x40 : c;

    // Glyph pixels are exported white so the game can tint them with a color.
    public static void Export(byte[] prgRom, string outDir) {
        var chr = new byte[0x2000];
        foreach (var block in new GraphicsScripts(prgRom).Decode(TitleGraphicsEntry))
            for (int i = 0; i < block.Data.Length && block.PpuAddress + i < chr.Length; i++) chr[block.PpuAddress + i] = block.Data[i];

        int rows = (Characters.Length + Columns - 1) / Columns;
        int width = Columns * GlyphSize, height = rows * GlyphSize;
        var pixels = new Color[width * height];

        for (int g = 0; g < Characters.Length; g++) {
            int tile = PatternTable1 + TileOf(Characters[g]) * 16;
            for (int row = 0; row < GlyphSize; row++) {
                for (int col = 0; col < GlyphSize; col++) {
                    int value = ((chr[tile + row] >> (7 - col)) & 1) | (((chr[tile + row + 8] >> (7 - col)) & 1) << 1);
                    int x = (g % Columns) * GlyphSize + col, y = (g / Columns) * GlyphSize + row;
                    pixels[y * width + x] = value == 0 ? new Color(0, 0, 0, 0) : new Color(255, 255, 255, 255);
                }
            }
        }
        PngWriter.Save(Path.Combine(outDir, FileName), pixels, width, height, 1);
    }
}
