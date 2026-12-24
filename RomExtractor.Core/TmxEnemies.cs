// Builds the Tiled object groups (and the single-tile placeholder tilesets they reference) from the ROM's spawn data.
// Only enemy types that Contravania has an actor for go into WaitingEnemies; everything else is exported
// in UnmappedEnemies so no ROM data is lost.
namespace RomExtractor.Core;

public static class TmxEnemies {
    // ROM enemy type -> engine actor class, plus the sprite box used to place it (x is the sprite center, y its bottom).
    // Boss actors place the box with an explicit offset from the ROM position to its left and bottom edges instead.
    record Actor(string Name, int Width, int Height, int? Left = null, int Bottom = 0) {
        public int X(int romX) => romX + (Left ?? -Width / 2);
        public int Y(int romY) => romY + Bottom;
    }

    // The flying capsule (flying_capsule_routine_00) ignores its spawn X: it appears at screen X #$10 when the scroll reaches the trigger,
    // which is #$E0 left of the spawn X. Its object is placed at that origin, raised by RomEnemyYOffset like every ROM sprite position.
    const int CapsuleType = 3, CapsuleAppearOffset = -0xE0, CapsuleHeight = 14;

    static readonly Dictionary<int, Actor> Actors = new() {
        [CapsuleType] = new("Capsule", 24, CapsuleHeight, CapsuleAppearOffset, CapsuleHeight - RomEnemyYOffset),
        [5] = new("FootSoldier", 32, 48, null, 16),
        [6] = new("Sniper", 24, 40),
    };

    // sniper_routine_00 moves every rifle man down 4px, and a hiding one (attribute 1) 5px more. The boss screen's sniper (attribute 2)
    // is lowered the same 4px, but sniper_routine_01 then raises it 14px and moves it 1px right when it pops up. The engine
    // places it at that risen position, and the actor draws it lowered while it hides.
    const int SniperType = 6;
    const int HidingSniperAttribute = 1, BossSniperAttribute = 2;
    const int SniperDropY = 4, HidingSniperDropY = 5, BossSniperRiseX = 1, BossSniperRiseY = -14;

    static (int X, int Y) SniperOffset(int attribute) => attribute switch {
        HidingSniperAttribute => (0, SniperDropY + HidingSniperDropY),
        BossSniperAttribute => (BossSniperRiseX, SniperDropY + BossSniperRiseY),
        _ => (0, SniperDropY)
    };

    // The running man's collision box while crouching to shoot (soldier_routine_03 sets its collision code to #$1b, whose box is #$0b).
    const int SoldierType = 5, SoldierCrouchingCollisionCode = 0x0B;

    static string BoxValue(BossWall.Box box) => $"{box.Left},{box.Top},{box.Width},{box.Height}";

    static string SoldierProperties(int stageNumber, BossWall bossWall) =>
        $"<property name=\"SpriteSheet\" value=\"{SpriteSheets.SoldierFileName(stageNumber)}\"/><property name=\"Health\" value=\"{bossWall.Health(SoldierType)}\"/>" +
        $"<property name=\"HitBox\" value=\"{BoxValue(bossWall.HitBox(SoldierType))}\"/><property name=\"CrouchHitBox\" value=\"{BoxValue(bossWall.CollisionBox(SoldierCrouchingCollisionCode))}\"/>";

    // The data of the ROM's random running man generator (exe_soldier_generation), plus the properties every soldier it makes is built from.
    // Returns nothing for a stage without a generator (an initial timer of 0).
    public static string BuildSoldierGenerator(int stageNumber, EnemySpawns spawns, BossWall bossWall) {
        int timer = spawns.SoldierGenerationTimer(stageNumber);
        if (timer == 0) return "";

        string List(IEnumerable<byte> values) => string.Join(",", values);
        string props =
            $"<property name=\"Level\" value=\"{stageNumber}\"/><property name=\"Timer\" value=\"{timer}\"/>" +
            $"<property name=\"ScreenAttributes\" value=\"{List(spawns.SoldierScreenAttributes(stageNumber))}\"/>" +
            $"<property name=\"InitialAttributes\" value=\"{List(spawns.SoldierInitialAttributes())}\"/>" +
            $"<property name=\"InitialX\" value=\"{List(spawns.SoldierInitialX())}\"/>" +
            $"<property name=\"WeaponStrengths\" value=\"{List(spawns.WeaponStrengths())}\"/>" +
            SoldierProperties(stageNumber, bossWall) +
            $"<property name=\"Explosion\" value=\"{(bossWall.CloudyExplosion(SoldierType) ? "Cloud" : "Ring")}\"/><property name=\"EffectsSheet\" value=\"{SpriteSheets.EffectsFileName(stageNumber)}\"/>";
        return $" <objectgroup name=\"SoldierGenerator\">\n  <object id=\"1\" type=\"SoldierGenerator\" x=\"0\" y=\"0\" width=\"0\" height=\"0\"><properties>{props}</properties></object>\n </objectgroup>\n";
    }

    // The rotating gun is part of the background like the boss wall's turrets: the ROM redraws its super-tile, which is entry #$03
    // (closed), #$04 (opening), #$05-#$10 (aiming at each of the 12 directions, starting with left) and #$16 (destroyed, the rock
    // background) of the level's nametable update super-tiles (rotating_gun_routine_02, _03 and _06).
    const int RotatingGunType = 4;
    const int GunClosedTile = 3, GunOpeningTile = 4, GunFirstAimTile = 5, GunDestroyedTile = 0x16, AimDirections = 12;

    // The weapon box (pill box sensor) is background too: weapon_box_supertile_tbl draws entry #$00 (closed), #$01 (partially open)
    // and #$02 (open), and weapon_box_routine_04 draws the level's destroyed tile when it is shot.
    const int WeaponBoxClosedTile = 0, WeaponBoxPartiallyOpenTile = 1, WeaponBoxOpenTile = 2;

    // Capsules and weapon boxes carry the weapon they drop (the ROM's names), and the sprite strip the dropped item is drawn from.
    static string ItemProperties(int attribute, int stageNumber) =>
        $"<property name=\"ItemType\" value=\"{EnemySpawns.WeaponNames[attribute & 7]}\"/><property name=\"ItemSheet\" value=\"{SpriteSheets.ItemFileName(stageNumber)}\"/>";

    // The bridge routine loops over 4 sections (exploding_bridge_routine_04 stops at section #$04) and, when a section is gone,
    // draws entry #$19 of the level's nametable update super-tiles, which follow the #$3B regular super-tiles of level 1.
    const int BridgeSections = 4;
    const int Level1UpdateSuperTiles = 0x3B, BlankUpdateSuperTile = 0x19;

    static int BlankSuperTile(StageLayout.Stage stage) {
        int index = Level1UpdateSuperTiles + BlankUpdateSuperTile;
        if (!stage.Tiles[index].All(t => t == 0)) throw new InvalidDataException("Level 1's blank super-tile was not found where expected.");
        return index;
    }

    static string CollisionName(int code) {
        var cells = new byte[2, 2];
        cells[0, 0] = cells[0, 1] = (byte)(code & 3);
        cells[1, 0] = cells[1, 1] = (byte)((code >> 2) & 3);
        return StageLayout.BlockCollisionId(cells, 0, 0, out _) switch {
            0 => "Platform", 2 => "Water", 3 => "PlatformHalfdrop", 4 => "Impassable", _ => "None"
        };
    }

    // ROM enemy positions sit 16px below the center of the sprite or tile they belong to (the same 16px that makes the ROM's
    // sprite bottoms line up with the ground), so boss hit boxes and explosions are moved up by this much.
    const int RomEnemyYOffset = 16;

    static Actor BossActor(string name, BossWall.Box box) => new(name, box.Width, box.Height, box.Left, box.Top + box.Height - RomEnemyYOffset);

    // Returns the tileset XML to insert before the layers and the object group XML to append after them.
    // altTileOffset is added to the gid of a super-tile drawn past the alternate-graphics screen (0 when the stage has none).
    public static (string Tilesets, string Groups) Build(string outDir, int stageNumber, StageLayout.Stage stage, List<EnemySpawns.Spawn> spawns, int firstGid, BossWall bossWall, int altTileOffset) {
        // The Jungle boss wall's enemies are sized by their ROM hit boxes; the object's position is the hit box's bottom-left.
        var bossActors = new Dictionary<int, Actor> {
            [BossWall.BombTurretType] = BossActor("BossBombTurret", bossWall.HitBox(BossWall.BombTurretType)),
            [BossWall.PlatedDoorType] = BossActor("BossDoor", bossWall.HitBox(BossWall.PlatedDoorType)),
            [RotatingGunType] = BossActor("Turret", bossWall.HitBox(RotatingGunType)),
            [BossWall.WeaponBoxType] = BossActor("Panel", bossWall.HitBox(BossWall.WeaponBoxType)),
            [BossWall.RedTurretType] = BossActor("Cannon", bossWall.HitBox(BossWall.RedTurretType)),
        };

        var tilesets = new System.Text.StringBuilder();
        var gids = new Dictionary<string, int>();
        foreach (var actor in Actors.Values.Concat(bossActors.Values)) {
            string file = $"Placeholder_{actor.Name}.png";
            PngWriter.Save(Path.Combine(outDir, file), new Color[actor.Width * actor.Height], actor.Width, actor.Height, 1);
            gids[actor.Name] = firstGid;
            tilesets.AppendLine($" <tileset firstgid=\"{firstGid}\" name=\"{actor.Name}\" tilewidth=\"{actor.Width}\" tileheight=\"{actor.Height}\" tilecount=\"1\" columns=\"1\">");
            tilesets.AppendLine($"  <image source=\"{file}\" width=\"{actor.Width}\" height=\"{actor.Height}\"/>");
            tilesets.AppendLine(" </tileset>");
            firstGid++;
        }

        var waiting = new System.Text.StringBuilder();
        var background = new System.Text.StringBuilder();
        var unmapped = new System.Text.StringBuilder();
        int id = 1;
        int altFirstColumn = stage.AltGraphicsScreen * stage.Columns;
        int updateBase = bossWall.UpdateSuperTileBase(stage);
        int UpdateTileGid(int updateTile, int col) => updateBase + updateTile + 1 + (col >= altFirstColumn ? altTileOffset : 0);
        // The ROM redraws the super-tile containing (x - 12, y - 12); the jungle-background turret is drawn 8px to the left of its position.
        int SuperTile(int romPosition) => (romPosition - 12) / 32;

        string TurretProperties(EnemySpawns.Spawn s) {
            bool jungle = (s.Attribute & 1) != 0;
            int col = SuperTile(s.X - (jungle ? 8 : 0)), row = SuperTile(s.Y);
            string frames = string.Join(",", Enumerable.Range(0, 3).Select(f => UpdateTileGid(bossWall.TurretUpdateTile(f, jungle), col)));
            return $"<property name=\"Background\" value=\"{(jungle ? "Jungle" : "Wall")}\"/><property name=\"Column\" value=\"{col}\"/><property name=\"Row\" value=\"{row}\"/><property name=\"FrameGids\" value=\"{frames}\"/>";
        }

        // FrameGids are the closed and opening gun, the gun aiming in each of the ROM's directions (0 is right, going clockwise) and the destroyed gun.
        string RotatingGunProperties(EnemySpawns.Spawn s) {
            int col = SuperTile(s.X), row = SuperTile(s.Y);
            var tiles = new[] { GunClosedTile, GunOpeningTile }
                .Concat(Enumerable.Range(0, AimDirections).Select(d => GunFirstAimTile + (d + AimDirections / 2) % AimDirections))
                .Append(GunDestroyedTile);
            string frames = string.Join(",", tiles.Select(t => UpdateTileGid(t, col)));
            return $"<property name=\"Column\" value=\"{col}\"/><property name=\"Row\" value=\"{row}\"/><property name=\"FrameGids\" value=\"{frames}\"/>";
        }

        // FrameGids are the closed, partially open and open weapon box and the destroyed one.
        string WeaponBoxProperties(EnemySpawns.Spawn s) {
            int col = SuperTile(s.X), row = SuperTile(s.Y);
            var tiles = new[] { WeaponBoxClosedTile, WeaponBoxPartiallyOpenTile, WeaponBoxOpenTile, bossWall.WeaponBoxDestroyedTile(stageNumber, s.Attribute) };
            string frames = string.Join(",", tiles.Select(t => UpdateTileGid(t, col)));
            return $"<property name=\"Column\" value=\"{col}\"/><property name=\"Row\" value=\"{row}\"/><property name=\"FrameGids\" value=\"{frames}\"/>" +
                ItemProperties(s.Attribute, stageNumber);
        }

        // The red turret (the Cannon) rises out of the background and aims in 3 directions between left and up left. FrameGids are its
        // 4 emerging tiles (the last is aiming left, and the first is also the empty background it returns to or is destroyed into),
        // followed by the tiles aiming up left and up up left.
        string CannonProperties(EnemySpawns.Spawn s) {
            int col = SuperTile(s.X), row = SuperTile(s.Y);
            bool secondaryBackground = (s.Attribute & 1) != 0;
            var tiles = Enumerable.Range(0, 4).Select(f => bossWall.RedTurretEmergeTile(f, secondaryBackground))
                .Concat(new[] { bossWall.RedTurretAimTile(1), bossWall.RedTurretAimTile(2) });
            string frames = string.Join(",", tiles.Select(t => UpdateTileGid(t, col)));
            return $"<property name=\"Column\" value=\"{col}\"/><property name=\"Row\" value=\"{row}\"/><property name=\"FrameGids\" value=\"{frames}\"/>";
        }

        // Each piece is "column,row,gid,collision,explosionX,explosionY", in the order the ROM draws them.
        string TunnelProperties(EnemySpawns.Spawn s) {
            var pieces = bossWall.Tunnel().Select(p => {
                int x = s.X + p.OffsetX, y = s.Y + p.OffsetY, col = SuperTile(x);
                return $"{col},{SuperTile(y)},{UpdateTileGid(p.UpdateTile, col)},{CollisionName(p.Collision)},{x},{y - RomEnemyYOffset}";
            });
            return $"<property name=\"TunnelPieces\" value=\"{string.Join(";", pieces)}\"/>";
        }
        if (!stage.Indoor && !stage.Vertical) {
            foreach (var s in spawns) {
                string romName = EnemySpawns.TypeName(stageNumber, s.Type);
                string romProps = $"<property name=\"RomType\" value=\"{s.Type:X2}\"/><property name=\"RomName\" value=\"{romName}\"/><property name=\"RomAttribute\" value=\"{s.Attribute}\"/><property name=\"Explosion\" value=\"{(bossWall.CloudyExplosion(s.Type) ? "Cloud" : "Ring")}\"/><property name=\"EffectsSheet\" value=\"{SpriteSheets.EffectsFileName(stageNumber)}\"/>";
                if (Actors.TryGetValue(s.Type, out var actor)) {
                    string item = s.Type == CapsuleType
                        ? ItemProperties(s.Attribute, stageNumber) + $"<property name=\"Health\" value=\"{bossWall.Health(CapsuleType)}\"/><property name=\"HitBox\" value=\"{BoxValue(bossWall.HitBox(CapsuleType))}\"/>"
                        : "";
                    int objectX = actor.X(s.X), objectY = actor.Y(s.Y);
                    if (s.Type == SniperType) {
                        var (offsetX, offsetY) = SniperOffset(s.Attribute);
                        objectX += offsetX;
                        objectY += offsetY;
                        item = $"<property name=\"SpriteSheet\" value=\"{SpriteSheets.SniperFileName(stageNumber, s.Attribute == BossSniperAttribute)}\"/>";
                    }
                    if (s.Type == SoldierType) item = SoldierProperties(stageNumber, bossWall);
                    waiting.AppendLine($"  <object id=\"{id++}\" type=\"{actor.Name}\" gid=\"{gids[actor.Name]}\" x=\"{objectX}\" y=\"{objectY}\" width=\"{actor.Width}\" height=\"{actor.Height}\">");
                    waiting.AppendLine($"   <properties>{item}{romProps}</properties>");
                    waiting.AppendLine("  </object>");
                } else if ((stageNumber == 0 || s.Type == BossWall.WeaponBoxType) && bossActors.TryGetValue(s.Type, out var boss)) {
                    string bossProps = $"<property name=\"Health\" value=\"{bossWall.Health(s.Type)}\"/><property name=\"HitWidth\" value=\"{boss.Width}\"/><property name=\"HitHeight\" value=\"{boss.Height}\"/>" + s.Type switch {
                        BossWall.BombTurretType => TurretProperties(s),
                        RotatingGunType => RotatingGunProperties(s),
                        BossWall.WeaponBoxType => WeaponBoxProperties(s),
                        BossWall.RedTurretType => CannonProperties(s),
                        _ => TunnelProperties(s)
                    };
                    waiting.AppendLine($"  <object id=\"{id++}\" type=\"{boss.Name}\" gid=\"{gids[boss.Name]}\" x=\"{boss.X(s.X)}\" y=\"{boss.Y(s.Y)}\" width=\"{boss.Width}\" height=\"{boss.Height}\">");
                    waiting.AppendLine($"   <properties>{bossProps}{romProps}</properties>");
                    waiting.AppendLine("  </object>");
                } else if (s.Type == 0x12 && stageNumber == 0) {
                    // The ROM routine redraws the super-tile containing (x - 12, y - 12) and then moves 32px right for each section.
                    int bridgeX = (s.X - 12) / 32 * 32, bridgeY = (s.Y - 12) / 32 * 32;
                    string bridgeProps = $"<property name=\"BridgeSections\" value=\"{BridgeSections}\"/><property name=\"BlankGid\" value=\"{BlankSuperTile(stage) + 1}\"/>";
                    background.AppendLine($"  <object id=\"{id++}\" type=\"Bridge\" x=\"{bridgeX}\" y=\"{bridgeY}\" width=\"{BridgeSections * 32}\" height=\"32\"><properties>{bridgeProps}{romProps}</properties></object>");
                } else {
                    unmapped.AppendLine($"  <object id=\"{id++}\" name=\"{romName}\" type=\"{romName}\" x=\"{s.X}\" y=\"{s.Y}\" width=\"0\" height=\"0\"><properties>{romProps}<property name=\"Required\" value=\"{s.Required}\"/></properties></object>");
                }
            }
        }

        var groups = new System.Text.StringBuilder();
        groups.AppendLine($" <objectgroup name=\"BackgroundObjects\">\n{background} </objectgroup>");
        groups.AppendLine($" <objectgroup color=\"#aa55ff\" name=\"WaitingEnemies\">\n{waiting} </objectgroup>");
        groups.AppendLine(" <objectgroup name=\"ForegroundObjects\"/>");
        groups.AppendLine($" <objectgroup name=\"UnmappedEnemies\">\n{unmapped} </objectgroup>");
        return (tilesets.ToString(), groups.ToString());
    }
}
