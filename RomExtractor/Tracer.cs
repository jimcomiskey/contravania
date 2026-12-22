// Investigation tool: records every write into pattern memory (CHR-RAM) and groups
// consecutive writes into "uploads" so we can see which code and ROM data feed the tiles.
public static class Tracer {
    class Upload {
        public int Frame, PrgBank;
        public ushort StartAddr, EndAddr, Pc;
        public int Count;
        public List<byte> Data = new();
        public byte[] Zp = new byte[256];
    }

    // Logs every write to the enemy type array ($0528-$0547): who created the enemy, with screen ($64) and scroll ($65).
    public static void TraceEnemyCreation(string romPath, int toFrame, int runFrame, int fromFrame) {
        var cartridge = new Cartridge(romPath);
        var bus = new Bus(cartridge);
        bus.cpu.Reset();
        int frame = 0;
        bus.OnRamWrite = (addr, value) => {
            if (frame >= fromFrame && bus.cpu.PC >= 0xB47C && bus.cpu.PC <= 0xB4A8 && ((addr >= 0x0324 && addr < 0x0334) || (addr >= 0x033E && addr < 0x034E)))
                Console.WriteLine($"   f={frame} {(addr < 0x033E ? "y" : "x")} slot={(addr < 0x033E ? addr - 0x0324 : addr - 0x033E)} = ${value:X2} scroll=${bus.Read(0x65):X2}");
            if (frame < fromFrame || addr < 0x0528 || addr >= 0x0538 || value == 0) return;
            int slot = addr - 0x0528;
            Console.WriteLine($"f={frame} pc=${bus.cpu.PC:X4} slot={slot} type=${value:X2} screen={bus.Read(0x64)} scroll=${bus.Read(0x65):X2} x=${bus.Read((ushort)(0x33E + slot)):X2} y=${bus.Read((ushort)(0x324 + slot)):X2}");
        };
        for (; frame < toFrame; frame++) {
            byte input = (byte)(frame >= 180 && frame < 185 ? 1 << 3 : 0);
            if (runFrame >= 0 && frame >= runFrame) input |= 1 << 7;
            bus.input.SetState(input);
            int cycles = 0;
            while (cycles < 29828) {
                int used = bus.cpu.ExecuteInstruction();
                cycles += used;
                bus.ppu.Step(used * 3);
            }
        }
    }

    // Logs RAM writes made by code in a pc range, grouped by pc with the address range written.
    public static void TraceWritesByPc(string romPath, int fromFrame, int toFrame, int runFrame, int pcLo, int pcHi) {
        var cartridge = new Cartridge(romPath);
        var bus = new Bus(cartridge);
        bus.cpu.Reset();
        int frame = 0;
        var groups = new Dictionary<string, (int Count, ushort Min, ushort Max)>();
        bus.OnRamWrite = (addr, value) => {
            if (frame < fromFrame || bus.cpu.PC < pcLo || bus.cpu.PC > pcHi || addr < 0x680 || addr >= 0x700) return;
            string key = $"pc=${bus.cpu.PC:X4}";
            groups.TryGetValue(key, out var g);
            groups[key] = g.Count == 0 ? (1, addr, addr) : (g.Count + 1, Math.Min(g.Min, addr), Math.Max(g.Max, addr));
        };
        for (; frame < toFrame; frame++) {
            byte input = (byte)(frame >= 180 && frame < 185 ? 1 << 3 : 0);
            if (runFrame >= 0 && frame >= runFrame) input |= 1 << 7;
            bus.input.SetState(input);
            int cycles = 0;
            while (cycles < 29828) {
                int used = bus.cpu.ExecuteInstruction();
                cycles += used;
                bus.ppu.Step(used * 3);
            }
        }
        foreach (var kv in groups.OrderBy(k => k.Key)) Console.WriteLine($"{kv.Key}: {kv.Value.Count,5} writes ${kv.Value.Min:X4}-${kv.Value.Max:X4}");
    }

    // Logs which code reads the $0600 super-tile map.
    public static void TraceMapReaders(string romPath, int fromFrame, int toFrame, int runFrame) {
        var cartridge = new Cartridge(romPath);
        var bus = new Bus(cartridge);
        bus.cpu.Reset();
        var mapper = (Mapper2)cartridge.mapper;
        int frame = 0;
        var groups = new Dictionary<string, int>();
        bus.OnIoRead = addr => {
            if (frame < fromFrame || (addr & 7) != 7) return;
            string key = $"PPUDATA pc=${bus.cpu.PC:X4} bank={mapper.CurrentPrgBank}";
            groups[key] = groups.GetValueOrDefault(key) + 1;
        };
        bus.OnRamRead = addr => {
            if (frame < fromFrame || addr < 0x0600 || addr >= 0x0680) return;
            string key = $"pc=${bus.cpu.PC:X4} bank={mapper.CurrentPrgBank}";
            groups[key] = groups.GetValueOrDefault(key) + 1;
        };
        for (; frame < toFrame; frame++) {
            byte input = (byte)(frame >= 180 && frame < 185 ? 1 << 3 : 0);
            if (runFrame >= 0 && frame >= runFrame) input |= 1 << 7;
            bus.input.SetState(input);
            int cycles = 0;
            while (cycles < 29828) {
                int used = bus.cpu.ExecuteInstruction();
                cycles += used;
                bus.ppu.Step(used * 3);
            }
        }
        foreach (var kv in groups.OrderByDescending(k => k.Value)) Console.WriteLine($"{kv.Key}: {kv.Value}");
    }

    // Logs ROM data reads (not code fetches) in $8000-$BFFF during a frame window, grouped by reading pc and bank.
    public static void TraceRomReads(string romPath, int fromFrame, int toFrame, int runFrame, bool includeFixed = false) {
        var cartridge = new Cartridge(romPath);
        var bus = new Bus(cartridge);
        bus.cpu.Reset();
        var mapper = (Mapper2)cartridge.mapper;
        int frame = 0;
        var groups = new Dictionary<string, (int Count, ushort Min, ushort Max)>();
        bus.OnRomRead = addr => {
            if (frame < fromFrame || Math.Abs(addr - bus.cpu.PC) <= 4 || (addr >= 0xC000) != includeFixed) return;
            string key = $"pc=${bus.cpu.PC:X4} bank={mapper.CurrentPrgBank}";
            groups.TryGetValue(key, out var g);
            groups[key] = g.Count == 0 ? (1, addr, addr) : (g.Count + 1, Math.Min(g.Min, addr), Math.Max(g.Max, addr));
        };
        for (; frame < toFrame; frame++) {
            byte input = (byte)(frame >= 180 && frame < 185 ? 1 << 3 : 0);
            if (runFrame >= 0 && frame >= runFrame) input |= 1 << 7;
            bus.input.SetState(input);
            int cycles = 0;
            while (cycles < 29828) {
                int used = bus.cpu.ExecuteInstruction();
                cycles += used;
                bus.ppu.Step(used * 3);
            }
        }
        foreach (var kv in groups.OrderByDescending(k => k.Value.Count).Take(40)) {
            Console.WriteLine($"{kv.Key}: {kv.Value.Count,6} reads ${kv.Value.Min:X4}-${kv.Value.Max:X4}");
        }
    }

    // Dumps zero page header and the $0600 screen map at a given frame.
    public static void DumpRam(string romPath, int frames, int startFrame, int runFrame) {
        var cartridge = new Cartridge(romPath);
        var bus = new Bus(cartridge);
        bus.cpu.Reset();
        for (int frame = 0; frame < frames; frame++) {
            byte input = (byte)(frame >= startFrame && frame < startFrame + 5 ? 1 << 3 : 0);
            if (frame >= runFrame) input |= 1 << 7;
            bus.input.SetState(input);
            int cycles = 0;
            while (cycles < 29828) {
                int used = bus.cpu.ExecuteInstruction();
                cycles += used;
                bus.ppu.Step(used * 3);
            }
        }
        Console.WriteLine("$40: " + string.Join(" ", Enumerable.Range(0x40, 0x20).Select(a => bus.Read((ushort)a).ToString("X2"))));
        Console.WriteLine("$60: " + string.Join(" ", Enumerable.Range(0x60, 0x10).Select(a => bus.Read((ushort)a).ToString("X2"))));
        for (int r = 0; r < 32; r++) {
            Console.WriteLine($"${0x600 + r * 8:X4}: " + string.Join(" ", Enumerable.Range(0x600 + r * 8, 8).Select(a => bus.Read((ushort)a).ToString("X2"))));
        }
    }

    // Logs which code writes into the $0700 PPU update queue.
    public static void TraceQueueWriters(string romPath, int frames, int startFrame, int runFrame) {
        var cartridge = new Cartridge(romPath);
        var bus = new Bus(cartridge);
        bus.cpu.Reset();
        var mapper = (Mapper2)cartridge.mapper;
        int frame = 0;
        var groups = new Dictionary<string, (int Count, int FirstFrame)>();

        bus.OnRamWrite = (addr, value) => {
            bool watched = (addr >= 0x44 && addr <= 0x47) || (addr >= 0x0600 && addr < 0x0680);
            if (!watched || frame < 500) return;
            string key = $"pc=${bus.cpu.PC:X4} bank={mapper.CurrentPrgBank}" + (addr < 0x100 ? $" [${addr:X2}]={value:X2} f{frame}" : "");
            groups.TryGetValue(key, out var g);
            groups[key] = g.Count == 0 ? (1, frame) : (g.Count + 1, g.FirstFrame);
        };

        for (; frame < frames; frame++) {
            byte input = (byte)(frame >= startFrame && frame < startFrame + 5 ? 1 << 3 : 0);
            if (frame >= runFrame) input |= 1 << 7;
            bus.input.SetState(input);
            int cycles = 0;
            while (cycles < 29828) {
                int used = bus.cpu.ExecuteInstruction();
                cycles += used;
                bus.ppu.Step(used * 3);
            }
        }

        foreach (var kv in groups.OrderByDescending(k => k.Value.Count)) {
            Console.WriteLine($"{kv.Key}: {kv.Value.Count,6} writes, first frame {kv.Value.FirstFrame}");
        }
    }

    // Logs nametable writes while holding Right after Start, grouped by writing code and bank.
    public static void TraceNametables(string romPath, int frames, int startFrame, int runFrame) {
        var cartridge = new Cartridge(romPath);
        var bus = new Bus(cartridge);
        bus.cpu.Reset();
        var mapper = (Mapper2)cartridge.mapper;
        int frame = 0;
        var groups = new Dictionary<string, (int Count, int FirstFrame, ushort MinAddr, ushort MaxAddr)>();

        bus.ppu.OnNametableWrite = (addr, value) => {
            string key = $"pc=${bus.cpu.PC:X4} bank={mapper.CurrentPrgBank}";
            groups.TryGetValue(key, out var g);
            groups[key] = g.Count == 0 ? (1, frame, addr, addr) : (g.Count + 1, g.FirstFrame, Math.Min(g.MinAddr, addr), Math.Max(g.MaxAddr, addr));
        };

        for (; frame < frames; frame++) {
            byte input = (byte)(frame >= startFrame && frame < startFrame + 5 ? 1 << 3 : 0);
            if (frame >= runFrame) input |= 1 << 7;
            bus.input.SetState(input);
            int cycles = 0;
            while (cycles < 29828) {
                int used = bus.cpu.ExecuteInstruction();
                cycles += used;
                bus.ppu.Step(used * 3);
            }
        }

        foreach (var kv in groups.OrderBy(k => k.Value.FirstFrame)) {
            Console.WriteLine($"{kv.Key}: {kv.Value.Count,6} writes, first frame {kv.Value.FirstFrame,5}, ${kv.Value.MinAddr:X4}-${kv.Value.MaxAddr:X4}");
        }
    }

    // Logs every palette RAM write with the writing code's location and the bank mapped at $8000.
    public static void TracePalettes(string romPath, int frames, int startFrame) {
        var cartridge = new Cartridge(romPath);
        var bus = new Bus(cartridge);
        bus.cpu.Reset();
        var mapper = (Mapper2)cartridge.mapper;
        int frame = 0;
        string last = null;
        var line = new List<string>();

        void Flush() {
            if (line.Count > 0) Console.WriteLine(last + " : " + string.Join(" ", line));
            line.Clear();
        }

        bus.ppu.OnPaletteWrite = (addr, value) => {
            string header = $"frame {frame,5} pc=${bus.cpu.PC:X4} bank={mapper.CurrentPrgBank} ${addr:X4}";
            if (last == null || !header.StartsWith(last.Substring(0, last.IndexOf(" $3F"))) || line.Count >= 32) {
                Flush();
                last = header;
            }
            line.Add(value.ToString("X2"));
        };

        for (; frame < frames; frame++) {
            bus.input.SetState((byte)(frame >= startFrame && frame < startFrame + 5 ? 1 << 3 : 0));
            int cycles = 0;
            while (cycles < 29828) {
                int used = bus.cpu.ExecuteInstruction();
                cycles += used;
                bus.ppu.Step(used * 3);
            }
        }
        Flush();
    }

    // Runs the game and checks that each invocation of the graphics loader ($C9A3, A = entry)
    // writes exactly the CHR bytes that the static decoder predicts for that entry.
    public static void Verify(string romPath, int frames, int startFrame) {
        var cartridge = new Cartridge(romPath);
        var bus = new Bus(cartridge);
        bus.cpu.Reset();
        var scripts = new GraphicsScripts(cartridge.prgROM);

        var loads = new List<(int Frame, int Entry, List<(ushort Addr, byte Value)> Writes)>();
        List<(ushort Addr, byte Value)> writes = null;
        bus.ppu.OnPatternWrite = (a, v) => writes?.Add((a, v));

        for (int frame = 0; frame < frames; frame++) {
            bus.input.SetState((byte)(frame >= startFrame && frame < startFrame + 5 ? 1 << 3 : 0));
            int cycles = 0;
            while (cycles < 29828) {
                if (bus.cpu.PC == 0xC9A3) {
                    writes = new();
                    loads.Add((frame, bus.cpu.A, writes));
                }
                int used = bus.cpu.ExecuteInstruction();
                cycles += used;
                bus.ppu.Step(used * 3);
            }
        }

        foreach (var load in loads) {
            if (load.Entry >= GraphicsScripts.EntryCount) {
                Console.WriteLine($"frame {load.Frame,5} entry {load.Entry}: out of table range");
                continue;
            }
            var expected = new List<(ushort, byte)>();
            foreach (var block in scripts.Decode(load.Entry)) {
                for (int i = 0; i < block.Data.Length; i++) {
                    ushort addr = (ushort)(block.PpuAddress + i);
                    if (addr < 0x2000) expected.Add((addr, block.Data[i]));
                }
            }
            bool ok = expected.SequenceEqual(load.Writes);
            Console.WriteLine($"frame {load.Frame,5} entry {load.Entry,2}: {load.Writes.Count,5} CHR bytes emulated, {expected.Count,5} decoded -> {(ok ? "MATCH" : "MISMATCH")}");
        }
    }

    public static void Run(string romPath, int frames, int startFrame) {
        var cartridge = new Cartridge(romPath);
        var bus = new Bus(cartridge);
        bus.cpu.Reset();
        var mapper = (Mapper2)cartridge.mapper;

        var uploads = new List<Upload>();
        Upload current = null;
        int frame = 0;

        bus.ppu.OnPatternWrite = (addr, value) => {
            if (current == null || addr != current.EndAddr + 1 || current.Pc != bus.cpu.PC) {
                current = new Upload {
                    Frame = frame, StartAddr = addr, Pc = bus.cpu.PC, PrgBank = mapper.CurrentPrgBank,
                };
                Array.Copy(bus.ram, current.Zp, 256);
                uploads.Add(current);
            }
            current.EndAddr = addr;
            current.Count++;
            current.Data.Add(value);
        };

        for (; frame < frames; frame++) {
            bus.input.SetState((byte)(frame >= startFrame && frame < startFrame + 5 ? 1 << 3 : 0));
            int cycles = 0;
            while (cycles < 29828) {
                int used = bus.cpu.ExecuteInstruction();
                cycles += used;
                bus.ppu.Step(used * 3);
            }
        }

        Console.WriteLine($"{uploads.Count} uploads");
        foreach (var u in uploads) {
            Console.WriteLine($"frame {u.Frame,5}  chr ${u.StartAddr:X4}-${u.EndAddr:X4} ({u.Count,5} bytes)  pc=${u.Pc:X4} bank={u.PrgBank}  zp[0..15]={string.Join(" ", u.Zp.Take(16).Select(b => b.ToString("X2")))}");
        }
    }
}
