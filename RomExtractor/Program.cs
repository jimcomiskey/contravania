// Headless runner: boots a ROM, optionally presses Start, and dumps the CHR pattern tables
// (palette-colored sprite sheets) plus a screenshot at the requested frames.
//
// Usage: RomExtractor <rom.nes> <outDir> [startFrame=180] [frame1 frame2 ...]

if (args.Length > 0 && args[0] == "verify-collision") {
    CollisionVerifier.Run(@"C:\games\nes\Contra (USA).nes", int.Parse(args[1]), 600);
    return;
}

if (args.Length > 0 && args[0] == "enemies") {
    Tracer.TraceEnemyCreation(@"C:\games\nes\Contra (USA).nes", int.Parse(args[1]), int.Parse(args[2]), int.Parse(args[3]));
    return;
}

if (args.Length > 0 && args[0] == "spawnmap") {
    EnemySpawns.RenderOverlay(@"C:\games\nes\Contra (USA).nes", "out\\maps");
    return;
}

if (args.Length > 0 && args[0] == "spawns") {
    EnemySpawns.Dump(@"C:\games\nes\Contra (USA).nes", int.Parse(args[1]));
    return;
}

if (args.Length > 0 && args[0] == "pcwrites") {
    Tracer.TraceWritesByPc(@"C:\games\nes\Contra (USA).nes", int.Parse(args[1]), int.Parse(args[2]), int.Parse(args[3]), Convert.ToInt32(args[4], 16), Convert.ToInt32(args[5], 16));
    return;
}

if (args.Length > 0 && args[0] == "mapreads") {
    Tracer.TraceMapReaders(@"C:\games\nes\Contra (USA).nes", int.Parse(args[1]), int.Parse(args[2]), args.Length > 3 ? int.Parse(args[3]) : -1);
    return;
}

if (args.Length > 0 && args[0] == "romreads") {
    Tracer.TraceRomReads(@"C:\games\nes\Contra (USA).nes", int.Parse(args[1]), int.Parse(args[2]), args.Length > 3 ? int.Parse(args[3]) : -1, args.Length > 4 && args[4] == "fixed");
    return;
}

if (args.Length > 0 && args[0] == "compare") {
    TmxComparer.Run(@"C:\games\nes\Contra (USA).nes", args[1], 0);
    return;
}

if (args.Length > 0 && args[0] == "tmx") {
    TmxExporter.Run(@"C:\games\nes\Contra (USA).nes", "out\\tmx", args.Length > 1 ? int.Parse(args[1]) : 0);
    return;
}

if (args.Length > 0 && args[0] == "maps") {
    StageMapDumper.Run(args.Length > 1 && args[1] != "overlay" ? args[1] : @"C:\games\nes\Contra (USA).nes", "out\\maps", 1, args.Contains("overlay"));
    return;
}

if (args.Length > 0 && args[0] == "ram") {
    Tracer.DumpRam(@"C:\games\nes\Contra (USA).nes", args.Length > 1 ? int.Parse(args[1]) : 600, 180, 600);
    return;
}

if (args.Length > 0 && args[0] == "queue") {
    Tracer.TraceQueueWriters(args.Length > 1 ? args[1] : @"C:\games\nes\Contra (USA).nes", args.Length > 2 ? int.Parse(args[2]) : 2000, 180, 600);
    return;
}

if (args.Length > 0 && args[0] == "nametables") {
    Tracer.TraceNametables(args.Length > 1 ? args[1] : @"C:\games\nes\Contra (USA).nes", args.Length > 2 ? int.Parse(args[2]) : 2000, 180, 600);
    return;
}

if (args.Length > 0 && args[0] == "stages") {
    StageDumper.Run(args.Length > 1 ? args[1] : @"C:\games\nes\Contra (USA).nes", args.Length > 2 ? args[2] : "out\\stages");
    return;
}

if (args.Length > 0 && args[0] == "verify-stage0") {
    StageDumper.VerifyStage0(args.Length > 1 ? args[1] : @"C:\games\nes\Contra (USA).nes", args.Length > 2 ? int.Parse(args[2]) : 700);
    return;
}

if (args.Length > 0 && args[0] == "palettes") {
    Tracer.TracePalettes(args.Length > 1 ? args[1] : @"C:\games\nes\Contra (USA).nes", args.Length > 2 ? int.Parse(args[2]) : 1500, 180);
    return;
}

if (args.Length > 0 && args[0] == "scripts") {
    ScriptDumper.Run(args.Length > 1 ? args[1] : @"C:\games\nes\Contra (USA).nes", args.Length > 2 ? args[2] : "out\\scripts");
    return;
}

if (args.Length > 0 && args[0] == "verify") {
    Tracer.Verify(args.Length > 1 ? args[1] : @"C:\games\nes\Contra (USA).nes", args.Length > 2 ? int.Parse(args[2]) : 1500, 180);
    return;
}

if (args.Length > 0 && args[0] == "trace") {
    Tracer.Run(args.Length > 1 ? args[1] : @"C:\games\nes\Contra (USA).nes", args.Length > 2 ? int.Parse(args[2]) : 1500, 180);
    return;
}

string romPath = args.Length > 0 ? args[0] : @"C:\games\nes\Contra (USA).nes";
string outDir = args.Length > 1 ? args[1] : "out";
int startFrame = args.Length > 2 ? int.Parse(args[2]) : 180;
int[] dumpFrames = args.Length > 3
    ? args.Skip(3).Select(int.Parse).ToArray()
    : new[] { 100, 600, 1000, 1400 };

Directory.CreateDirectory(outDir);

var cartridge = new Cartridge(romPath);
var bus = new Bus(cartridge);
bus.cpu.Reset();

int last = dumpFrames.Max();
for (int frame = 0; frame <= last; frame++) {
    bool startHeld = frame >= startFrame && frame < startFrame + 5;
    bus.input.SetState((byte)(startHeld ? 1 << 3 : 0));

    int cycles = 0;
    while (cycles < 29828) {
        int used = bus.cpu.ExecuteInstruction();
        cycles += used;
        bus.ppu.Step(used * 3);
    }

    if (dumpFrames.Contains(frame)) {
        PngWriter.Save(Path.Combine(outDir, $"frame{frame:D5}_screen.png"), bus.ppu.FrameBuffer, 256, 240, 2);
        for (int pal = 0; pal < 4; pal++) {
            DumpPatternTables(Path.Combine(outDir, $"frame{frame:D5}_sprites_pal{pal}.png"), bus.ppu.SpritePalette(pal));
            DumpPatternTables(Path.Combine(outDir, $"frame{frame:D5}_bg_pal{pal}.png"), bus.ppu.BackgroundPalette(pal));
        }
        File.WriteAllBytes(Path.Combine(outDir, $"frame{frame:D5}_oam.bin"), bus.ppu.OamCopy());
        Console.WriteLine($"Dumped frame {frame}");
    }
}

// Both 4KB pattern tables side by side: 2 x (16x16 tiles) = 256x128 pixels.
void DumpPatternTables(string path, Color[] palette) {
    const int width = 256, height = 128;
    var pixels = new Color[width * height];
    for (int table = 0; table < 2; table++) {
        for (int tile = 0; tile < 256; tile++) {
            int baseX = table * 128 + (tile % 16) * 8;
            int baseY = (tile / 16) * 8;
            int addr = table * 0x1000 + tile * 16;
            for (int row = 0; row < 8; row++) {
                byte p0 = bus.ppu.Read((ushort)(addr + row));
                byte p1 = bus.ppu.Read((ushort)(addr + row + 8));
                for (int col = 0; col < 8; col++) {
                    int idx = ((p0 >> (7 - col)) & 1) | (((p1 >> (7 - col)) & 1) << 1);
                    var c = palette[idx];
                    pixels[(baseY + row) * width + baseX + col] = idx == 0 ? new Color(c.R, c.G, c.B, 0) : c;
                }
            }
        }
    }
    PngWriter.Save(path, pixels, width, height, 4);
}
