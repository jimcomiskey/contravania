// Headless runner: boots a ROM, optionally presses Start, and dumps the CHR pattern tables
// (palette-colored sprite sheets) plus a screenshot at the requested frames.
//
// Usage: RomExtractor <rom.nes> <outDir> [startFrame=180] [frame1 frame2 ...]

if (args.Length > 0 && args[0] == "playertrace") {
    // playertrace <toFrame> <script> [fromFrame=0] [startFrame=300] [weapon=-1]: per-frame player state while playing a scripted input, e.g. "300-900:R,400-402:A".
    // Starting before about frame 300 interrupts the attract mode and ends up in a two player game.
    // weapon, when given, is written to P1_CURRENT_WEAPON every frame (1 = Machine gun); "capsulesonly" removes every enemy but the flying capsules.
    // "soldiergen" adds the random soldier generator's state: routine, timer, chosen X and Y, frame counter, soldiers made on the screen,
    // the horizontal and vertical scroll, and every enemy as slot:type@x,y.
    // "dump=905,910" saves a screenshot of those frames to out\trace_frameNNNNN.png.
    int[] traceDumps = args.Where(a => a.StartsWith("dump=")).SelectMany(a => a.Substring(5).Split(',')).Select(int.Parse).ToArray();
    PlayerTrace.Run(@"C:\games\nes\Contra (USA).nes", int.Parse(args[1]), args[2], args.Length > 3 ? int.Parse(args[3]) : 0, args.Length > 4 ? int.Parse(args[4]) : 300, args.Length > 5 ? int.Parse(args[5]) : -1, args.Contains("capsulesonly"), args.Contains("soldiergen"), traceDumps);
    return;
}

if (args.Length > 0 && args[0] == "soundscan") {
    // soundscan: records every sound ID alone through the game's driver and summarizes it.
    var ssPrg = new Cartridge(@"C:\games\nes\Contra (USA).nes").prgROM;
    for (int id = 2; id < 0x5A; id++) {
        var rec = SoundDriver.Record(ssPrg, id);
        var regs = rec.Writes.Select(w => w.Register).Where(r => r < 0x14).Select(r => r / 4).Distinct().OrderBy(r => r);
        Console.WriteLine($"{id:X2}: {rec.FrameCount,5} frames loopStart={rec.LoopStartFrame,5} channels={string.Join(",", regs)} writes={rec.Writes.Count}");
    }
    return;
}

if (args.Length > 0 && args[0] == "soundrender") {
    // soundrender <hexId> <out.wav> [mask=1F]: renders one sound ID to a WAV (intro + one pass of the loop).
    var srPrg = new Cartridge(@"C:\games\nes\Contra (USA).nes").prgROM;
    var srRec = SoundDriver.Record(srPrg, Convert.ToInt32(args[1], 16));
    var srPcm = Apu.Render(srPrg, srRec, args.Length > 3 ? Convert.ToInt32(args[3], 16) : 0x1F);
    WavWriter.Save(args[2], srPcm);
    Console.WriteLine($"{srRec.FrameCount} frames, loopStart={srRec.LoopStartFrame}, {srPcm.Length / (double)Apu.SampleRate:F1}s, peak={srPcm.Max(s => Math.Abs((int)s))}");
    return;
}

if (args.Length > 0 && args[0] == "soundlivecheck") {
    // soundlivecheck: live driver + APU must produce the same samples as the offline render, for every sound ID.
    var lcPrg = new Cartridge(@"C:\games\nes\Contra (USA).nes").prgROM;
    int lcBad = 0;
    for (int id = 2; id < 0x5A; id++) {
        var rec = SoundDriver.Record(lcPrg, id, 60 * 20);
        var offline = Apu.Render(lcPrg, rec);
        var player = new LiveSoundPlayer(lcPrg);
        player.Play(id);
        var live = new short[offline.Length];
        player.Read(live);
        int diff = 0;
        for (int i = 0; i < live.Length; i++) if (live[i] != offline[i]) diff++;
        if (diff > 0) { lcBad++; Console.WriteLine($"{id:X2}: {diff} of {live.Length} samples differ"); }
    }
    Console.WriteLine(lcBad == 0 ? "live == offline for all sound IDs" : $"{lcBad} sound IDs differ");
    return;
}
if (args.Length > 0 && args[0] == "soundoracle") {
    // soundoracle <hexId>: prints the APU register writes the game's driver makes for one sound ID.
    var soPrg = new Cartridge(@"C:\games\nes\Contra (USA).nes").prgROM;
    var soRec = SoundDriver.Record(soPrg, Convert.ToInt32(args[1], 16));
    foreach (var w in soRec.Writes) Console.WriteLine($"f{w.Frame,4} ${0x4000 + w.Register:X4} = {w.Value:X2}");
    Console.WriteLine($"{soRec.FrameCount} frames, loopStart={soRec.LoopStartFrame}, {soRec.Writes.Count} writes");
    return;
}
if (args.Length > 0 && args[0] == "unwritten") {
    // unwritten <stage>: super-tiles used by the stage that reference background tiles the stage's graphics scripts never load.
    var uwPrg = new Cartridge(@"C:\games\nes\Contra (USA).nes").prgROM;
    int uwStage = int.Parse(args[1]);
    var uwLayout = new StageLayout(uwPrg).Load(uwStage);
    var (_, uwWritten) = new StageData(uwPrg).BuildChr(uwStage, new GraphicsScripts(uwPrg));
    var uwUsed = new Dictionary<int, List<int>>();
    for (int sc = 0; sc < uwLayout.ScreenCount; sc++)
        foreach (byte b in uwLayout.Screens[sc]) {
            int st = b & 0x7F;
            if (!uwUsed.ContainsKey(st)) uwUsed[st] = new List<int>();
            if (!uwUsed[st].Contains(sc)) uwUsed[st].Add(sc);
        }
    foreach (var (st, screens) in uwUsed.OrderBy(kv => kv.Key)) {
        var missing = uwLayout.Tiles[st].Distinct().Where(t => !uwWritten[0x1000 + t * 16]).ToList();
        if (missing.Count > 0)
            Console.WriteLine($"super-tile {st:X2} (screens {string.Join(",", screens)}) unloaded tiles: {string.Join(" ", missing.Select(t => t.ToString("X2")))}");
    }
    return;
}

if (args.Length > 0 && args[0] == "collisionlossy") {
    // collisionlossy <stage>: lists the blocks where the 16x16 -> 32x32 reduction drops information.
    var clStage = new StageLayout(new Cartridge(@"C:\games\nes\Contra (USA).nes").prgROM).Load(int.Parse(args[1]));
    int clBlocks = 0, clLossy = 0;
    for (int sc = 0; sc < clStage.ScreenCount; sc++) {
        var cells = StageLayout.BuildCollision(clStage, sc);
        for (int r = 0; r < clStage.Rows; r++)
            for (int c = 0; c < 8; c++) {
                StageLayout.BlockCollisionId(cells, r, c, out bool lossy);
                clBlocks++;
                if (!lossy) continue;
                clLossy++;
                Console.WriteLine($"screen {sc} block col {c} row {r} (map x {sc * 8 + c}, y {r}): top {cells[r * 2, c * 2]}{cells[r * 2, c * 2 + 1]} bottom {cells[r * 2 + 1, c * 2]}{cells[r * 2 + 1, c * 2 + 1]}");
            }
    }
    Console.WriteLine($"{clLossy} lossy of {clBlocks} blocks");
    return;
}

if (args.Length > 0 && args[0] == "supertile") {
    // supertile <stage> <hex index...>: prints the 4x4 tile ids of each super-tile and the code the game derives for them.
    var stLayout = new StageLayout(new Cartridge(@"C:\games\nes\Contra (USA).nes").prgROM);
    var stStage = stLayout.Load(int.Parse(args[1]));
    foreach (var arg in args.Skip(2)) {
        int index = Convert.ToInt32(arg, 16);
        Console.WriteLine($"super-tile {index:X2} attribute {stStage.Attribute[index]:X2}");
        for (int ty = 0; ty < 4; ty++)
            Console.WriteLine("  " + string.Join(" ", Enumerable.Range(0, 4).Select(tx => stStage.Tiles[index][ty * 4 + tx].ToString("X2"))));
    }
    return;
}

if (args.Length > 0 && args[0] == "collisiondump") {
    // collisiondump <stage> <firstScreen> [lastScreen]: prints the game's 16x16 collision codes (row = 16px) next to the 32x32 super-tile indices.
    var cdLayout = new StageLayout(new Cartridge(@"C:\games\nes\Contra (USA).nes").prgROM);
    var cdStage = cdLayout.Load(int.Parse(args[1]));
    int cdFirst = int.Parse(args[2]), cdLast = args.Length > 3 ? int.Parse(args[3]) : cdFirst;
    Console.WriteLine($"collision thresholds: <{cdStage.CollisionLow:X2}=1, <{cdStage.CollisionMid:X2}=0, <{cdStage.CollisionHigh:X2}=2, else 3");
    for (int sc = cdFirst; sc <= cdLast; sc++) {
        var cells = StageLayout.BuildCollision(cdStage, sc);
        Console.WriteLine($"screen {sc} (x {sc * 256}..{sc * 256 + 255}); left = codes per 16x16 cell, right = super-tile per 32x32 block");
        for (int r = 0; r < cells.GetLength(0); r++) {
            var codes = string.Concat(Enumerable.Range(0, 16).Select(c => (c % 2 == 0 && c > 0 ? " " : "") + cells[r, c]));
            var tiles = r % 2 == 0 ? string.Join(" ", Enumerable.Range(0, 8).Select(c => (cdStage.Screens[sc][r / 2 * 8 + c] & 0x7F).ToString("X2"))) : "";
            Console.WriteLine($"  y{r * 16,3} {codes}   {tiles}");
        }
    }
    return;
}

if (args.Length > 0 && args[0] == "verify-collision") {
    CollisionVerifier.Run(@"C:\games\nes\Contra (USA).nes", int.Parse(args[1]), 600);
    return;
}

if (args.Length > 0 && args[0] == "enemies") {
    Tracer.TraceEnemyCreation(@"C:\games\nes\Contra (USA).nes", int.Parse(args[1]), int.Parse(args[2]), int.Parse(args[3]));
    return;
}

if (args.Length > 0 && args[0] == "spawnmap") {
    EnemySpawnReport.RenderOverlay(@"C:\games\nes\Contra (USA).nes", "out\\maps");
    return;
}

if (args.Length > 0 && args[0] == "spawns") {
    EnemySpawnReport.Dump(@"C:\games\nes\Contra (USA).nes", int.Parse(args[1]));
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
    var tmxPath = TmxExporter.Run(new Cartridge(@"C:\games\nes\Contra (USA).nes").prgROM, "out\\tmx", args.Length > 1 ? int.Parse(args[1]) : 0);
    Console.WriteLine($"wrote {tmxPath}");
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
