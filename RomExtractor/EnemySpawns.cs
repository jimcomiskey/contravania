// Static decoder for Contra's scripted enemy spawns (code at $B419 in PRG bank 2).
//
// $B513 (bank 2): per-stage pointer to a per-screen pointer table, indexed by the current screen ($64).
// Each screen points to a list that ends with $FF.
//
// Outdoor stages (horizontal and vertical scrolling), per entry:
//   byte 0: scroll position that triggers the spawn (bit 0 = "must spawn" flag)
//   byte 1: bits 0-5 enemy type, bits 6-7 = number of extra position bytes
//   byte 2..: high nibble = cross-axis position (pixels), low nibble = enemy attribute
//   The enemy appears at the screen edge ($F0) when the scroll reaches the trigger value,
//   so in a horizontal stage its world x is screen * 256 + trigger + $F0.
// Indoor stages (base levels), per room: a header byte, then 3-byte entries until $FF:
//   byte 0: x high nibble | y low nibble (16px units), byte 1: bit 7/6 add 8 to y/x, bits 0-5 type, byte 2: attribute
public class EnemySpawns {
    const int StageTable = 0xB513;
    const int Bank = 2;
    const int SoldierTimerTable = 0xB579;

    readonly byte[] prg;

    public EnemySpawns(byte[] prgRom) {
        prg = prgRom;
    }

    byte Read(int addr) => prg[Bank * 0x4000 + (addr - 0x8000)];
    int ReadWord(int addr) => Read(addr) | (Read(addr + 1) << 8);

    // X and Y are world pixels for horizontal stages and room pixels for indoor stages; Y is -1 when not derived (vertical stage).
    public record Spawn(int Screen, int Trigger, bool Required, int Type, int X, int Y, int Attribute);

    // Initial delay (frames, before per-game adjustments) of the random soldier generator; 0 means the stage has none.
    public int SoldierGenerationTimer(int stage) => Read(SoldierTimerTable + stage);

    public List<Spawn> Load(int stage, StageLayout.Stage layout) {
        var spawns = new List<Spawn>();
        int screenTable = ReadWord(StageTable + stage * 2);
        // the first screen list directly follows the pointer table, which gives the number of lists
        int screenCount = (ReadWord(screenTable) - screenTable) / 2;
        for (int screen = 0; screen < screenCount; screen++) {
            int ptr = ReadWord(screenTable + screen * 2);
            if (layout.Indoor) {
                ptr++;
                while (Read(ptr) != 0xFF) {
                    byte b0 = Read(ptr), b1 = Read(ptr + 1), b2 = Read(ptr + 2);
                    ptr += 3;
                    spawns.Add(new Spawn(screen, 0, false, b1 & 0x3F, ((b0 << 4) & 0xF0) + ((b1 & 0x40) != 0 ? 8 : 0), (b0 & 0xF0) + ((b1 & 0x80) != 0 ? 8 : 0), b2));
                }
                continue;
            }
            while (Read(ptr) != 0xFF) {
                byte b0 = Read(ptr++);
                byte b1 = Read(ptr++);
                int count = (b1 >> 6) + 1;
                for (int i = 0; i < count; i++) {
                    byte b2 = Read(ptr++);
                    int trigger = b0 & 0xFE;
                    int x = layout.Vertical ? b2 & 0xF0 : screen * 256 + trigger + 0xF0;
                    int y = layout.Vertical ? -1 : b2 & 0xF0;
                    spawns.Add(new Spawn(screen, trigger, (b0 & 1) != 0, b1 & 0x3F, x, y, b2 & 0x0F));
                }
            }
        }
        return spawns;
    }

    // Enemy type names from the community disassembly's glossary; types 0-15 are shared, 16+ depend on the stage.
    static readonly string[] CommonNames = {
        "WeaponItem", "Bullet", "PillBoxSensor", "FlyingCapsule", "RotatingGun", "Soldier", "Sniper", "RedTurret",
        "WallCannon", "Unused09", "WallPlating", "MortarShot", "ScubaDiver", "Unused0D", "Basquez", "BasquezBullet" };
    static readonly string[][] StageNames = {
        new[] { "BombTurret", "PlatedDoor", "ExplodingBridge" },
        new[] { "BossEye", "Roller", "Grenade", "WallTurret", "Core", "IndoorSoldier", "JumpingSoldier", "GrenadeLauncher", "GroupOfFourSoldiers", "IndoorSoldierGenerator", "IndoorRollerGenerator", "BossEyeFireRing", "Godomuga", "Gardegura", "Garth", "Rangel", "GarthRangelGenerator" },
        new[] { "FloatingRockPlatform", "MovingFlame", "RockCave", "FallingRock", "Dragon", "DragonTentacleOrb" },
        new[] { "BossEye", "Roller", "Grenade", "WallTurret", "Core", "IndoorSoldier", "JumpingSoldier", "GrenadeLauncher", "GroupOfFourSoldiers", "IndoorSoldierGenerator", "IndoorRollerGenerator", "BossEyeFireRing", "Godomuga", "Gardegura", "Garth", "Rangel", "GarthRangelGenerator" },
        new[] { "IceGrenadeGenerator", "IceGrenade", "Tank", "IceSeparator", "AlienCarrier", "FlyingSaucer", "DropBomb" },
        new[] { "FireBeamDown", "FireBeamLeft", "FireBeamRight", "GiantBossSoldier", "SpikedProjectile" },
        new[] { "Claw", "RisingSpikedWall", "TallSpikedWall", "MiningCartGenerator", "MiningCart", "StationaryMiningCart", "ArmoredDoor", "MortarLauncher", "SoldierGenerator" },
        new[] { "EmperorDemonDragonGodJava", "Bundle", "Wadder", "PoisonousInsectGel", "Bugger", "Eggron", "GomeramosKing" } };

    public static string TypeName(int stage, int type) {
        if (type < 16) return CommonNames[type];
        var names = StageNames[stage];
        return type - 16 < names.Length ? names[type - 16] : $"Stage{stage}Type{type:X2}";
    }

    // Weapon item attribute (weapon items, flying capsules and pill box sensors share it).
    public static readonly string[] WeaponNames = { "Rapid", "Machine", "Flame", "Spread", "Laser", "Barrier", "Falcon", "Falcon" };

    static readonly string[] Digits = {
        "111101101101111", "010110010010111", "111001111100111", "111001111001111",
        "101101111001001", "111100111001111", "111100111101111", "111001001001001",
        "111101111101111", "111101111001111", "111101111101101", "110101110101110",
        "111100100100111", "110101101101110", "111100110100111", "111100110100100" };

    static void DrawHex(Color[] pixels, int width, int height, int x, int y, int value, Color color) {
        foreach (int nibble in new[] { value >> 4, value & 0xF }) {
            for (int i = 0; i < 15; i++) {
                if (Digits[nibble][i] != '1') continue;
                int px = x + i % 3, py = y + i / 3;
                if (px >= 0 && px < width && py >= 0 && py < height) pixels[py * width + px] = color;
            }
            x += 4;
        }
    }

    // Draws each scripted spawn on the stitched stage map: a marker at the world position plus the type id in hex.
    public static void RenderOverlay(string romPath, string outDir) {
        var cartridge = new Cartridge(romPath);
        var scripts = new GraphicsScripts(cartridge.prgROM);
        var stageData = new StageData(cartridge.prgROM);
        var layout = new StageLayout(cartridge.prgROM);
        var spawner = new EnemySpawns(cartridge.prgROM);
        Directory.CreateDirectory(outDir);
        for (int n = 0; n < 8; n++) {
            var stage = layout.Load(n);
            if (stage.Vertical || stage.Indoor) continue;
            var (chr, _) = stageData.BuildChr(n, scripts);
            var pixels = StageLayout.Render(stage, chr, stageData.GetPalettes(n)[..4], 1, out int width, out int height);
            foreach (var s in spawner.Load(n, stage)) {
                for (int i = -2; i <= 2; i++) {
                    foreach (var (px, py) in new[] { (s.X + i, s.Y), (s.X, s.Y + i) })
                        if (px >= 0 && px < width && py >= 0 && py < height) pixels[py * width + px] = new Color(255, 0, 255, 255);
                }
                DrawHex(pixels, width, height, s.X + 3, s.Y - 7, s.Type, new Color(255, 255, 0, 255));
            }
            // Split into 3-screen chunks at 2x so the type labels are legible.
            for (int chunk = 0; chunk * 768 < width; chunk++) {
                int cw = Math.Min(768, width - chunk * 768);
                var part = new Color[cw * height];
                for (int y = 0; y < height; y++) Array.Copy(pixels, y * width + chunk * 768, part, y * cw, cw);
                string path = Path.Combine(outDir, $"spawns{n}_{StageData.Names[n]}_{chunk}.png");
                PngWriter.Save(path, part, cw, height, 2);
                Console.WriteLine($"wrote {path}");
            }
        }
    }

    public static void Dump(string romPath, int stageNumber) {
        var cartridge = new Cartridge(romPath);
        var stage = new StageLayout(cartridge.prgROM).Load(stageNumber);
        var decoder = new EnemySpawns(cartridge.prgROM);
        var spawns = decoder.Load(stageNumber, stage);
        string kind = stage.Indoor ? "indoor" : stage.Vertical ? "vertical" : "horizontal";
        Console.WriteLine($"stage {stageNumber} {StageData.Names[stageNumber]} ({kind}): {spawns.Count} spawns, soldier generator timer=${decoder.SoldierGenerationTimer(stageNumber):X2}");
        foreach (var s in spawns) {
            string attribute = s.Type is 0 or 2 or 3 ? WeaponNames[s.Attribute & 7] : $"{s.Attribute:X}";
            Console.WriteLine($"  screen {s.Screen,2} trigger=${s.Trigger:X2}{(s.Required ? "*" : " ")} type=${s.Type:X2} {TypeName(stageNumber, s.Type),-18} x={s.X,4} y={s.Y,4} attr={attribute}");
        }
    }
}
