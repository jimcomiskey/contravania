// Exports a stage as a Tiled map: one tile layer whose tile ids are the ROM's super-tile indices (+1),
// plus a generated tileset image with all 128 super-tiles. Everything is derived from the ROM at export time.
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

    public static void Run(string romPath, string outDir, int stageNumber) {
        var cartridge = new Cartridge(romPath);
        var scripts = new GraphicsScripts(cartridge.prgROM);
        var stageData = new StageData(cartridge.prgROM);
        var layout = new StageLayout(cartridge.prgROM);
        Directory.CreateDirectory(outDir);

        var stage = layout.Load(stageNumber);
        var (chr, _) = stageData.BuildChr(stageNumber, scripts);
        var palettes = stageData.GetPalettes(stageNumber)[..4];

        string name = StageData.Names[stageNumber];
        string tilesetFile = $"{name}_SuperTiles.png";
        var tileset = StageLayout.RenderTileset(stage, chr, palettes, 1, TilesetColumns, out int tw, out int th);
        PngWriter.Save(Path.Combine(outDir, tilesetFile), tileset, tw, th, 1);

        var spawns = new EnemySpawns(cartridge.prgROM);
        var grid = StageLayout.BuildGrid(stage, out int cols, out int rows);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine($"<map version=\"1.0\" orientation=\"orthogonal\" width=\"{cols}\" height=\"{rows}\" tilewidth=\"32\" tileheight=\"32\">");
        sb.AppendLine($" <properties><property name=\"SoldierGenerationTimer\" value=\"{spawns.SoldierGenerationTimer(stageNumber)}\"/></properties>");
        sb.AppendLine($" <tileset firstgid=\"1\" name=\"{name}SuperTiles\" tilewidth=\"32\" tileheight=\"32\" tilecount=\"{stage.Tiles.Length}\" columns=\"{TilesetColumns}\">");
        sb.AppendLine($"  <image source=\"{tilesetFile}\" width=\"{tw}\" height=\"{th}\"/>");
        sb.AppendLine(" </tileset>");
        sb.AppendLine($" <layer name=\"Background\" width=\"{cols}\" height=\"{rows}\">");
        sb.AppendLine("  <data encoding=\"csv\">");
        for (int r = 0; r < rows; r++) {
            var line = string.Join(",", Enumerable.Range(0, cols).Select(c => grid[r * cols + c] + 1));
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
                        int best = 0;
                        for (int dy = 0; dy < 2; dy++)
                            for (int dx = 0; dx < 2; dx++) {
                                int code = cells[r * 2 + dy, c * 2 + dx];
                                if (code == 2) best = 2;
                                else if (code != 0 && best == 0) best = code;
                            }
                        meta[r * cols + sc * 8 + c] = best switch { 1 => collisionFirstGid, 2 => collisionFirstGid + 2, 3 => collisionFirstGid + 4, _ => 0 };
                    }
                }
            }
        }
        AppendLayer(sb, "Meta", meta, cols, rows);
        AppendLayer(sb, "Destruction1", new int[cols * rows], cols, rows);
        AppendLayer(sb, "Destruction2", new int[cols * rows], cols, rows);

        var (placeholderTilesets, objectGroups) = TmxEnemies.Build(outDir, stageNumber, stage, spawns.Load(stageNumber, stage), 2000);
        sb.Insert(sb.ToString().IndexOf(" <layer name=\"Background\""), placeholderTilesets);
        sb.Append(objectGroups);
        sb.AppendLine("</map>");

        string path = Path.Combine(outDir, $"{name}.tmx");
        File.WriteAllText(path, sb.ToString());
        Console.WriteLine($"wrote {path} ({cols}x{rows} cells) and {tilesetFile}");
    }
}
