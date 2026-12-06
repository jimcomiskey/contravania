namespace RomExtractor.Core;

public readonly struct Color {
    public readonly byte R, G, B, A;

    public Color(int r, int g, int b, int a) {
        R = (byte)r;
        G = (byte)g;
        B = (byte)b;
        A = (byte)a;
    }

    public static Color Black => new Color(0, 0, 0, 255);
}
