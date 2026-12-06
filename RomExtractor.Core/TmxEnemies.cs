// Builds the Tiled object groups (and the single-tile placeholder tilesets they reference) from the ROM's spawn data.
// Only enemy types that Contravania has an actor for go into WaitingEnemies; everything else is exported
// in UnmappedEnemies so no ROM data is lost.
namespace RomExtractor.Core;

public static class TmxEnemies {
    // ROM enemy type -> engine actor class, plus the sprite box used to place it (x is the sprite center, y its bottom).
    record Actor(string Name, int Width, int Height);

    static readonly Dictionary<int, Actor> Actors = new() {
        [2] = new("Panel", 32, 32),
        [3] = new("Capsule", 24, 14),
        [4] = new("Turret", 32, 32),
        [5] = new("FootSoldier", 32, 48),
        [6] = new("Sniper", 24, 40),
        [7] = new("Cannon", 32, 32),
    };

    // Contravania only has artwork for three weapon pickups, so the other ROM weapons map to the closest one.
    // The real ROM weapon is kept in the RomWeapon property.
    static string ItemType(int attribute) => (attribute & 7) switch {
        0 => "RapidGun", 1 => "MachineGun", _ => "SpreadGun"
    };

    // Returns the tileset XML to insert before the layers and the object group XML to append after them.
    public static (string Tilesets, string Groups) Build(string outDir, int stageNumber, StageLayout.Stage stage, List<EnemySpawns.Spawn> spawns, int firstGid) {
        var tilesets = new System.Text.StringBuilder();
        var gids = new Dictionary<string, int>();
        foreach (var actor in Actors.Values) {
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
        if (!stage.Indoor && !stage.Vertical) {
            foreach (var s in spawns) {
                string romName = EnemySpawns.TypeName(stageNumber, s.Type);
                string romProps = $"<property name=\"RomType\" value=\"{s.Type:X2}\"/><property name=\"RomName\" value=\"{romName}\"/><property name=\"RomAttribute\" value=\"{s.Attribute}\"/>";
                if (Actors.TryGetValue(s.Type, out var actor)) {
                    string item = s.Type is 2 or 3 ? $"<property name=\"ItemType\" value=\"{ItemType(s.Attribute)}\"/><property name=\"RomWeapon\" value=\"{EnemySpawns.WeaponNames[s.Attribute & 7]}\"/>" : "";
                    waiting.AppendLine($"  <object id=\"{id++}\" type=\"{actor.Name}\" gid=\"{gids[actor.Name]}\" x=\"{s.X - actor.Width / 2}\" y=\"{s.Y}\" width=\"{actor.Width}\" height=\"{actor.Height}\">");
                    waiting.AppendLine($"   <properties>{item}{romProps}</properties>");
                    waiting.AppendLine("  </object>");
                } else if (s.Type == 0x12 && stageNumber == 0) {
                    // the exploding bridge's spawn point is 48px right of the bridge's left edge
                    background.AppendLine($"  <object id=\"{id++}\" type=\"Bridge\" x=\"{s.X - 48}\" y=\"{s.Y - 32}\" width=\"128\" height=\"32\"><properties>{romProps}</properties></object>");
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
