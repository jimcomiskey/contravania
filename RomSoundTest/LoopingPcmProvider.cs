using NAudio.Wave;
using RomExtractor.Core;

namespace RomSoundTest;

// Plays 16-bit mono PCM once, or as intro + loop when a loop start is given.
sealed class LoopingPcmProvider : IWaveProvider {
    readonly short[] pcm;
    readonly int loopStart;
    readonly bool loops;
    int position;

    public LoopingPcmProvider(short[] pcm, int loopStartSample) {
        this.pcm = pcm;
        loopStart = loopStartSample;
        loops = loopStartSample >= 0 && loopStartSample < pcm.Length;
    }

    public WaveFormat WaveFormat { get; } = new WaveFormat(Apu.SampleRate, 16, 1);

    public int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public int Read(Span<byte> buffer) {
        int count = buffer.Length;
        int written = 0;
        while (written < count) {
            if (position >= pcm.Length) {
                if (!loops) break;
                position = loopStart;
            }
            int samples = Math.Min((count - written) / 2, pcm.Length - position);
            if (samples == 0) break;
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(pcm.AsSpan(position, samples)).CopyTo(buffer.Slice(written));
            position += samples;
            written += samples * 2;
        }
        return written;
    }
}
