// Exports a stage as a Tiled map: one tile layer whose tile ids are the ROM's super-tile indices (+1),
// plus a generated tileset image with all 128 super-tiles. Everything is derived from the ROM at export time.
namespace RomExtractor.Core;

public static class TmxExporter {
    const int TilesetColumns = 16;

    static string BuildCollisionTileset(int firstGid, string image, string[] props) {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($" <tileset firstgid=\"{firstGid}\" name=\"CollisionTiles\" tilewidth=\"32\" tileheight=\"32\" tilecount=\"5\" columns=\"5\">");
        sb.AppendLine($"  <image source=\"{image}\" width=\"160\" height=\"32\"/>");
        for (int i = 0; i < props.Length; i++)
            sb.AppendLine($"  <tile id=\"{i}\"><properties><property name=\"Collision\" value=\"{props[i]}\" /></properties></tile>");
        sb.AppendLine(" </tileset>");
        return sb.ToString();
    }

    static void AppendLayer(System.Text.StringBuilder sb, string name, int[] data, int cols, int rows) {
        sb.AppendLine($" <layer name=\"{name}\" width=\"{cols}\" height=\"{rows}\">");
        sb.AppendLine("  <data encoding=\"csv\">");
        for (int r = 0; r < rows; r++)
            sb.AppendLine(string.Join(",", Enumerable.Range(0, cols).Select(c => data[r * cols + c])) + (r < rows - 1 ? "," : ""));
        sb.AppendLine("</data>");
        sb.AppendLine(" </layer>");
    }

    // Returns the path of the written TMX.
    public static string Run(byte[] prgRom, string outDir, int stageNumber) {
        var scripts = new GraphicsScripts(prgRom);
        var stageData = new StageData(prgRom);
        var layout = new StageLayout(prgRom);
        Directory.CreateDirectory(outDir);

        var stage = layout.Load(stageNumber);
        var (chr, _) = stageData.BuildChr(stageNumber, scripts);
        string name = StageData.Names[stageNumber];
        string tilesetFile = $"{name}_SuperTiles.png";
        // Past the alternate-graphics screen the game's CHR changes, so those screens use a second copy of the
        // super-tiles (gid + tileCount) rendered with the altered CHR.
        int baseTileCount = stage.Tiles.Length;
        var altChr = stage.Vertical || stage.Indoor ? null : stageData.ApplyAltGraphics(stageNumber, chr);

        // One tileset image per state of the game's background palette cycle; identical states share a file.
        int cycleCount = stageData.PaletteCycleCount(stageNumber);
        var frameFiles = new List<string>();
        var frameImages = new List<Color[]>();
        int tw = 0, th = 0;
        for (int cycle = 0; cycle < cycleCount; cycle++) {
            var tileset = StageLayout.RenderTileset(stage, chr, stageData.GetBackgroundPalettes(stageNumber, cycle), 1, TilesetColumns, out tw, out th);
            if (altChr != null) {
                var altTileset = StageLayout.RenderTileset(stage, altChr, stageData.GetBackgroundPalettes(stageNumber, cycle, true), 1, TilesetColumns, out _, out int altHeight);
                tileset = tileset.Concat(altTileset).ToArray();
                th += altHeight;
            }
            int same = -1;
            for (int i = 0; i < frameImages.Count && same < 0; i++)
                if (System.Runtime.InteropServices.MemoryMarshal.AsBytes(frameImages[i].AsSpan()).SequenceEqual(System.Runtime.InteropServices.MemoryMarshal.AsBytes(tileset.AsSpan()))) same = i;
            if (same >= 0) {
                frameFiles.Add(frameFiles[same]);
            } else {
                string file = cycle == 0 ? tilesetFile : $"{name}_SuperTiles{cycle}.png";
                PngWriter.Save(Path.Combine(outDir, file), tileset, tw, th, 1);
                frameFiles.Add(file);
            }
            frameImages.Add(tileset);
        }

        var spawns = new EnemySpawns(prgRom);
        var grid = StageLayout.BuildGrid(stage, out int cols, out int rows);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine($"<map version=\"1.0\" orientation=\"orthogonal\" width=\"{cols}\" height=\"{rows}\" tilewidth=\"32\" tileheight=\"32\">");
        // TilesetFrames lists the tileset image of each palette cycle state, in order; it is omitted when the stage's background never changes.
        string frames = frameFiles.Distinct().Count() > 1 ? $"<property name=\"TilesetFrames\" value=\"{string.Join(",", frameFiles)}\"/><property name=\"TilesetFrameTicks\" value=\"{StageData.PaletteCycleFrames}\"/>" : "";
        string itemWalls = $"<property name=\"ItemsCollideWithWalls\" value=\"{(stageData.ItemsCollideWithWalls(stageNumber) ? 1 : 0)}\"/>";
        sb.AppendLine($" <properties>{frames}{itemWalls}</properties>");
        sb.AppendLine($" <tileset firstgid=\"1\" name=\"{name}SuperTiles\" tilewidth=\"32\" tileheight=\"32\" tilecount=\"{th / 32 * TilesetColumns}\" columns=\"{TilesetColumns}\">");
        sb.AppendLine($"  <image source=\"{tilesetFile}\" width=\"{tw}\" height=\"{th}\"/>");
        sb.AppendLine(" </tileset>");
        sb.AppendLine($" <layer name=\"Background\" width=\"{cols}\" height=\"{rows}\">");
        sb.AppendLine("  <data encoding=\"csv\">");
        int altFirstColumn = stage.AltGraphicsScreen * stage.Columns;
        for (int r = 0; r < rows; r++) {
            var line = string.Join(",", Enumerable.Range(0, cols).Select(c => grid[r * cols + c] + 1 + (altChr != null && c >= altFirstColumn ? baseTileCount : 0)));
            sb.AppendLine(line + (r < rows - 1 ? "," : ""));
        }
        sb.AppendLine("</data>");
        sb.AppendLine(" </layer>");

        // Collision tileset: ids 0..4 mirror the engine's CollisionTiles (Platform, Platform, Water, Halfdrop, Impassable).
        const int collisionFirstGid = 1000;
        string collisionFile = "CollisionTiles.png";
        var collisionPixels = new Color[5 * 32 * 32];
        Color[] colors = { new(255, 0, 0, 160), new(255, 128, 0, 160), new(0, 128, 255, 160), new(255, 255, 0, 160), new(0, 255, 0, 160) };
        for (int t = 0; t < 5; t++)
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                    collisionPixels[y * 160 + t * 32 + x] = colors[t];
        PngWriter.Save(Path.Combine(outDir, collisionFile), collisionPixels, 160, 32, 1);
        string[] collisionProps = { "Platform", "Platform", "Platform\" /><property name=\"WaterTile\" value=\"Yes", "PlatformHalfdrop", "Impassable" };
        sb.Insert(sb.ToString().IndexOf(" <layer name=\"Background\""), BuildCollisionTileset(collisionFirstGid, collisionFile, collisionProps));

        var meta = new int[cols * rows];
        if (!stage.Vertical) {
            for (int sc = 0; sc < stage.ScreenCount; sc++) {
                var cells = StageLayout.BuildCollision(stage, sc);
                for (int r = 0; r < rows; r++) {
                    for (int c = 0; c < 8; c++) {
                        int id = StageLayout.BlockCollisionId(cells, r, c, out _);
                        meta[r * cols + sc * 8 + c] = id < 0 ? 0 : collisionFirstGid + id;
                    }
                }
            }
        }
        AppendLayer(sb, "Meta", meta, cols, rows);
        AppendLayer(sb, "Destruction1", new int[cols * rows], cols, rows);
        AppendLayer(sb, "Destruction2", new int[cols * rows], cols, rows);

        var bossWall = new BossWall(prgRom);
        var (placeholderTilesets, objectGroups) = TmxEnemies.Build(outDir, stageNumber, stage, spawns.Load(stageNumber, stage), 2000, bossWall, altChr != null ? baseTileCount : 0);
        sb.Insert(sb.ToString().IndexOf(" <layer name=\"Background\""), placeholderTilesets);
        sb.Append(objectGroups);
        sb.Append(TmxEnemies.BuildSoldierGenerator(stageNumber, spawns, bossWall));
        sb.AppendLine("</map>");

        string path = Path.Combine(outDir, $"{name}.tmx");
        File.WriteAllText(path, sb.ToString());
        return path;
    }
}
