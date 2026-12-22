// Console-only diagnostics for the scripted enemy spawns.
public static class EnemySpawnReport {
    static readonly string[] Digits = {
        "111101101101111", "010110010010111", "111001111100111", "111001111001111",
        "101101111001001", "111100111001111", "111100111101111", "111001001001001",
        "111101111101111", "111101111001111", "111101111101101", "110101110101110",
        "111100100100111", "110101101101110", "111100110100111", "111100110100100" };

    static void DrawHex(Color[] pixels, int width, int height, int x, int y, int value, Color color) {
        foreach (int nibble in new[] { value >> 4, value & 0xF }) {
            for (int i = 0; i < 15; i++) {
                if (Digits[nibble][i] != '1') continue;
                int px = x + i % 3, py = y + i / 3;
                if (px >= 0 && px < width && py >= 0 && py < height) pixels[py * width + px] = color;
            }
            x += 4;
        }
    }

    // Draws each scripted spawn on the stitched stage map: a marker at the world position plus the type id in hex.
    public static void RenderOverlay(string romPath, string outDir) {
        var cartridge = new Cartridge(romPath);
        var scripts = new GraphicsScripts(cartridge.prgROM);
        var stageData = new StageData(cartridge.prgROM);
        var layout = new StageLayout(cartridge.prgROM);
        var spawner = new EnemySpawns(cartridge.prgROM);
        Directory.CreateDirectory(outDir);
        for (int n = 0; n < 8; n++) {
            var stage = layout.Load(n);
            if (stage.Vertical || stage.Indoor) continue;
            var (chr, _) = stageData.BuildChr(n, scripts);
            var pixels = StageLayout.Render(stage, chr, stageData.GetPalettes(n)[..4], 1, out int width, out int height);
            foreach (var s in spawner.Load(n, stage)) {
                for (int i = -2; i <= 2; i++) {
                    foreach (var (px, py) in new[] { (s.X + i, s.Y), (s.X, s.Y + i) })
                        if (px >= 0 && px < width && py >= 0 && py < height) pixels[py * width + px] = new Color(255, 0, 255, 255);
                }
                DrawHex(pixels, width, height, s.X + 3, s.Y - 7, s.Type, new Color(255, 255, 0, 255));
            }
            // Split into 3-screen chunks at 2x so the type labels are legible.
            for (int chunk = 0; chunk * 768 < width; chunk++) {
                int cw = Math.Min(768, width - chunk * 768);
                var part = new Color[cw * height];
                for (int y = 0; y < height; y++) Array.Copy(pixels, y * width + chunk * 768, part, y * cw, cw);
                string path = Path.Combine(outDir, $"spawns{n}_{StageData.Names[n]}_{chunk}.png");
                PngWriter.Save(path, part, cw, height, 2);
                Console.WriteLine($"wrote {path}");
            }
        }
    }

    public static void Dump(string romPath, int stageNumber) {
        var cartridge = new Cartridge(romPath);
        var stage = new StageLayout(cartridge.prgROM).Load(stageNumber);
        var decoder = new EnemySpawns(cartridge.prgROM);
        var spawns = decoder.Load(stageNumber, stage);
        string kind = stage.Indoor ? "indoor" : stage.Vertical ? "vertical" : "horizontal";
        Console.WriteLine($"stage {stageNumber} {StageData.Names[stageNumber]} ({kind}): {spawns.Count} spawns, soldier generator timer=${decoder.SoldierGenerationTimer(stageNumber):X2}");
        foreach (var s in spawns) {
            string attribute = s.Type is 0 or 2 or 3 ? EnemySpawns.WeaponNames[s.Attribute & 7] : $"{s.Attribute:X}";
            Console.WriteLine($"  screen {s.Screen,2} trigger=${s.Trigger:X2}{(s.Required ? "*" : " ")} type=${s.Type:X2} {EnemySpawns.TypeName(stageNumber, s.Type),-18} x={s.X,4} y={s.Y,4} attr={attribute}");
        }
    }
}
