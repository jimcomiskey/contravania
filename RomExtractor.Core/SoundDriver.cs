namespace RomExtractor.Core;

public readonly record struct ApuWrite(int Frame, int Register, byte Value);

// The APU register writes Contra's sound driver makes for one sound ID, frame by frame.
// For music that repeats, frames [LoopStartFrame, FrameCount) are the part that loops.
public sealed class SoundRecording {
    public int Id;
    public List<ApuWrite> Writes = new();
    public int FrameCount;
    public int LoopStartFrame = -1;
    public bool Loops => LoopStartFrame >= 0;
}

// Runs the sound driver that lives in PRG bank 1 on the 6502 core: just the driver's init, "play sound" and per-frame update
// routines, with no game, PPU or input around them. Every APU register write it makes is recorded and passed to the optional hook,
// so it can be synthesized offline (Record) or live (LiveSoundPlayer).
public sealed class SoundDriver : IBus {
    const ushort ReturnSentinel = 0xFFF0;
    const ushort InitRoutine = 0x8712, RequestRoutine = 0x879B, UpdateRoutine = 0x80D5;
    const int DriverBank = 1;
    const int StateStart = 0x100, StateLength = 0x90;
    const int TailFrames = 12;

    readonly byte[] prg;
    readonly byte[] ram = new byte[0x800];
    readonly CPU cpu;
    readonly List<ApuWrite> writes = new();
    int frame;

    readonly Action<int, byte> registerWritten;

    public SoundDriver(byte[] prgRom, Action<int, byte> registerWritten = null) {
        prg = prgRom;
        this.registerWritten = registerWritten;
        cpu = new CPU(this);
        Call(InitRoutine, 0);
    }

    // The parts of the ROM the driver reads: its own bank (1) and the fixed bank (7, which also holds the DMC samples).
    // Nothing else is needed to make sound, so that is all the game keeps.
    public static byte[] ExtractBanks(byte[] prgRom) {
        var banks = new byte[2 * 0x4000];
        Array.Copy(prgRom, DriverBank * 0x4000, banks, 0, 0x4000);
        Array.Copy(prgRom, prgRom.Length - 0x4000, banks, 0x4000, 0x4000);
        return banks;
    }

    // Rebuilds a PRG-sized array from ExtractBanks output, so the driver and APU can address it like the real ROM.
    public static byte[] ExpandBanks(byte[] banks, int prgSize = 8 * 0x4000) {
        var prg = new byte[prgSize];
        Array.Copy(banks, 0, prg, DriverBank * 0x4000, 0x4000);
        Array.Copy(banks, 0x4000, prg, prgSize - 0x4000, 0x4000);
        return prg;
    }

    // The music the game starts for a level: byte 1 of each 2-byte entry of the table at $CEC8 in the fixed bank.
    public static int LevelMusicId(byte[] prgRom, int level) => prgRom[prgRom.Length - 0x4000 + (0xCEC9 - 0xC000) + level * 2];
    public void Play(int soundId) => Call(RequestRoutine, (byte)soundId);

    // Silences everything, like the game does when a stage ends.
    public void Stop() => Call(InitRoutine, 0);

    public void RunFrame() {
        Call(UpdateRoutine, 0);
        frame++;
    }

    public static SoundRecording Record(byte[] prgRom, int soundId, int maxFrames = 60 * 300) {
        var driver = new SoundDriver(prgRom);
        driver.Play(soundId);

        var recording = new SoundRecording { Id = soundId };
        var seen = new Dictionary<string, int>();
        seen[driver.StateKey()] = 0;
        int quietFrames = 0;

        while (driver.frame < maxFrames) {
            driver.RunFrame();

            if (!driver.Active) {
                if (++quietFrames > TailFrames) break;
                continue;
            }

            string key = driver.StateKey();
            if (seen.TryGetValue(key, out int first)) {
                recording.LoopStartFrame = first;
                break;
            }
            seen[key] = driver.frame;
        }

        recording.FrameCount = driver.frame;
        recording.Writes = driver.writes.Where(w => w.Frame < recording.FrameCount).ToList();
        return recording;
    }

    // Channel 0-5 "current sound" slots; all zero means nothing is playing.
    public bool Active {
        get {
            for (int i = 0; i < 6; i++) if (ram[0x106 + i] != 0) return true;
            return false;
        }
    }

    string StateKey() => Convert.ToHexString(ram, StateStart, StateLength);

    public byte Read(ushort address) {
        if (address < 0x2000) return ram[address & 0x7FF];
        if (address >= 0xC000) return prg[prg.Length - 0x4000 + (address - 0xC000)];
        if (address >= 0x8000) return prg[DriverBank * 0x4000 + (address - 0x8000)];
        return 0;
    }

    public void Write(ushort address, byte value) {
        if (address < 0x2000) ram[address & 0x7FF] = value;
        else if (address >= 0x4000 && address <= 0x4017) {
            writes.Add(new ApuWrite(frame, address - 0x4000, value));
            registerWritten?.Invoke(address - 0x4000, value);
        }
    }

    void Call(ushort routine, byte a) {
        cpu.A = a;
        cpu.SP = 0xFD;
        cpu.status = 0x24;
        ram[0x1FF] = (byte)((ReturnSentinel - 1) >> 8);
        ram[0x1FE] = (byte)((ReturnSentinel - 1) & 0xFF);
        cpu.PC = routine;
        int guard = 0;
        while (cpu.PC != ReturnSentinel) {
            cpu.ExecuteInstruction();
            if (++guard > 2_000_000) throw new InvalidOperationException($"Sound routine ${routine:X4} did not return");
        }
    }
}
