// Decodes sprite definitions from the ROM's sprite tables and renders them with the sprite pattern tables.
//
// Sprite codes $01-$7F index a table of 2-byte pointers at $B030 in bank 1 and codes $80+ the table that follows it.
// A sprite starts with its tile count, then one 4-byte entry per tile: Y offset, pattern tile, attributes, X offset
// (offsets are signed, relative to the enemy's position). An entry starting with $80 is a jump: its pointer holds the
// remaining tiles, which lets sprites share their lower body. The PPU is in 8x16 sprite mode, so a tile is the
// pair of 8x8 patterns starting at an even index, and the odd bit selects the pattern table.
namespace RomExtractor.Core;

public class SpriteSheets {
    public record Tile(int Y, int Index, int Attribute, int X);

    // Frames are drawn in cells whose center is the sprite's origin, so that mirroring a frame is mirroring its cell.
    // The cell is big enough for the tallest and widest rifle man frames.
    public const int CellWidth = 32, CellHeight = 48, OriginX = 16, OriginY = 32;

    // The rifle man frames in the order of the ROM's sniper_sprite_00 (regular and hiding rifle men) and sniper_sprite_01
    // (the one on the Jungle boss wall): peeking, crouching, rising, aiming straight, aiming up, aiming down and standing.
    public static readonly int[] SniperCodes = { 0x44, 0x45, 0x46, 0x43, 0x42, 0x41, 0x29 };
    public static readonly int[] BossSniperCodes = { 0x44, 0x45, 0x46, 0x2C, 0x42, 0x2D, 0x29 };

    // The running man frames in the order of the ROM's soldier_sprite_codes: six running frames, shooting standing, shooting
    // crouched, a water splash, a puddle, jumping and shot.
    public static readonly int[] SoldierCodes = { 0x3B, 0x3C, 0x3D, 0x3F, 0x3C, 0x3E, 0x40, 0x26, 0x73, 0x18, 0x28, 0x27 };

    // The item strip: the weapon items in the order of the ROM's weapons (rapid, machine, flame, spread, laser, barrier), the
    // falcon in each of the four sprite palettes it flashes through, and the flying capsule. Weapon items draw with sprite
    // palette 1 instead of the palettes of their tiles.
    public static readonly int[] ItemCodes = { 0x33, 0x34, 0x31, 0x2F, 0x32, 0x30, 0x4E, 0x4E, 0x4E, 0x4E, 0x4D };
    public static readonly int[] ItemPalettes = { 1, 1, 1, 1, 1, 1, 0, 1, 2, 3, -1 };
    public const int FalconFrame = 6, FalconPalettes = 4, CapsuleFrame = 10;

    // The effects strip, in cells of EffectCellSize whose center is the effect's origin: the ring explosion (the ROM's explosion
    // type 0), the cloudy explosion (type 1; its last three frames are the cannonball burst), the regular enemy bullet and the
    // large cannonball. Explosions draw with sprite palette 2. The bullets are small sprites, whose own palette (2) is merged
    // with the one of the ROM's bullet_palette_tbl (1 for the regular bullet, which is the red one, palette 2, on Snow Field).
    public const int EffectCellSize = 32, RingFrame = 0, RingFrames = 3, CloudFrame = 3, CloudFrames = 4, BulletFrame = 7, CannonballFrame = 8;
    const int SnowFieldStage = 4;

    static int[] EffectCodes(int stage) => new[] { 0x38, 0x39, 0x3A, 0x37, 0x35, 0x36, 0x37, stage == SnowFieldStage ? 0x07 : 0x1E, 0x21 };

    static int[] EffectPalettes(int stage) => new[] { 2, 2, 2, 2, 2, 2, 2, stage == SnowFieldStage ? 2 : 2 | 1, 2 };

    // The strips use the sprite palettes of the stage they are exported for.
    public static string EffectsFileName(int stage) => $"Sprite_Effects_{StageData.Names[stage]}.png";

    public static string SniperFileName(int stage, bool boss) => $"Sprite_{(boss ? "BossSniper" : "Sniper")}_{StageData.Names[stage]}.png";

    public static string SoldierFileName(int stage) => $"Sprite_Soldier_{StageData.Names[stage]}.png";

    public static string ItemFileName(int stage) => $"Sprite_Items_{StageData.Names[stage]}.png";

    // The lives medal is the 8x16 sprite tile $0A of the stage graphics, and the cursor is the ROM's sprite $AA, two 8x16 tiles
    // from the intro graphics (graphics script 1). The intro's palettes (transition_screen_palettes, in bank 6) follow a 2-byte header.
    public const string MedalsFileName = "Sprite_Medals.png", CursorFileName = "Sprite_Cursor.png";
    public const int MedalWidth = 8, MedalHeight = 16, CursorSize = 16;
    const int MedalTile = 0x0A, CursorSprite = 0xAA, IntroGraphicsEntry = 1, IntroBank = 6, IntroPalettes = 0xB335;

    // The player is drawn from one sprite code per frame, $02-$1D followed by the water splash $73. Player 1 draws each tile with its own
    // sprite palette (blue legs, red torso) and player 2 forces palette 1 (all red), which are the same on every stage. The ROM turns the curled jump and hit frames
    // ($08-$0B) upside down by flipping both ways, which mirrors a frame about its origin, so those four follow as extra frames.
    // The strip repeats all of those frames with the torso one pixel lower, which is how the ROM shows the recoil of a shot and the
    // bobbing in water (the tiles the legs share between frames stay put).
    public const int PlayerFirstCode = 0x02, PlayerLastCode = 0x1D, PlayerSplashCode = 0x73;
    public const int PlayerRotatedFirstCode = 0x08, PlayerRotatedLastCode = 0x0B;
    const int PlayerCodes = PlayerLastCode - PlayerFirstCode + 2, PlayerRotatedCodes = PlayerRotatedLastCode - PlayerRotatedFirstCode + 1;
    public const int PlayerFramesPerPose = PlayerCodes + PlayerRotatedCodes, PlayerFrames = PlayerFramesPerPose * 2;
    public const int PlayerCellWidth = 48, PlayerCellHeight = 48, PlayerOriginX = 24, PlayerOriginY = 32;

    public static string PlayerFileName(int player) => $"Sprite_Player{player + 1}.png";

    // The player's bullets, in cells of PlayerBulletCellSize whose center is the bullet's position: the regular bullet (the ROM's
    // sprite $1E), the machine gun bullet ($1F, which is also the smallest spread bullet), the two larger spread bullets ($20 and $21,
    // which the spread bullet grows into as it travels), the hollow ring a bullet turns into when it hits something ($47) and the
    // flame gun's bullet ($22).
    public static readonly int[] PlayerBulletCodes = { 0x1E, 0x1F, 0x20, 0x21, 0x47, 0x22 };
    public const int PlayerBulletCellSize = 16, PlayerBulletFrame = 0, MachineGunBulletFrame = 1, SpreadBulletFrame = 1, SpreadBulletFrames = 3, BulletHitRingFrame = 4, FlameBulletFrame = 5;
    public const string PlayerBulletsFileName = "Sprite_PlayerBullets.png";

    // The laser's segments, one cell of PlayerLaserCellSize per aim code (see RomPlayer.AimCode) whose center is the segment's position.
    // l_bullet_sprite_code_tbl picks the sprite ($23 vertical, $24 flat, $25 angled) and the flips the ROM gives it for each aim code.
    // The flat sprite is two tiles wide and the ROM flips the whole sprite about its position, so a flat segment aimed left is drawn
    // 8 pixels to the right of one aimed right.
    public static readonly (int Code, int Flip)[] PlayerLaserSprites =
    {
        (0x23, 0), (0x25, VerticalFlip), (0x24, 0), (0x25, 0), (0x24, 0), (0x24, HorizontalFlip),
        (0x25, HorizontalFlip), (0x24, HorizontalFlip), (0x25, HorizontalFlip | VerticalFlip), (0x23, 0), (0x23, VerticalFlip), (0x23, VerticalFlip),
    };
    public const int PlayerLaserCellSize = 32;
    public const string PlayerLaserFileName = "Sprite_PlayerLaser.png";

    // The cell of a sprite code in the player strip: rotated is the upside down version of $08-$0B and lowered is the one with the
    // torso a pixel down.
    public static int PlayerFrame(int code, bool rotated = false, bool lowered = false) {
        if (rotated && (code < PlayerRotatedFirstCode || code > PlayerRotatedLastCode))
            throw new ArgumentException($"Sprite {code:X2} has no rotated frame.", nameof(code));
        int frame = rotated ? PlayerCodes + code - PlayerRotatedFirstCode : code == PlayerSplashCode ? PlayerCodes - 1 : code - PlayerFirstCode;
        return frame + (lowered ? PlayerFramesPerPose : 0);
    }

    const int SpriteBank = 1, SpriteBankAddress = 0x8000, SpriteTable = 0xB030, SpriteTable1Offset = 0x7F * 2;
    const int HorizontalFlip = 0x40, VerticalFlip = 0x80;

    readonly byte[] prg;

    public SpriteSheets(byte[] prgRom) {
        prg = prgRom;
    }

    byte Read(int address) => prg[SpriteBank * 0x4000 + address - SpriteBankAddress];

    public List<Tile> Decode(int code) => Decode(code, out _);

    // sharedFrom is the index of the first tile that comes from a jump, which sprites share with each other (the lower body).
    public List<Tile> Decode(int code, out int sharedFrom) {
        sharedFrom = int.MaxValue;
        int pointer = SpriteTable + (code < 0x80 ? (code - 1) * 2 : SpriteTable1Offset + (code - 0x80) * 2);
        int address = Read(pointer) | (Read(pointer + 1) << 8);
        int count = Read(address++);
        if (count == 0) throw new InvalidDataException($"Sprite {code:X2} is not a regular sprite.");

        // A "small" sprite is one tile that the ROM draws 8px up and 4px left of the sprite's position.
        if (count == 0xFE) return new List<Tile> { new Tile(-8, Read(address), Read(address + 1), -4) };

        var tiles = new List<Tile>();
        for (int i = 0; i < count; i++) {
            if (Read(address) == 0x80) {
                address = Read(address + 1) | (Read(address + 2) << 8);
                sharedFrom = Math.Min(sharedFrom, i);
            }
            tiles.Add(new Tile((sbyte)Read(address), Read(address + 1), Read(address + 2), (sbyte)Read(address + 3)));
            address += 4;
        }
        return tiles;
    }

    // Renders the sprites side by side, each in a cell, facing the way the ROM's sprite definitions draw them.
    // Palettes are the 8 (4 background, then 4 sprite) of the stage the pattern tables belong to.
    // paletteOverrides gives a sprite palette for sprites the ROM draws with one (-1 for the palettes of the tiles).
    public Color[] RenderStrip(int[] codes, byte[] chr, byte[][] palettes, out int width, out int height, int[] paletteOverrides = null,
        int cellWidth = CellWidth, int cellHeight = CellHeight, int originX = OriginX, int originY = OriginY) =>
        RenderSprites(codes.Select(Decode).ToArray(), chr, palettes, out width, out height, paletteOverrides, cellWidth, cellHeight, originX, originY);

    // Renders sprites given as tiles, for the ones the ROM draws without a sprite definition.
    public static Color[] RenderSprites(List<Tile>[] sprites, byte[] chr, byte[][] palettes, out int width, out int height, int[] paletteOverrides,
        int cellWidth, int cellHeight, int originX, int originY) {
        width = cellWidth * sprites.Length;
        height = cellHeight;
        var pixels = new Color[width * height];
        var drawn = new bool[pixels.Length];

        for (int s = 0; s < sprites.Length; s++) {
            // The NES draws earlier tiles in front of later ones.
            foreach (var tile in sprites[s]) {
                int paletteOverride = paletteOverrides?[s] ?? -1;
                var palette = palettes[4 + (paletteOverride >= 0 ? paletteOverride : tile.Attribute & 3)];
                int pattern = (tile.Index & 1) * 0x1000 + (tile.Index & 0xFE) * 16;
                for (int row = 0; row < 16; row++) {
                    int source = pattern + (row < 8 ? row : row + 8);
                    int y = originY + tile.Y + ((tile.Attribute & VerticalFlip) != 0 ? 15 - row : row);
                    for (int col = 0; col < 8; col++) {
                        int value = ((chr[source] >> (7 - col)) & 1) | (((chr[source + 8] >> (7 - col)) & 1) << 1);
                        int x = s * cellWidth + originX + tile.X + ((tile.Attribute & HorizontalFlip) != 0 ? 7 - col : col);
                        if (value == 0 || y < 0 || y >= height || x < s * cellWidth || x >= (s + 1) * cellWidth || drawn[y * width + x]) continue;
                        pixels[y * width + x] = NesColors.Get(palette[value]);
                        drawn[y * width + x] = true;
                    }
                }
            }
        }
        return pixels;
    }

    // Writes the sprites the game draws on every stage into outDir: the lives medals of the HUD (player 1's blue one and player 2's
    // red one, from the player sprite palettes of Jungle, which the other stages share) and the player select cursor, a yellow
    // falcon that the intro draws with the intro's sprite palette 1.
    public static void ExportHud(byte[] prgRom, string outDir) {
        var stageData = new StageData(prgRom);
        var (stageChr, _) = stageData.BuildChr(0, new GraphicsScripts(prgRom));
        var medal = new List<Tile> { new Tile(0, MedalTile, 0, 0) };
        var medals = RenderSprites(new[] { medal, medal }, stageChr, stageData.GetPalettes(0), out int medalWidth, out int medalHeight,
            new[] { 0, 1 }, MedalWidth, MedalHeight, 0, 0);
        PngWriter.Save(Path.Combine(outDir, MedalsFileName), medals, medalWidth, medalHeight, 1);

        var introChr = new byte[0x2000];
        foreach (var block in new GraphicsScripts(prgRom).Decode(IntroGraphicsEntry))
            for (int i = 0; i < block.Data.Length && block.PpuAddress + i < introChr.Length; i++) introChr[block.PpuAddress + i] = block.Data[i];
        var introPalettes = new byte[8][];
        for (int p = 0; p < 8; p++) {
            int address = IntroPalettes + p * 4;
            introPalettes[p] = new byte[] { 0x0F, prgRom[IntroBank * 0x4000 + address + 1 - 0x8000], prgRom[IntroBank * 0x4000 + address + 2 - 0x8000], prgRom[IntroBank * 0x4000 + address + 3 - 0x8000] };
        }
        var cursor = new SpriteSheets(prgRom).RenderStrip(new[] { CursorSprite }, introChr, introPalettes, out int cursorWidth, out int cursorHeight, null,
            CursorSize, CursorSize, CursorSize / 2, CursorSize / 2);
        PngWriter.Save(Path.Combine(outDir, CursorFileName), cursor, cursorWidth, cursorHeight, 1);
    }

    // Writes the player sprite strips, one per player palette, into outDir.
    public static void ExportPlayer(byte[] prgRom, string outDir) {
        var stageData = new StageData(prgRom);
        var (chr, _) = stageData.BuildChr(0, new GraphicsScripts(prgRom));
        var palettes = stageData.GetPalettes(0);
        var sheets = new SpriteSheets(prgRom);
        var frames = new List<Tile>[PlayerFrames];
        var codes = Enumerable.Range(PlayerFirstCode, PlayerLastCode - PlayerFirstCode + 1).Append(PlayerSplashCode);
        foreach (int code in codes) {
            var tiles = sheets.Decode(code, out int sharedFrom);
            bool rotates = code >= PlayerRotatedFirstCode && code <= PlayerRotatedLastCode;
            foreach (bool lowered in new[] { false, true }) {
                // The ROM lowers the torso first and then flips the whole sprite.
                var shifted = tiles.Select((tile, i) => lowered && i < sharedFrom ? tile with { Y = tile.Y + 1 } : tile).ToList();
                frames[PlayerFrame(code, false, lowered)] = shifted;
                if (rotates)
                    frames[PlayerFrame(code, true, lowered)] = shifted.Select(tile => new Tile(-16 - tile.Y, tile.Index, tile.Attribute ^ (HorizontalFlip | VerticalFlip), -8 - tile.X)).ToList();
            }
        }
        for (int player = 0; player < 2; player++) {
            // Player 2's sprite attribute forces palette 1 on every tile; player 1's leaves each tile its own palette (the red parts are
            // the torso, gun and headband).
            var overrides = frames.Select(_ => player == 0 ? -1 : player).ToArray();
            var pixels = RenderSprites(frames, chr, palettes, out int width, out int height, overrides,
                PlayerCellWidth, PlayerCellHeight, PlayerOriginX, PlayerOriginY);
            PngWriter.Save(Path.Combine(outDir, PlayerFileName(player)), pixels, width, height, 1);
        }

        var bullets = sheets.RenderStrip(PlayerBulletCodes, chr, palettes, out int bulletWidth, out int bulletHeight, null,
            PlayerBulletCellSize, PlayerBulletCellSize, PlayerBulletCellSize / 2, PlayerBulletCellSize / 2);
        PngWriter.Save(Path.Combine(outDir, PlayerBulletsFileName), bullets, bulletWidth, bulletHeight, 1);

        var laser = PlayerLaserSprites.Select(sprite => FlipSprite(sheets.Decode(sprite.Code), sprite.Flip)).ToArray();
        var laserPixels = RenderSprites(laser, chr, palettes, out int laserWidth, out int laserHeight, null,
            PlayerLaserCellSize, PlayerLaserCellSize, PlayerLaserCellSize / 2, PlayerLaserCellSize / 2);
        PngWriter.Save(Path.Combine(outDir, PlayerLaserFileName), laserPixels, laserWidth, laserHeight, 1);
    }

    // The ROM's draw routine flips a sprite of several tiles about its position (and each tile with it), but a "small" sprite, which
    // is a single tile drawn around its position, only has its tile flipped.
    static List<Tile> FlipSprite(List<Tile> tiles, int flip) {
        if (tiles.Count == 1)
            return tiles.Select(tile => tile with { Attribute = tile.Attribute ^ flip }).ToList();
        return tiles.Select(tile => new Tile(
            (flip & VerticalFlip) != 0 ? -16 - tile.Y : tile.Y, tile.Index, tile.Attribute ^ flip,
            (flip & HorizontalFlip) != 0 ? -8 - tile.X : tile.X)).ToList();
    }

    // Writes the sprite strips the game uses on a stage into outDir.
    public static void Export(byte[] prgRom, string outDir, int stage) {
        var stageData = new StageData(prgRom);
        var (chr, _) = stageData.BuildChr(stage, new GraphicsScripts(prgRom));
        var palettes = stageData.GetPalettes(stage);
        var sheets = new SpriteSheets(prgRom);
        foreach (bool boss in new[] { false, true }) {
            var pixels = sheets.RenderStrip(boss ? BossSniperCodes : SniperCodes, chr, palettes, out int width, out int height);
            PngWriter.Save(Path.Combine(outDir, SniperFileName(stage, boss)), pixels, width, height, 1);
        }

        var soldier = sheets.RenderStrip(SoldierCodes, chr, palettes, out int soldierWidth, out int soldierHeight);
        PngWriter.Save(Path.Combine(outDir, SoldierFileName(stage)), soldier, soldierWidth, soldierHeight, 1);

        var items = sheets.RenderStrip(ItemCodes, chr, palettes, out int itemWidth, out int itemHeight, ItemPalettes);
        PngWriter.Save(Path.Combine(outDir, ItemFileName(stage)), items, itemWidth, itemHeight, 1);

        var effects = sheets.RenderStrip(EffectCodes(stage), chr, palettes, out int effectWidth, out int effectHeight, EffectPalettes(stage),
            EffectCellSize, EffectCellSize, EffectCellSize / 2, EffectCellSize / 2);
        PngWriter.Save(Path.Combine(outDir, EffectsFileName(stage)), effects, effectWidth, effectHeight, 1);
    }
}
