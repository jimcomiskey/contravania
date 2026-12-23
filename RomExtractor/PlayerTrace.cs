// Ground truth for the engine: boots the ROM, presses Start, plays a scripted input and logs the player's state every frame.
public static class PlayerTrace {
    // Bits: 0 A (jump), 1 B (fire), 2 Select, 3 Start, 4 Up, 5 Down, 6 Left, 7 Right.
    static byte Buttons(string letters) {
        byte b = 0;
        foreach (char c in letters.ToUpperInvariant()) {
            b |= c switch { 'A' => 1, 'B' => 2, 'S' => 8, 'U' => 16, 'D' => 32, 'L' => 64, 'R' => 128, _ => 0 };
        }
        return b;
    }

    // script: comma-separated "from-to:buttons" frame ranges (to is exclusive), e.g. "300-900:R,400-402:A".
    public static void Run(string romPath, int toFrame, string script, int fromFrame, int startFrame = 300, int weapon = -1, bool onlyCapsules = false, bool soldierGen = false, int[] dumpFrames = null) {
        var ranges = script.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(part => {
            var halves = part.Split(':');
            var span = halves[0].Split('-');
            return (From: int.Parse(span[0]), To: int.Parse(span[1]), Keys: Buttons(halves[1]));
        }).ToList();

        var cartridge = new Cartridge(romPath);
        var bus = new Bus(cartridge);
        bus.cpu.Reset();
        Console.WriteLine("frame,routine,state,x,y,screen,scroll,xvel,jump,yvelHi,yvelLo,frameScroll,playerScroll,gameOverBits,autoScroll0,autoScroll1,mode,p1GameOver,p2GameOver,p2x,p2state,enemies,bullets" + (soldierGen ? ",G genRoutine/genTimer/genX/genY/frameCounter/genOnScreen/hScroll/vScroll slot:type@x,y..." : ""));
        for (int frame = 0; frame < toFrame; frame++) {
            if (weapon >= 0 && frame >= startFrame) bus.Write(0xAA, (byte)weapon);
            byte input = (byte)(frame >= startFrame && frame < startFrame + 5 ? 1 << 3 : 0);
            foreach (var r in ranges) if (frame >= r.From && frame < r.To) input |= r.Keys;
            bus.input.SetState(input);
            int cycles = 0;
            while (cycles < 29828) {
                int used = bus.cpu.ExecuteInstruction();
                cycles += used;
                bus.ppu.Step(used * 3);
            }
            if (onlyCapsules && frame >= startFrame) {
                for (int slot = 0; slot < 16; slot++) {
                    if (bus.Read((ushort)(0x0528 + slot)) != 3 && bus.Read((ushort)(0x0528 + slot)) != 0) { bus.Write((ushort)(0x0528 + slot), 0); bus.Write((ushort)(0x04B8 + slot), 0); }
                }
            }
            if (dumpFrames != null && dumpFrames.Contains(frame)) {
                Directory.CreateDirectory("out");
                RomExtractor.Core.PngWriter.Save(Path.Combine("out", $"trace_frame{frame:D5}.png"), bus.ppu.FrameBuffer, 256, 240, 3);
            }
            if (frame < fromFrame) continue;
            var enemies = new List<string>();
            for (int slot = 0; slot < 16; slot++) {
                byte type = bus.Read((ushort)(0x0528 + slot));
                if (type != 0) enemies.Add($"{type:X2}@{bus.Read((ushort)(0x033E + slot))},{bus.Read((ushort)(0x0324 + slot))}");
            }
            var bullets = new List<string>();
            for (int slot = 0; slot < 16; slot++) {
                byte routine = bus.Read((ushort)(0x0438 + slot));
                if (routine != 0) bullets.Add($"r{routine}@{bus.Read((ushort)(0x03C8 + slot))},{bus.Read((ushort)(0x03B8 + slot))}");
            }
            string generator = "";
            if (soldierGen) {
                var slots = new List<string>();
                for (int slot = 0; slot < 16; slot++) {
                    byte type = bus.Read((ushort)(0x0528 + slot));
                    if (type != 0 || bus.Read((ushort)(0x04B8 + slot)) != 0) slots.Add($"{slot}:{type:X2}@{bus.Read((ushort)(0x033E + slot))},{bus.Read((ushort)(0x0324 + slot))}");
                }
                generator = $",G{bus.Read(0x79)}/{bus.Read(0x7A)}/{bus.Read(0x7B)}/{bus.Read(0x7C)}/{bus.Read(0x1A)}/{bus.Read(0x0196)}/{bus.Read(0xFD)}/{bus.Read(0xFC)} {string.Join(" ", slots)}";
            }
            Console.WriteLine($"{frame},{bus.Read(0x18)},{bus.Read(0x90)},{bus.Read(0x0334)},{bus.Read(0x031A)},{bus.Read(0x64)},{bus.Read(0x65)},{(sbyte)bus.Read(0x98)},{bus.Read(0xA0):X2},{(sbyte)bus.Read(0xC6)},{bus.Read(0xC4)},{bus.Read(0x68)},{bus.Read(0xA2)},{bus.Read(0xDF)},{bus.Read(0x75)},{bus.Read(0x76)},{bus.Read(0x22)},{bus.Read(0x38)},{bus.Read(0x39)},{bus.Read(0x0335)},{bus.Read(0x90 + 1)},{string.Join(" ", enemies)},{string.Join(" ", bullets)}{generator}");
        }
    }
}
