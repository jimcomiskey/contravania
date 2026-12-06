namespace RomExtractor.Core;

public static class NesColors {
    public static Color Get(int index) => Table[index % 64];

    //NES 64 Color Palette
    public static readonly Color[] Table = new Color[] {
        new Color(84, 84, 84, 255),    new Color(0, 30, 116, 255),   new Color(8, 16, 144, 255),   new Color(48, 0, 136, 255),
        new Color(68, 0, 100, 255),    new Color(92, 0, 48, 255),    new Color(84, 4, 0, 255),     new Color(60, 24, 0, 255),
        new Color(32, 42, 0, 255),     new Color(8, 58, 0, 255),     new Color(0, 64, 0, 255),     new Color(0, 60, 0, 255),
        new Color(0, 50, 60, 255),     new Color(0, 0, 0, 255),      new Color(0, 0, 0, 255),      new Color(0, 0, 0, 255),
        new Color(152, 150, 152, 255), new Color(8, 76, 196, 255),   new Color(48, 50, 236, 255),  new Color(92, 30, 228, 255),
        new Color(136, 20, 176, 255),  new Color(160, 20, 100, 255), new Color(152, 34, 32, 255),  new Color(120, 60, 0, 255),
        new Color(84, 90, 0, 255),     new Color(40, 114, 0, 255),   new Color(8, 124, 0, 255),    new Color(0, 118, 40, 255),
        new Color(0, 102, 120, 255),   new Color(0, 0, 0, 255),      new Color(0, 0, 0, 255),      new Color(0, 0, 0, 255),
        new Color(236, 238, 236, 255), new Color(76, 154, 236, 255), new Color(120, 124, 236, 255),new Color(176, 98, 236, 255),
        new Color(228, 84, 236, 255),  new Color(236, 88, 180, 255), new Color(236, 106, 100, 255),new Color(212, 136, 32, 255),
        new Color(160, 170, 0, 255),   new Color(116, 196, 0, 255),  new Color(76, 208, 32, 255),  new Color(56, 204, 108, 255),
        new Color(56, 180, 204, 255),  new Color(60, 60, 60, 255),   new Color(0, 0, 0, 255),      new Color(0, 0, 0, 255),
        new Color(236, 238, 236, 255), new Color(168, 204, 236, 255),new Color(188, 188, 236, 255),new Color(212, 178, 236, 255),
        new Color(236, 174, 236, 255), new Color(236, 174, 212, 255),new Color(236, 180, 176, 255),new Color(228, 196, 144, 255),
        new Color(204, 210, 120, 255), new Color(180, 222, 120, 255),new Color(168, 226, 144, 255),new Color(152, 226, 180, 255),
        new Color(160, 214, 228, 255), new Color(160, 162, 160, 255),new Color(0, 0, 0, 255),      new Color(0, 0, 0, 255)
    };
}
