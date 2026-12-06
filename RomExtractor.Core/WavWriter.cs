namespace RomExtractor.Core;

public static class WavWriter {
    public static byte[] ToBytes(short[] samples, int sampleRate = Apu.SampleRate) {
        using var ms = new MemoryStream(44 + samples.Length * 2);
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8);
        w.Write(36 + samples.Length * 2);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(sampleRate);
        w.Write(sampleRate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(samples.Length * 2);
        foreach (short s in samples) w.Write(s);
        w.Flush();
        return ms.ToArray();
    }

    public static void Save(string path, short[] samples, int sampleRate = Apu.SampleRate) =>
        File.WriteAllBytes(path, ToBytes(samples, sampleRate));
}
