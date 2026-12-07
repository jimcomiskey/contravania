// Static decoder for the Jungle boss wall: the bomb turrets and the plated door are enemies (types $10 and $11) that
// redraw super-tiles of the background, and the door turns into a tunnel when it is destroyed.
//
// Enemy properties (width, score + collision box code, HP, ...) are 4 bytes per enemy type; level 1's table is
// found through the pointer table at $EE8D in the fixed bank. Collision box codes are looked up in the
// bullet collision box table, whose boxes are relative to the enemy position (top, left, height, width).
// The boss routines in bank 0 keep the turret super-tile table and the tunnel tables (offsets, super-tiles, collision).
namespace RomExtractor.Core;

public class BossWall {
    public const int BombTurretType = 0x10, PlatedDoorType = 0x11;
    // The turret and tunnel super-tiles are entries of level 1's nametable update super-tiles, which follow its regular ones.
    public const int UpdateSuperTileBase = 0x3B;

    const int FixedBank = 7;
    const int EnemyPropPointers = 0xEE8D, CollisionBoxPointers = 0xE4E8, BulletBoxTable = 4;
    const int TurretSupertiles = 0x8BB9, TunnelOffsets = 0x8C31, TunnelSupertiles = 0x8C42, TunnelCollision = 0x8C4A;
    const int TunnelPieceCount = 8;

    // Offsets are from the enemy position.
    public record Box(int Top, int Left, int Height, int Width);

    // OffsetX/OffsetY locate the piece relative to the door; Collision is the ROM's 4-bit collision code
    // (bits 0-1 the top half, bits 2-3 the bottom half of the super-tile).
    public record TunnelPiece(int UpdateTile, int Collision, int OffsetX, int OffsetY);

    readonly byte[] prg;

    public BossWall(byte[] prgRom) {
        prg = prgRom;
    }

    byte Read(int bank, int addr) => prg[bank * 0x4000 + (addr & 0x3FFF)];
    int ReadWord(int bank, int addr) => Read(bank, addr) | (Read(bank, addr + 1) << 8);

    int PropertyAddress(int type) => ReadWord(FixedBank, EnemyPropPointers) + type * 4;

    public int Health(int type) => Read(FixedBank, PropertyAddress(type) + 2);

    public Box HitBox(int type) {
        int code = Read(FixedBank, PropertyAddress(type) + 1) & 0x0F;
        int box = ReadWord(FixedBank, CollisionBoxPointers + BulletBoxTable * 2) + code * 4;
        return new Box((sbyte)Read(FixedBank, box), (sbyte)Read(FixedBank, box + 1), Read(FixedBank, box + 2), Read(FixedBank, box + 3));
    }

    // Frame 0 is the intact turret, 1 the turret firing and 2 the destroyed turret; the jungle background has its own tiles.
    public int TurretUpdateTile(int frame, bool jungleBackground) => Read(0, TurretSupertiles + frame * 2 + (jungleBackground ? 1 : 0));

    // The tunnel is drawn one piece at a time; each piece is placed by moving the previous piece's position by an offset.
    public List<TunnelPiece> Tunnel() {
        var pieces = new List<TunnelPiece>();
        int x = 0, y = 0;
        for (int i = 0; i < TunnelPieceCount; i++) {
            y += (sbyte)Read(0, TunnelOffsets + i * 2);
            x += (sbyte)Read(0, TunnelOffsets + i * 2 + 1);
            pieces.Add(new TunnelPiece(Read(0, TunnelSupertiles + i), Read(0, TunnelCollision + i), x, y));
        }
        return pieces;
    }
}
