// Decodes every graphics script in the ROM (no emulation) and writes one grayscale tile sheet per entry.
public static class ScriptDumper {
    static readonly Color[] Gray = {
        new Color(0, 0, 0, 0), new Color(110, 110, 110, 255), new Color(190, 190, 190, 255), new Color(255, 255, 255, 255),
    };

    public static void Run(string romPath, string outDir) {
        var cartridge = new Cartridge(romPath);
        var scripts = new GraphicsScripts(cartridge.prgROM);
        Directory.CreateDirectory(outDir);

        for (int entry = 0; entry < GraphicsScripts.EntryCount; entry++) {
            var (ptr, bank, reverse) = scripts.GetEntry(entry);
            var blocks = scripts.Decode(entry);
            var chr = new byte[0x2000];
            var written = new bool[0x2000];
            var other = new List<string>();
            int chrBytes = 0;

            foreach (var b in blocks) {
                for (int i = 0; i < b.Data.Length; i++) {
                    int addr = b.PpuAddress + i;
                    if (addr < 0x2000) {
                        chr[addr] = b.Data[i];
                        written[addr] = true;
                        chrBytes++;
                    }
                }
                if (b.PpuAddress >= 0x2000) other.Add($"${b.PpuAddress:X4}+{b.Data.Length}");
            }

            string chrRanges = string.Join(", ", blocks.Where(b => b.PpuAddress < 0x2000).Select(b => $"${b.PpuAddress:X4}-${b.PpuAddress + b.Data.Length - 1:X4}"));
            Console.WriteLine($"entry {entry,2}: ${ptr:X4} bank {(ptr >= 0xC000 ? "fixed" : bank.ToString())}{(reverse ? " reversed" : "")}  {blocks.Count} blocks, {chrBytes,5} CHR bytes [{chrRanges}]  other PPU writes [{string.Join(", ", other)}]");

            if (chrBytes > 0) SaveSheet(Path.Combine(outDir, $"entry{entry:D2}.png"), chr, written);
        }
    }

    // Two 4KB pattern tables side by side (256x128); tiles never written by the script stay dark blue.
    static void SaveSheet(string path, byte[] chr, bool[] written) {
        const int width = 256, height = 128;
        var pixels = new Color[width * height];
        for (int table = 0; table < 2; table++) {
            for (int tile = 0; tile < 256; tile++) {
                int baseX = table * 128 + (tile % 16) * 8;
                int baseY = (tile / 16) * 8;
                int addr = table * 0x1000 + tile * 16;
                bool present = written[addr];
                for (int row = 0; row < 8; row++) {
                    for (int col = 0; col < 8; col++) {
                        int idx = ((chr[addr + row] >> (7 - col)) & 1) | (((chr[addr + row + 8] >> (7 - col)) & 1) << 1);
                        pixels[(baseY + row) * width + baseX + col] = present ? (idx == 0 ? new Color(0, 0, 0, 255) : Gray[idx]) : new Color(20, 20, 60, 255);
                    }
                }
            }
        }
        PngWriter.Save(path, pixels, width, height, 4);
    }
}
