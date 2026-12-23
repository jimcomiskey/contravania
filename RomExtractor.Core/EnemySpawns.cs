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
namespace RomExtractor.Core;

public class EnemySpawns {
    const int StageTable = 0xB513;
    const int Bank = 2;
    const int SoldierTimerTable = 0xB579;
    const int SoldierAttributePointers = 0xB7BB, SoldierInitialAttributeTable = 0xB80F, SoldierInitialXTable = 0xB647;
    const int StageCount = 8, SoldierInitialAttributeCount = 0x1C, SoldierInitialXCount = 0x10;
    const int FixedBank = 7, WeaponStrengthTable = 0xD49B, WeaponCount = 5;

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

    // soldier_level_attributes_ptr_tbl points each stage at a list with one byte per screen (from screen 1), and the lists are stored one
    // after the other up to gen_soldier_initial_attr_tbl, so a list ends where the next one starts.
    public byte[] SoldierScreenAttributes(int stage) {
        var starts = Enumerable.Range(0, StageCount).Select(s => ReadWord(SoldierAttributePointers + s * 2)).ToList();
        int start = starts[stage];
        int end = starts.Where(p => p > start).DefaultIfEmpty(SoldierInitialAttributeTable).Min();
        if (start < SoldierAttributePointers || end > SoldierInitialAttributeTable)
            throw new InvalidDataException($"Stage {stage}'s soldier generation attributes are not where expected.");
        return Enumerable.Range(start, end - start).Select(a => Read(a)).ToArray();
    }

    // gen_soldier_initial_attr_tbl: 4 candidate ENEMY_ATTRIBUTES values for each of 7 kinds of screen.
    public byte[] SoldierInitialAttributes() => Enumerable.Range(0, SoldierInitialAttributeCount).Select(i => Read(SoldierInitialAttributeTable + i)).ToArray();

    // gen_soldier_initial_x_pos: the screen edges a soldier can appear from (always $0A or $FA).
    public byte[] SoldierInitialX() {
        var table = Enumerable.Range(0, SoldierInitialXCount).Select(i => Read(SoldierInitialXTable + i)).ToArray();
        if (table.Any(x => x != 0x0A && x != 0xFA)) throw new InvalidDataException("The soldier generation X positions are not where expected.");
        return table;
    }

    // weapon_strength (in the fixed bank): how strong each weapon makes the enemies, which speeds up the soldier generator.
    public byte[] WeaponStrengths() => Enumerable.Range(0, WeaponCount).Select(i => prg[FixedBank * 0x4000 + WeaponStrengthTable + i - 0xC000]).ToArray();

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
}
