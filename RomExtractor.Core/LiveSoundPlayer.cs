namespace RomExtractor.Core;

// Plays Contra's sounds the way the console does: the game's own sound driver runs once per video frame and drives a
// real-time APU. Request sounds with Play from any thread; pull audio with Read from the audio thread.
public sealed class LiveSoundPlayer {
    readonly object gate = new();
    readonly Apu apu;
    readonly SoundDriver driver;
    readonly Queue<int> requests = new();
    readonly short[] frameBuffer = new short[Apu.MaxSamplesPerFrame];
    int frameLength, framePosition;
    bool stopRequested;

    public LiveSoundPlayer(byte[] prgRom) {
        apu = new Apu(prgRom);
        driver = new SoundDriver(prgRom, apu.WriteRegister);
    }

    public int ChannelMask {
        get { lock (gate) return apu.ChannelMask; }
        set { lock (gate) apu.ChannelMask = value; }
    }

    // True while a requested sound has not finished: still queued, or running on any channel.
    public bool Active {
        get { lock (gate) return requests.Count > 0 || stopRequested || driver.Active; }
    }

    // Takes effect at the next video frame. A new sound only replaces a playing one on a channel if its priority allows it.
    public void Play(int soundId) {
        lock (gate) requests.Enqueue(soundId);
    }

    public void Stop() {
        lock (gate) {
            requests.Clear();
            stopRequested = true;
        }
    }

    // Fills buffer with mono 16-bit samples at Apu.SampleRate, running the driver and APU as needed. Always fills it completely.
    public void Read(Span<short> buffer) {
        lock (gate) {
            int written = 0;
            while (written < buffer.Length) {
                if (framePosition >= frameLength) NextFrame();
                int n = Math.Min(buffer.Length - written, frameLength - framePosition);
                frameBuffer.AsSpan(framePosition, n).CopyTo(buffer.Slice(written));
                framePosition += n;
                written += n;
            }
        }
    }

    void NextFrame() {
        if (stopRequested) {
            stopRequested = false;
            driver.Stop();
        }
        while (requests.Count > 0) driver.Play(requests.Dequeue());
        driver.RunFrame();
        frameLength = apu.AdvanceFrame(frameBuffer);
        framePosition = 0;
    }
}
