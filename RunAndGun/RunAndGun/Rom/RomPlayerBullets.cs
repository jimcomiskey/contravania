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

        /// <summary>Sets up a bullet of the given gun, centered on its position; the hit size is the size of the sprite's pixels.</summary>
        public static void InitializeBullet(Projectile projectile, GunType gunType, Texture2D sheet, Vector2 position, int angle, Stage stage, int hitSound, float speed)
        {
            Animation image;
            int hitSize;
            switch (gunType)
            {
                case GunType.Spread:
                    image = new SpreadBulletAnimation();
                    image.InitializeSequence(sheet, position, new[] { SpriteSheets.SpreadBulletFrame, SpriteSheets.SpreadBulletFrame + 1, SpriteSheets.SpreadBulletFrame + 2 }, SpreadGrowMs, true, CellCenter, stage);
                    hitSize = 6;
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
            projectile.Initialize(image, hitSound, position, angle, stage, speed);
            projectile.HitSize = new Point(hitSize, hitSize);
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
