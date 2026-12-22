using NAudio.Wave;
using RomExtractor.Core;

namespace RomSoundTest;

// Feeds NAudio from the live sound driver; audio is generated as the output device asks for it.
sealed class LivePcmProvider : IWaveProvider {
    readonly LiveSoundPlayer player;

    public LivePcmProvider(LiveSoundPlayer player) { this.player = player; }

    public WaveFormat WaveFormat { get; } = new WaveFormat(Apu.SampleRate, 16, 1);

    public int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public int Read(Span<byte> buffer) {
        int bytes = buffer.Length & ~1;
        player.Read(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(buffer.Slice(0, bytes)));
        return bytes;
    }
}
