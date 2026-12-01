// Renders every stage's tile set with its real palettes, using only static ROM data.
// Output per stage and pattern table: left half = background palettes 0-3, right half = sprite palettes 0-3
// (each palette is a 128x128 view of the table in a 2x2 grid). Palette index 0 is transparent.
public static class StageDumper {
    public static void Run(string romPath, string outDir) {
        var cartridge = new Cartridge(romPath);
        var scripts = new GraphicsScripts(cartridge.prgROM);
        var stages = new StageData(cartridge.prgROM);
        Directory.CreateDirectory(outDir);

        for (int stage = 0; stage < StageData.StageCount; stage++) {
            var (chr, written) = stages.BuildChr(stage, scripts);
            var palettes = stages.GetPalettes(stage);
            Console.WriteLine($"stage {stage} {StageData.Names[stage],-10} entries [{string.Join(", ", stages.GetGraphicsEntries(stage))}]  bg {Describe(palettes[..4])}  spr {Describe(palettes[4..])}");

            for (int table = 0; table < 2; table++) {
                SaveTable(Path.Combine(outDir, $"stage{stage}_{StageData.Names[stage]}_table{table}.png"), chr, written, palettes, table);
            }
        }
    }

    static string Describe(byte[][] palettes) =>
        string.Join(" | ", palettes.Select(p => string.Join(" ", p.Select(c => c.ToString("X2")))));

    static void SaveTable(string path, byte[] chr, bool[] written, byte[][] palettes, int table) {
        const int width = 512, height = 256;
        var pixels = new Color[width * height];
        for (int p = 0; p < 8; p++) {
            int originX = (p / 4) * 256 + (p % 2) * 128;
            int originY = ((p % 4) / 2) * 128;
            for (int tile = 0; tile < 256; tile++) {
                int addr = table * 0x1000 + tile * 16;
                if (!written[addr]) continue;
                for (int row = 0; row < 8; row++) {
                    for (int col = 0; col < 8; col++) {
                        int idx = ((chr[addr + row] >> (7 - col)) & 1) | (((chr[addr + row + 8] >> (7 - col)) & 1) << 1);
                        if (idx == 0) continue;
                        pixels[(originY + (tile / 16) * 8 + row) * width + originX + (tile % 16) * 8 + col] = PPU.NesColor(palettes[p][idx]);
                    }
                }
            }
        }
        PngWriter.Save(path, pixels, width, height, 3);
    }

    // Boots the game into stage 0 and compares the real CHR-RAM and palette RAM with the static data.
    public static void VerifyStage0(string romPath, int frame) {
        var cartridge = new Cartridge(romPath);
        var bus = new Bus(cartridge);
        bus.cpu.Reset();
        for (int f = 0; f <= frame; f++) {
            bus.input.SetState((byte)(f >= 180 && f < 185 ? 1 << 3 : 0));
            int cycles = 0;
            while (cycles < 29828) {
                int used = bus.cpu.ExecuteInstruction();
                cycles += used;
                bus.ppu.Step(used * 3);
            }
        }

        var scripts = new GraphicsScripts(cartridge.prgROM);
        var stages = new StageData(cartridge.prgROM);
        var (chr, written) = stages.BuildChr(0, scripts);
        int compared = 0, different = 0;
        for (int i = 0; i < chr.Length; i++) {
            if (!written[i]) continue;
            compared++;
            if (cartridge.chrRAM[i] != chr[i]) different++;
        }
        Console.WriteLine($"CHR: {compared} bytes compared, {different} differ");

        var ram = bus.ppu.PaletteRamCopy();
        var palettes = stages.GetPalettes(0);
        for (int p = 0; p < 8; p++) {
            var actual = Enumerable.Range(0, 4).Select(i => i == 0 ? ram[0] : ram[p * 4 + i]).ToArray();
            bool match = actual.SequenceEqual(palettes[p]);
            Console.WriteLine($"palette {(p < 4 ? "bg" : "spr")}{p % 4}: static {string.Join(" ", palettes[p].Select(c => c.ToString("X2")))}  game {string.Join(" ", actual.Select(c => c.ToString("X2")))}  {(match ? "MATCH" : "differs")}");
        }
    }
}
