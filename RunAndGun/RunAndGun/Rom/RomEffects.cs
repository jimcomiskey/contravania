using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using RomExtractor.Core;
using RunAndGun.Animations;
using RunAndGun.GameObjects;
using System;
using System.Collections.Generic;

namespace RunAndGun
{
    /// <summary>
    /// The explosions and enemy bullets, drawn from the ROM-generated effects sheet (see RomExtractor.Core.SpriteSheets).
    /// Objects of the generated maps name their sheet in the EffectsSheet property, and the kind of explosion in Explosion.
    /// </summary>
    static class RomEffects
    {
        // The ROM shows each explosion sprite for 10 frames, and each sprite of the cannonball burst for 8.
        private const int ExplosionFrameMs = 150;
        private const int BurstFrameMs = 120;

        // The ROM's bullet collision boxes (bullet types 0 and 1): 8x8 for a regular bullet and 12x12 for a cannonball.
        private const int BulletSize = 8, CannonballSize = 12;

        private static readonly int[] RingCells = { SpriteSheets.RingFrame, SpriteSheets.RingFrame + 1, SpriteSheets.RingFrame + 2 };
        private static readonly int[] CloudCells = { SpriteSheets.CloudFrame, SpriteSheets.CloudFrame + 1, SpriteSheets.CloudFrame + 2, SpriteSheets.CloudFrame + 3 };
        private static readonly int[] BurstCells = { SpriteSheets.CloudFrame, SpriteSheets.CloudFrame + 2, SpriteSheets.CloudFrame + 3 };

        private static readonly Vector2 CellCenter = new Vector2(SpriteSheets.EffectCellSize / 2);

        private static readonly Dictionary<string, Texture2D> Sheets = new Dictionary<string, Texture2D>();

        /// <summary>The effects sheet of an object of the generated maps.</summary>
        public static Texture2D Load(ContentManager content, IDictionary<string, string> properties)
        {
            string fileName = properties["EffectsSheet"];
            if (Sheets.TryGetValue(fileName, out Texture2D sheet) && !sheet.IsDisposed)
                return sheet;
            if (!RomData.TryLoadSprite(content, fileName, out sheet))
                throw new InvalidOperationException("The explosions and bullets need the ROM-generated " + fileName);
            Sheets[fileName] = sheet;
            return sheet;
        }

        /// <summary>Sets up an enemy's explosion; its position is the top left of the explosion, which is 32x32.</summary>
        public static void InitializeExplosion(Animation explosion, ContentManager content, IDictionary<string, string> properties, Vector2 position, Stage stage)
        {
            InitializeExplosion(explosion, Load(content, properties), properties["Explosion"] == "Cloud", position, stage);
        }

        public static void InitializeExplosion(Animation explosion, Texture2D sheet, bool cloud, Vector2 position, Stage stage)
        {
            explosion.InitializeSequence(sheet, position, cloud ? CloudCells : RingCells, ExplosionFrameMs, false, Vector2.Zero, stage);
        }

        /// <summary>A regular enemy bullet, centered on its position.</summary>
        public static void InitializeBullet(Projectile projectile, Animation image, Texture2D sheet, Vector2 position, int angle, Stage stage, float speed)
        {
            image.InitializeSequence(sheet, position, new[] { SpriteSheets.BulletFrame }, 0, true, CellCenter, stage);
            projectile.Initialize(image, GameSounds.None, position, angle, stage, speed);
            projectile.HitSize = new Point(BulletSize, BulletSize);
        }

        /// <summary>A cannonball, centered on its position.</summary>
        public static void InitializeCannonball(Projectile projectile, Animation image, Texture2D sheet, Vector2 position, Stage stage)
        {
            image.InitializeSequence(sheet, position, new[] { SpriteSheets.CannonballFrame }, 0, true, CellCenter, stage);
            projectile.Initialize(image, GameSounds.None, position, 0, stage, 0f);
            projectile.HitSize = new Point(CannonballSize, CannonballSize);
            projectile.RomCollisionCode = RomPlayerBoxes.Cannonball;
        }

        /// <summary>The burst of a cannonball that hits the ground, centered on its position.</summary>
        public static Animation CannonballBurst(Texture2D sheet, Vector2 position, Stage stage)
        {
            var burst = new Animation();
            burst.InitializeSequence(sheet, position, BurstCells, BurstFrameMs, false, CellCenter, stage);
            return burst;
        }
    }
}
