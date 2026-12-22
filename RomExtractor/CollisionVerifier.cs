// Compares the statically derived collision map with the $0680 collision buffer in the running game.
public static class CollisionVerifier {
    public static void Run(string romPath, int frame, int runFrame) {
        var cartridge = new Cartridge(romPath);
        var bus = new Bus(cartridge);
        bus.cpu.Reset();
        for (int f = 0; f <= frame; f++) {
            byte input = (byte)(f >= 180 && f < 185 ? 1 << 3 : 0);
            if (f >= runFrame) input |= 1 << 7;
            bus.input.SetState(input);
            int cycles = 0;
            while (cycles < 29828) {
                int used = bus.cpu.ExecuteInstruction();
                cycles += used;
                bus.ppu.Step(used * 3);
            }
        }

        var stage = new StageLayout(cartridge.prgROM).Load(0);
        Console.WriteLine($"thresholds ${stage.CollisionLow:X2} ${stage.CollisionMid:X2} ${stage.CollisionHigh:X2}; $64={bus.Read(0x64):X2} scroll=${bus.Read(0xFD):X2}");
        for (int half = 0; half < 2; half++) {
            var actual = Enumerable.Range(0, 64).Select(i => bus.Read((ushort)(0x680 + half * 64 + i))).ToArray();
            var best = Enumerable.Range(0, stage.ScreenCount)
                .Select(s => (screen: s, diff: StageLayout.PackCollision(StageLayout.BuildCollision(stage, s)).Zip(actual, (a, b) => a == b ? 0 : 1).Sum()))
                .OrderBy(x => x.diff).First();
            Console.WriteLine($"nametable {half}: best static screen {best.screen} with {best.diff} of 64 bytes differing");
        }
    }
}
