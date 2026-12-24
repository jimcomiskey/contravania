using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using RomExtractor.Core;
using RunAndGun.Animations;
using RunAndGun.GameObjects;
using System;

namespace RunAndGun
{
    /// <summary>The player's bullets, drawn from the ROM-generated bullet strip (see RomExtractor.Core.SpriteSheets).</summary>
    static class RomPlayerBullets
    {
        // The ROM shows the hollow ring of a bullet that hit something for 6 frames.
        private const int HitRingMs = 100;

        // The spread bullet grows every 16 frames of its flight (player_s_bullet_routine_01).
        private const int SpreadGrowMs = 267;

        private static readonly Vector2 CellCenter = new Vector2(SpriteSheets.PlayerBulletCellSize / 2);

        private static Texture2D _sheet;

        public static Texture2D Load(ContentManager content)
        {
            if (_sheet != null && !_sheet.IsDisposed)
                return _sheet;
            if (!RomData.TryLoadSprite(content, SpriteSheets.PlayerBulletsFileName, out _sheet))
                throw new InvalidOperationException("The player's bullets need the ROM-generated " + SpriteSheets.PlayerBulletsFileName + ". Restart the game and select the ROM when asked.");
            return _sheet;
        }

        private static Texture2D _laserSheet;

        public static Texture2D LoadLaser(ContentManager content)
        {
            if (_laserSheet != null && !_laserSheet.IsDisposed)
                return _laserSheet;
            if (!RomData.TryLoadSprite(content, SpriteSheets.PlayerLaserFileName, out _laserSheet))
                throw new InvalidOperationException("The laser needs the ROM-generated " + SpriteSheets.PlayerLaserFileName + ". Restart the game and select the ROM when asked.");
            return _laserSheet;
        }

        // The ROM removes a bullet whose screen position leaves x 5..250 or y 5..231 (destroy_bullet_if_off_screen). The engine's Y is
        // 16 less than the ROM's (a standing player's bullet starts at y 79 here and 95 there), so the Y limits move up with it.
        private const int RomYOffset = 16;
        public static readonly Rectangle ActiveArea = new Rectangle(5, 5 - RomYOffset, 246, 227);

        // Speeds in 1/256 pixel per frame: straight, then diagonal (straight * sin 45 degrees, as the ROM's tables have it).
        private static readonly int[] NormalSpeed = { 0x300, 0x21F };
        private static readonly int[] RapidSpeed = { 0x400, 0x2D4 };
        private static readonly int[] FlameNormalSpeed = { 0x180, 0x10F };
        private static readonly int[] FlameRapidSpeed = { 0x200, 0x16A };

        // Which way each aim code (see RomPlayer.AimCode) sends a bullet.
        private static readonly Point[] AimDirection =
        {
            new Point(0, -1), new Point(1, -1), new Point(1, 0), new Point(1, 1), new Point(1, 0),
            new Point(-1, 0), new Point(-1, 1), new Point(-1, 0), new Point(-1, -1), new Point(0, -1),
            new Point(0, -1), new Point(0, 1),
        };

        // The spread gun aims on a circle of 32 steps (11.25 degrees each), step 0 being straight up and going clockwise.
        // These are the X speeds, in 1/256 pixel per frame, of steps 0 to 8; the ROM's table of the other steps mirrors them.
        private static readonly int[] SpreadNormalSpeed = { 0, 147, 291, 426, 543, 636, 708, 753, 765 };
        private static readonly int[] SpreadRapidSpeed = { 0, 171, 339, 497, 633, 742, 826, 878, 892 };

        // The circle step of each aim code (see RomPlayer.AimCode), and how far each bullet of a spread shot is turned from it.
        private static readonly int[] SpreadAimStep = { 0, 4, 8, 12, 8, 24, 20, 24, 28, 0, 0, 16 };
        private static readonly int[] SpreadFan = { 0, 1, -1, 2, -2 };

        /// <summary>How fast the ROM sends a standard or machine gun bullet in the direction of the aim code, in pixels per frame.</summary>
        public static Vector2 Velocity(bool rapid, int aim)
        {
            return Velocity(rapid ? RapidSpeed : NormalSpeed, aim);
        }

        /// <summary>How fast the ROM sends the center of a flame bullet in the direction of the aim code, in pixels per frame.</summary>
        public static Vector2 FlameVelocity(bool rapid, int aim)
        {
            return Velocity(rapid ? FlameRapidSpeed : FlameNormalSpeed, aim);
        }

        /// <summary>How fast the ROM sends a laser segment: the laser always flies at the rapid fire speed (bullet_velocity_ptr_tbl).</summary>
        public static Vector2 LaserVelocity(int aim)
        {
            return Velocity(RapidSpeed, aim);
        }

        private static Vector2 Velocity(int[] speed, int aim)
        {
            Point direction = AimDirection[aim];
            int magnitude = direction.X != 0 && direction.Y != 0 ? speed[1] : speed[0];
            return new Vector2(direction.X * magnitude, direction.Y * magnitude) / 256f;
        }

        /// <summary>How fast the ROM sends one of the five bullets of a spread shot, in pixels per frame.</summary>
        public static Vector2 SpreadVelocity(bool rapid, int aim, int bulletNumber)
        {
            int[] speed = rapid ? SpreadRapidSpeed : SpreadNormalSpeed;
            int step = SpreadAimStep[aim] + SpreadFan[bulletNumber];
            return new Vector2(SpreadSpeedX(speed, step), SpreadSpeedX(speed, step - 8)) / 256f;
        }

        // The ROM reads the Y speed from the same table as the X speed, a quarter of the circle earlier.
        private static int SpreadSpeedX(int[] speed, int step)
        {
            step &= 31;
            if (step <= 8)
                return speed[step];
            if (step <= 16)
                return speed[16 - step];
            if (step <= 24)
                return -speed[step - 16];
            return -speed[32 - step];
        }

        /// <summary>Sets up a bullet of the given gun, centered on its position; the hit size is the size of the sprite's pixels.</summary>
        public static void InitializeBullet(Projectile projectile, GunType gunType, Texture2D sheet, Vector2 position, Vector2 velocity, Stage stage, int hitSound, int aim = 0)
        {
            Animation image;
            int hitSize;
            switch (gunType)
            {
                case GunType.Laser:
                    image = new Animation();
                    image.InitializeSequence(sheet, position, new[] { aim }, 0, true, new Vector2(SpriteSheets.PlayerLaserCellSize / 2), stage);
                    hitSize = 5;
                    projectile.HiddenWhileDelayed = true;
                    break;
                case GunType.Spread:
                    image = new SpreadBulletAnimation();
                    image.InitializeSequence(sheet, position, new[] { SpriteSheets.SpreadBulletFrame, SpriteSheets.SpreadBulletFrame + 1, SpriteSheets.SpreadBulletFrame + 2 }, SpreadGrowMs, true, CellCenter, stage);
                    hitSize = 6;
                    break;
                case GunType.Flame:
                    image = new Animation();
                    image.InitializeSequence(sheet, position, new[] { SpriteSheets.FlameBulletFrame }, 0, true, CellCenter, stage);
                    hitSize = 5;
                    break;
                case GunType.MachineGun:
                    image = new Animation();
                    image.InitializeSequence(sheet, position, new[] { SpriteSheets.MachineGunBulletFrame }, 0, true, CellCenter, stage);
                    hitSize = 5;
                    break;
                default:
                    image = new Animation();
                    image.InitializeSequence(sheet, position, new[] { SpriteSheets.PlayerBulletFrame }, 0, true, CellCenter, stage);
                    hitSize = 3;
                    break;
            }
            projectile.Initialize(image, hitSound, position, velocity, stage);
            projectile.HitSize = new Point(hitSize, hitSize);
            projectile.ActiveArea = ActiveArea;
            projectile.DelayFrames = 1;
        }

        /// <summary>The ring a bullet leaves where it hit something, for AddExplosion (centered on its position).</summary>
        public static Animation HitRing(Vector2 position, Stage stage)
        {
            var ring = new Animation();
            ring.InitializeSequence(_sheet, position, new[] { SpriteSheets.BulletHitRingFrame }, HitRingMs, false, CellCenter, stage);
            return ring;
        }
    }
}
