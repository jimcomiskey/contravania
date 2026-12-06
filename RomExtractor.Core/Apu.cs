namespace RomExtractor.Core;

// Offline model of the NES APU (two pulse channels, triangle, noise, DMC). It replays the register writes recorded
// from the sound driver and produces mono 16-bit PCM.
public sealed class Apu {
    public const int SampleRate = 44100;
    public const int ChannelCount = 5;

    const double CpuHz = 1789773.0;
    const double FrameHz = 60.0988;

    static readonly byte[] LengthTable = {
        10, 254, 20, 2, 40, 4, 80, 6, 160, 8, 60, 10, 14, 12, 26, 14,
        12, 16, 24, 18, 48, 20, 96, 22, 192, 24, 72, 26, 16, 28, 32, 30 };
    static readonly int[] NoisePeriods = { 4, 8, 16, 32, 64, 96, 128, 160, 202, 254, 380, 508, 762, 1016, 2034, 4068 };
    static readonly int[] DmcPeriods = { 428, 380, 340, 320, 286, 254, 226, 214, 190, 160, 142, 128, 106, 84, 72, 54 };
    static readonly byte[][] DutyTable = {
        new byte[] { 0, 1, 0, 0, 0, 0, 0, 0 },
        new byte[] { 0, 1, 1, 0, 0, 0, 0, 0 },
        new byte[] { 0, 1, 1, 1, 1, 0, 0, 0 },
        new byte[] { 1, 0, 0, 1, 1, 1, 1, 1 } };

    sealed class Envelope {
        public bool Loop, Constant, Start;
        public int Volume, Divider, Decay;

        public void Clock() {
            if (Start) {
                Start = false;
                Decay = 15;
                Divider = Volume;
            } else if (Divider == 0) {
                Divider = Volume;
                if (Decay > 0) Decay--;
                else if (Loop) Decay = 15;
            } else {
                Divider--;
            }
        }

        public int Output => Constant ? Volume : Decay;
    }

    sealed class Pulse {
        readonly bool isFirst;
        public readonly Envelope Env = new();
        public int Duty, Timer, TimerCounter, Step, Length;
        public bool Enabled, SweepEnabled, SweepNegate, SweepReload;
        public int SweepPeriod, SweepShift, SweepDivider;

        public Pulse(bool first) { isFirst = first; }

        public void Write(int reg, byte v) {
            switch (reg) {
                case 0:
                    Duty = v >> 6;
                    Env.Loop = (v & 0x20) != 0;
                    Env.Constant = (v & 0x10) != 0;
                    Env.Volume = v & 0x0F;
                    break;
                case 1:
                    SweepEnabled = (v & 0x80) != 0;
                    SweepPeriod = (v >> 4) & 7;
                    SweepNegate = (v & 0x08) != 0;
                    SweepShift = v & 7;
                    SweepReload = true;
                    break;
                case 2:
                    Timer = (Timer & 0x700) | v;
                    break;
                case 3:
                    Timer = (Timer & 0x0FF) | ((v & 7) << 8);
                    if (Enabled) Length = LengthTable[v >> 3];
                    Step = 0;
                    Env.Start = true;
                    break;
            }
        }

        int Target() {
            int delta = Timer >> SweepShift;
            return SweepNegate ? Timer - delta - (isFirst ? 1 : 0) : Timer + delta;
        }

        bool Muted => Timer < 8 || Target() > 0x7FF;

        public void ClockSweep() {
            if (SweepDivider == 0 && SweepEnabled && SweepShift != 0 && !Muted) Timer = Target();
            if (SweepDivider == 0 || SweepReload) {
                SweepDivider = SweepPeriod;
                SweepReload = false;
            } else {
                SweepDivider--;
            }
        }

        public void ClockLength() { if (!Env.Loop && Length > 0) Length--; }

        public void ClockTimer() {
            if (TimerCounter == 0) {
                TimerCounter = Timer;
                Step = (Step + 1) & 7;
            } else {
                TimerCounter--;
            }
        }

        public int Output => (!Enabled || Length == 0 || Muted || DutyTable[Duty][Step] == 0) ? 0 : Env.Output;
    }

    sealed class Triangle {
        public bool Enabled, Control, ReloadFlag;
        public int LinearReload, Linear, Timer, TimerCounter, Step, Length;

        public void Write(int reg, byte v) {
            switch (reg) {
                case 0:
                    Control = (v & 0x80) != 0;
                    LinearReload = v & 0x7F;
                    break;
                case 2:
                    Timer = (Timer & 0x700) | v;
                    break;
                case 3:
                    Timer = (Timer & 0x0FF) | ((v & 7) << 8);
                    if (Enabled) Length = LengthTable[v >> 3];
                    ReloadFlag = true;
                    break;
            }
        }

        public void ClockLinear() {
            if (ReloadFlag) Linear = LinearReload;
            else if (Linear > 0) Linear--;
            if (!Control) ReloadFlag = false;
        }

        public void ClockLength() { if (!Control && Length > 0) Length--; }

        public void ClockTimer() {
            if (TimerCounter == 0) {
                TimerCounter = Timer;
                if (Length > 0 && Linear > 0) Step = (Step + 1) & 31;
            } else {
                TimerCounter--;
            }
        }

        public int Output => Timer < 2 ? 7 : (Step < 16 ? 15 - Step : Step - 16);
    }

    sealed class Noise {
        public readonly Envelope Env = new();
        public bool Enabled, ShortMode;
        public int Period = 4, Counter, Shift = 1, Length;

        public void Write(int reg, byte v) {
            switch (reg) {
                case 0:
                    Env.Loop = (v & 0x20) != 0;
                    Env.Constant = (v & 0x10) != 0;
                    Env.Volume = v & 0x0F;
                    break;
                case 2:
                    ShortMode = (v & 0x80) != 0;
                    Period = NoisePeriods[v & 0x0F];
                    break;
                case 3:
                    if (Enabled) Length = LengthTable[v >> 3];
                    Env.Start = true;
                    break;
            }
        }

        public void ClockLength() { if (!Env.Loop && Length > 0) Length--; }

        public void ClockTimer() {
            if (--Counter > 0) return;
            Counter = Period;
            int feedback = (Shift & 1) ^ ((Shift >> (ShortMode ? 6 : 1)) & 1);
            Shift = (Shift >> 1) | (feedback << 14);
        }

        public int Output => (!Enabled || Length == 0 || (Shift & 1) != 0) ? 0 : Env.Output;
    }

    sealed class Dmc {
        readonly byte[] prg;
        public bool Loop;
        public int Period = DmcPeriods[0], Counter, Level, SampleAddress = 0xC000, SampleLength = 1;
        int address, remaining, buffer = -1, shift, bitsRemaining = 8;
        bool silence = true;

        public Dmc(byte[] prgRom) { prg = prgRom; }

        public bool Active => remaining > 0;

        public void Write(int reg, byte v) {
            switch (reg) {
                case 0:
                    Loop = (v & 0x40) != 0;
                    Period = DmcPeriods[v & 0x0F];
                    break;
                case 1:
                    Level = v & 0x7F;
                    break;
                case 2:
                    SampleAddress = 0xC000 + v * 64;
                    break;
                case 3:
                    SampleLength = v * 16 + 1;
                    break;
            }
        }

        public void SetEnabled(bool on) {
            if (!on) remaining = 0;
            else if (remaining == 0) Restart();
        }

        void Restart() {
            address = SampleAddress;
            remaining = SampleLength;
            Fill();
        }

        void Fill() {
            if (buffer >= 0 || remaining == 0) return;
            buffer = ReadSample(address);
            address = address == 0xFFFF ? 0x8000 : address + 1;
            if (--remaining == 0 && Loop) Restart();
        }

        int ReadSample(int addr) =>
            addr >= 0xC000 ? prg[prg.Length - 0x4000 + (addr - 0xC000)] : prg[0x4000 + (addr - 0x8000)];

        public void ClockTimer() {
            if (--Counter > 0) return;
            Counter = Period;
            if (!silence) {
                if ((shift & 1) != 0) { if (Level <= 125) Level += 2; }
                else if (Level >= 2) Level -= 2;
                shift >>= 1;
            }
            if (--bitsRemaining == 0) {
                bitsRemaining = 8;
                if (buffer < 0) {
                    silence = true;
                } else {
                    silence = false;
                    shift = buffer;
                    buffer = -1;
                    Fill();
                }
            }
        }

        public int Output => Level;
    }

    readonly Pulse pulse1 = new(true), pulse2 = new(false);
    readonly Triangle triangle = new();
    readonly Noise noise = new();
    readonly Dmc dmc;
    int frameCounter;
    bool fiveStep;

    const double CyclesPerSample = CpuHz / SampleRate;
    const double CyclesPerFrame = CpuHz / FrameHz;
    public const int MaxSamplesPerFrame = (int)(SampleRate / FrameHz) + 2;

    double frameEnd, sampleAcc, mixAcc, hpIn, hpOut, mix;
    int mixCount, lastLevels = -1;
    long cycle;

    // Bit 0..4: pulse 1, pulse 2, triangle, noise, DMC. Cleared bits are silenced in the mix only.
    public int ChannelMask { get; set; } = 0x1F;

    public Apu(byte[] prgRom) { dmc = new Dmc(prgRom); }

    public void WriteRegister(int reg, byte v) {
        if (reg < 0x04) pulse1.Write(reg, v);
        else if (reg < 0x08) pulse2.Write(reg - 4, v);
        else if (reg < 0x0C) triangle.Write(reg - 8, v);
        else if (reg < 0x10) noise.Write(reg - 12, v);
        else if (reg < 0x14) dmc.Write(reg - 0x10, v);
        else if (reg == 0x15) {
            pulse1.Enabled = (v & 1) != 0; if (!pulse1.Enabled) pulse1.Length = 0;
            pulse2.Enabled = (v & 2) != 0; if (!pulse2.Enabled) pulse2.Length = 0;
            triangle.Enabled = (v & 4) != 0; if (!triangle.Enabled) triangle.Length = 0;
            noise.Enabled = (v & 8) != 0; if (!noise.Enabled) noise.Length = 0;
            dmc.SetEnabled((v & 0x10) != 0);
        } else if (reg == 0x17) {
            fiveStep = (v & 0x80) != 0;
            frameCounter = 0;
            if (fiveStep) { ClockQuarter(); ClockHalf(); }
        }
    }

    void ClockQuarter() {
        pulse1.Env.Clock();
        pulse2.Env.Clock();
        noise.Env.Clock();
        triangle.ClockLinear();
    }

    void ClockHalf() {
        pulse1.ClockLength(); pulse1.ClockSweep();
        pulse2.ClockLength(); pulse2.ClockSweep();
        triangle.ClockLength();
        noise.ClockLength();
    }

    void ClockFrameCounter() {
        frameCounter++;
        if (frameCounter == 7457) ClockQuarter();
        else if (frameCounter == 14913) { ClockQuarter(); ClockHalf(); }
        else if (frameCounter == 22371) ClockQuarter();
        else if (!fiveStep && frameCounter == 29829) { ClockQuarter(); ClockHalf(); frameCounter = 0; }
        else if (fiveStep && frameCounter == 37281) { ClockQuarter(); ClockHalf(); frameCounter = 0; }
    }

    // Runs the APU for one video frame (about 735 samples at 44.1 kHz) and writes them to buffer; returns the sample count.
    public int AdvanceFrame(short[] buffer) {
        int count = 0;
        frameEnd += CyclesPerFrame;
        while (cycle < (long)frameEnd) {
            cycle++;
            ClockFrameCounter();
            triangle.ClockTimer();
            noise.ClockTimer();
            dmc.ClockTimer();
            if ((cycle & 1) == 0) {
                pulse1.ClockTimer();
                pulse2.ClockTimer();
            }

            int mask = ChannelMask;
            int p1 = (mask & 1) != 0 ? pulse1.Output : 0;
            int p2 = (mask & 2) != 0 ? pulse2.Output : 0;
            int tri = (mask & 4) != 0 ? triangle.Output : 0;
            int noi = (mask & 8) != 0 ? noise.Output : 0;
            int dm = (mask & 16) != 0 ? dmc.Output : 0;
            int levels = (p1 + p2) | (tri << 5) | (noi << 9) | (dm << 13);
            if (levels != lastLevels) {
                lastLevels = levels;
                double pulseOut = p1 + p2 == 0 ? 0 : 95.88 / (8128.0 / (p1 + p2) + 100);
                double tndSum = tri / 8227.0 + noi / 12241.0 + dm / 22638.0;
                mix = pulseOut + (tndSum == 0 ? 0 : 159.79 / (1 / tndSum + 100));
            }
            mixAcc += mix;
            mixCount++;

            sampleAcc += 1;
            if (sampleAcc >= CyclesPerSample) {
                sampleAcc -= CyclesPerSample;
                double x = mixAcc / mixCount;
                mixAcc = 0;
                mixCount = 0;
                hpOut = x - hpIn + 0.9965 * hpOut;
                hpIn = x;
                buffer[count++] = (short)Math.Clamp(hpOut * 40000, short.MinValue, short.MaxValue);
            }
        }
        return count;
    }

    // Replays a recording offline. channelMask bit 0..4: pulse 1, pulse 2, triangle, noise, DMC.
    public static short[] Render(byte[] prgRom, SoundRecording recording, int channelMask = 0x1F) {
        var apu = new Apu(prgRom) { ChannelMask = channelMask };
        var samples = new List<short>((int)(recording.FrameCount * SampleRate / FrameHz) + SampleRate);
        var frameBuffer = new short[MaxSamplesPerFrame];
        int writeIndex = 0;

        for (int frame = 0; frame < recording.FrameCount; frame++) {
            while (writeIndex < recording.Writes.Count && recording.Writes[writeIndex].Frame <= frame) {
                var w = recording.Writes[writeIndex++];
                apu.WriteRegister(w.Register, w.Value);
            }
            int n = apu.AdvanceFrame(frameBuffer);
            for (int i = 0; i < n; i++) samples.Add(frameBuffer[i]);
        }

        return samples.ToArray();
    }
}