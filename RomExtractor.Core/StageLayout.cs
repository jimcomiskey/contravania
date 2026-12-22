// Static decoder for Contra's stage layouts.
//
// Header: 32 bytes per stage at $B319 in PRG bank 2, copied by the game to $40-$5F.
//   +0 mode flag, +1 vertical-scroll flag ($41), +2/+3 screen pointer table ($42, bank 2),
//   +4/+5 super-tile definitions ($44, bank 3), +6/+7 super-tile attribute bytes ($46, bank 3),
//   +$18 screen count ($58).
// A screen is a map of super-tiles, 8 wide x 7 tall (horizontal stages) or 8 x 8 (vertical stage),
// compressed as: <$80 = literal super-tile index, $80-$EF = repeat next byte (b & $7F) times,
// $F0-$FF = copy 8 bytes from row (b & $0F) of the same screen.
// A super-tile is 16 tile numbers (4x4, row-major) plus one attribute byte covering the whole 32x32 px.
namespace RomExtractor.Core;

public class StageLayout {
    const int HeaderTable = 0xB319;
    const int ScreenBank = 2;
    const int TileBank = 3;

    readonly byte[] prg;

    public StageLayout(byte[] prgRom) {
        prg = prgRom;
    }

    byte Read(int bank, int addr) => prg[bank * 0x4000 + (addr - 0x8000)];
    int ReadWord(int bank, int addr) => Read(bank, addr) | (Read(bank, addr + 1) << 8);

    public class Stage {
        public int Number;
        public bool Vertical;
        public bool Indoor;
        // Screens in the pointer table. For horizontal outdoor stages this runs past LevelStopScreen into the boss area.
        public int ScreenCount;
        // Header byte $58: the screen at which scrolling stops.
        public int LevelStopScreen;
        // Header byte +8: the screen from which the alternate graphics (see StageData.GetAltGraphics) are in effect.
        public int AltGraphicsScreen;
        public int ScreenTable, TileDefs, Attributes;
        public byte CollisionLow, CollisionMid, CollisionHigh; // header bytes copied to $49-$4B
        public int Columns => 8;
        public int Rows => Vertical ? 8 : 7;
        // [screen][row * 8 + column] = super-tile index
        public byte[][] Screens;
        public byte[][] Tiles;      // [super-tile] = 16 tile numbers
        public byte[] Attribute;    // [super-tile]
    }

    public Stage Load(int stage, int superTileCount = 128) {
        int header = HeaderTable + stage * 32;
        var s = new Stage {
            Number = stage,
            Vertical = Read(ScreenBank, header + 1) != 0,
            Indoor = Read(ScreenBank, header) != 0,
            ScreenTable = ReadWord(ScreenBank, header + 2),
            TileDefs = ReadWord(ScreenBank, header + 4),
            Attributes = ReadWord(ScreenBank, header + 6),
            ScreenCount = Read(ScreenBank, header + 0x18),
            AltGraphicsScreen = Read(ScreenBank, header + 8),
            CollisionLow = Read(ScreenBank, header + 9),
            CollisionMid = Read(ScreenBank, header + 10),
            CollisionHigh = Read(ScreenBank, header + 11),
        };
        s.LevelStopScreen = s.ScreenCount;
        // The camera stops short of the end of the map: the boss area adds two more screens (Jungle: 11 -> 13, ending
        // exactly at the fortress wall). The pointer table has one more entry after that, which is not part of the stage.
        if (!s.Vertical && !s.Indoor)
            s.ScreenCount = s.LevelStopScreen + 2;

        s.Screens = new byte[s.ScreenCount][];
        for (int i = 0; i < s.ScreenCount; i++) {
            s.Screens[i] = DecodeScreen(ReadWord(ScreenBank, s.ScreenTable + i * 2), s.Columns * s.Rows);
        }

        s.Tiles = new byte[superTileCount][];
        s.Attribute = new byte[superTileCount];
        for (int i = 0; i < superTileCount; i++) {
            s.Tiles[i] = new byte[16];
            for (int t = 0; t < 16; t++) s.Tiles[i][t] = Read(TileBank, s.TileDefs + i * 16 + t);
            s.Attribute[i] = Read(TileBank, s.Attributes + i);
        }
        return s;
    }

    byte[] DecodeScreen(int ptr, int size) {
        var map = new byte[size];
        int x = 0;
        while (x < size) {
            byte b = Read(ScreenBank, ptr++);
            if (b < 0x80) {
                map[x++] = b;
            } else if (b < 0xF0) {
                byte value = Read(ScreenBank, ptr++);
                for (int n = b & 0x7F; n > 0 && x < size; n--) map[x++] = value;
            } else {
                int src = (b & 0x0F) * 8;
                for (int n = 0; n < 8 && x < size; n++) map[x++] = map[src + n];
            }
        }
        return map;
    }

    // Renders all screens of a horizontal stage side by side (or stacked, top = last screen, for vertical stages).
    public static Color[] Render(Stage stage, byte[] chr, byte[][] bgPalettes, int table, out int width, out int height) {
        int screenW = stage.Columns * 32, screenH = stage.Rows * 32;
        width = stage.Vertical ? screenW : screenW * stage.ScreenCount;
        height = stage.Vertical ? screenH * stage.ScreenCount : screenH;
        var pixels = new Color[width * height];

        for (int sc = 0; sc < stage.ScreenCount; sc++) {
            int originX = stage.Vertical ? 0 : sc * screenW;
            int originY = stage.Vertical ? (stage.ScreenCount - 1 - sc) * screenH : 0;
            for (int row = 0; row < stage.Rows; row++) {
                for (int col = 0; col < stage.Columns; col++) {
                    int st = stage.Screens[sc][row * stage.Columns + col] & 0x7F;
                    byte attr = stage.Attribute[st];
                    for (int ty = 0; ty < 4; ty++) {
                        for (int tx = 0; tx < 4; tx++) {
                            int tile = stage.Tiles[st][ty * 4 + tx];
                            int pal = (attr >> (((ty / 2) * 2 + (tx / 2)) * 2)) & 3;
                            DrawTile(pixels, width, originX + col * 32 + tx * 8, originY + row * 32 + ty * 8, chr, table * 0x1000 + tile * 16, bgPalettes[pal]);
                        }
                    }
                }
            }
        }
        return pixels;
    }

    // The game classifies the top-left tile of every 16x16 block (routine at $E000):
    // 0 -> 0, < $49 -> 1, < $4A -> 0, < $4B -> 2, else 3. Returns [row 0..13][column 0..15] for one screen (horizontal stages).
    public static byte[,] BuildCollision(Stage stage, int screen) {
        var cells = new byte[stage.Rows * 2, 16];
        for (int r = 0; r < stage.Rows; r++) {
            for (int c = 0; c < stage.Columns; c++) {
                int st = stage.Screens[screen][r * stage.Columns + c] & 0x7F;
                for (int cy = 0; cy < 2; cy++) {
                    for (int cx = 0; cx < 2; cx++) {
                        cells[r * 2 + cy, c * 2 + cx] = Classify(stage, stage.Tiles[st][cy * 8 + cx * 2]);
                    }
                }
            }
        }
        return cells;
    }

    // The engine's collision grid is 32x32, the game's is 16x16, so each 32x32 block is reduced by looking at its
    // top and bottom 16px rows separately. Returns the CollisionTiles id used by the TMX export, or -1 for no collision.
    //   solid strip in the top row  -> 0 Platform (the surface is the top of the block, even over water below it)
    //   water in the top row        -> 2 Water
    //   solid strip in bottom row   -> 3 PlatformHalfdrop (the surface is 16px down the block)
    //   code 3 in the top row       -> 4 Impassable
    // lossy is set when something is dropped: the two halves of a row differ, or a bottom row holds water/code 3 under an empty top row.
    public static int BlockCollisionId(byte[,] cells, int row, int col, out bool lossy) {
        int top = RowCode(cells, row * 2, col, out bool topMixed), bottom = RowCode(cells, row * 2 + 1, col, out bool bottomMixed);
        lossy = topMixed || bottomMixed || (top == 0 && (bottom == 2 || bottom == 3));
        if (top == 1) return 0;
        if (top == 2) return 2;
        if (top == 3) return 4;
        return bottom == 1 ? 3 : -1;
    }

    static int RowCode(byte[,] cells, int cellRow, int col, out bool mixed) {
        int a = cells[cellRow, col * 2], b = cells[cellRow, col * 2 + 1];
        mixed = a != b;
        if (a == 2 || b == 2) return 2;
        return a != 0 ? a : b;
    }

    static byte Classify(Stage stage, byte tile) {
        if (tile == 0) return 0;
        if (tile < stage.CollisionLow) return 1;
        if (tile < stage.CollisionMid) return 0;
        return (byte)(tile < stage.CollisionHigh ? 2 : 3);
    }

    // Packs a screen's collision cells the way the game stores them at $0680 (64 bytes per nametable, 4 cells per byte).
    public static byte[] PackCollision(byte[,] cells) {
        var packed = new byte[64];
        for (int r = 0; r < cells.GetLength(0); r++) {
            for (int c = 0; c < 16; c++) packed[r * 4 + c / 4] |= (byte)(cells[r, c] << (6 - 2 * (c % 4)));
        }
        return packed;
    }

    // Lays out every super-tile as a 32x32 image in a grid, ready to use as a Tiled tileset.
    public static Color[] RenderTileset(Stage stage, byte[] chr, byte[][] bgPalettes, int table, int columns, out int width, out int height) {
        int count = stage.Tiles.Length;
        int rows = (count + columns - 1) / columns;
        width = columns * 32;
        height = rows * 32;
        var pixels = new Color[width * height];
        for (int st = 0; st < count; st++) {
            int originX = (st % columns) * 32, originY = (st / columns) * 32;
            for (int ty = 0; ty < 4; ty++) {
                for (int tx = 0; tx < 4; tx++) {
                    int pal = (stage.Attribute[st] >> (((ty / 2) * 2 + (tx / 2)) * 2)) & 3;
                    DrawTile(pixels, width, originX + tx * 8, originY + ty * 8, chr, table * 0x1000 + stage.Tiles[st][ty * 4 + tx] * 16, bgPalettes[pal]);
                }
            }
        }
        return pixels;
    }

    // Returns the stage as one grid of super-tile indices, row-major (vertical stages put the last screen on top).
    public static byte[] BuildGrid(Stage stage, out int cols, out int rows) {
        cols = stage.Vertical ? stage.Columns : stage.Columns * stage.ScreenCount;
        rows = stage.Vertical ? stage.Rows * stage.ScreenCount : stage.Rows;
        var grid = new byte[cols * rows];
        for (int sc = 0; sc < stage.ScreenCount; sc++) {
            int colOffset = stage.Vertical ? 0 : sc * stage.Columns;
            int rowOffset = stage.Vertical ? (stage.ScreenCount - 1 - sc) * stage.Rows : 0;
            for (int r = 0; r < stage.Rows; r++) {
                for (int c = 0; c < stage.Columns; c++) {
                    grid[(rowOffset + r) * cols + colOffset + c] = (byte)(stage.Screens[sc][r * stage.Columns + c] & 0x7F);
                }
            }
        }
        return grid;
    }

    static void DrawTile(Color[] pixels, int width, int x0, int y0, byte[] chr, int addr, byte[] palette) {
        for (int row = 0; row < 8; row++) {
            for (int col = 0; col < 8; col++) {
                int idx = ((chr[addr + row] >> (7 - col)) & 1) | (((chr[addr + row + 8] >> (7 - col)) & 1) << 1);
                pixels[(y0 + row) * width + x0 + col] = NesColors.Get(palette[idx]);
            }
        }
    }
}
