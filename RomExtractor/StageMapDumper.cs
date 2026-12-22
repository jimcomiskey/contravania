// Writes one stitched PNG per stage, built only from static ROM data.
public static class StageMapDumper {
    public static void Run(string romPath, string outDir, int scale, bool overlay = false) {
        var cartridge = new Cartridge(romPath);
        var scripts = new GraphicsScripts(cartridge.prgROM);
        var stageData = new StageData(cartridge.prgROM);
        var layout = new StageLayout(cartridge.prgROM);
        Directory.CreateDirectory(outDir);

        for (int n = 0; n < 8; n++) {
            var stage = layout.Load(n);
            var (chr, _) = stageData.BuildChr(n, scripts);
            var palettes = stageData.GetPalettes(n);
            var pixels = StageLayout.Render(stage, chr, palettes[..4], 1, out int width, out int height);
            if (overlay && !stage.Vertical) {
                for (int sc = 0; sc < stage.ScreenCount; sc++) {
                    var cells = StageLayout.BuildCollision(stage, sc);
                    for (int cy = 0; cy < cells.GetLength(0); cy++) {
                        for (int cx = 0; cx < 16; cx++) {
                            if (cells[cy, cx] == 0) continue;
                            var tint = cells[cy, cx] == 1 ? new Color(255, 0, 0, 255) : cells[cy, cx] == 2 ? new Color(0, 128, 255, 255) : new Color(0, 255, 0, 255);
                            for (int y = 0; y < 16; y++) {
                                for (int x = 0; x < 16; x++) {
                                    bool edge = x == 0 || y == 0;
                                    var p = pixels[(cy * 16 + y) * width + sc * 256 + cx * 16 + x];
                                    pixels[(cy * 16 + y) * width + sc * 256 + cx * 16 + x] = edge ? tint : new Color((byte)((p.R + tint.R) / 2), (byte)((p.G + tint.G) / 2), (byte)((p.B + tint.B) / 2), 255);
                                }
                            }
                        }
                    }
                }
            }
            if (!stage.Vertical) {
                var counts = new int[4];
                for (int sc = 0; sc < stage.ScreenCount; sc++) foreach (byte b in StageLayout.BuildCollision(stage, sc)) counts[b]++;
                Console.WriteLine($"  collision cells: none={counts[0]} code1={counts[1]} code2={counts[2]} code3={counts[3]}");
            }
            string path = Path.Combine(outDir, $"{(overlay ? "collision" : "map")}{n}_{StageData.Names[n]}.png");
            PngWriter.Save(path, pixels, width, height, scale);
            Console.WriteLine($"stage {n} {StageData.Names[n],-10} {(stage.Vertical ? "vertical" : "horizontal")} screens={stage.ScreenCount} -> {width}x{height} {path}");
        }
    }
}
