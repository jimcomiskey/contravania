using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using RunAndGun.Animations;
using RunAndGun.GameObjects;

namespace RunAndGun.Actors
{
    /// <summary>
    /// One of the two bomb turrets in the Jungle boss wall. The turret is part of the background: the ROM redraws its
    /// super-tile for each frame, so this actor only swaps the stage tile and lobs the bombs.
    /// Timings (in frames) and bomb physics come from the ROM's boss_bomb_turret routines.
    /// </summary>
    class BossBombTurret : Enemy
    {
        private const int FirstShotFrames = 32;
        private const int BetweenShotsFrames = 40;
        private const int OpenFrames = 8;

        private const float BombGravity = 0x14 / 256f;
        // The ROM's 208 in its enemy coordinates, which sit 16px below the engine's, is the ground surface at 192.
        private const float BombExplodeScreenY = 192f;
        // The bomb leaves up and to the left at 30 degrees; its speed is one of these multiples.
        private static readonly float[] BombSpeeds = { 0.75f, 1.25f, 1.62f, 1.87f };
        private static readonly Vector2 BombDirection = new Vector2(-0.863f, -0.5f);
        private static readonly Vector2 BombOffset = new Vector2(-8, 0);
        private static readonly Random Random = new Random();

        private readonly int _hitBoxWidth;
        private readonly int _hitBoxHeight;
        private readonly int _column;
        private readonly int _row;
        private readonly int[] _frameGids;
        private readonly Texture2D _effects;

        private int _framesUntilChange = FirstShotFrames;
        private bool _openNext;

        public BossBombTurret(ContentManager content, Vector2 position, Stage stage, string enemytype, IDictionary<string, string> properties)
            : base(content, position, stage, enemytype)
        {
            _health = int.Parse(properties["Health"]) * Projectile.DefaultDamage;
            _hitBoxWidth = int.Parse(properties["HitWidth"]);
            _hitBoxHeight = int.Parse(properties["HitHeight"]);
            _column = int.Parse(properties["Column"]);
            _row = int.Parse(properties["Row"]);
            _frameGids = properties["FrameGids"].Split(',').Select(int.Parse).ToArray();
            _effects = RomEffects.Load(content, properties);

            RomEffects.InitializeExplosion(ExplosionAnimation, _effects, properties["Explosion"] == "Cloud", position, CurrentStage);
            ExplosionSound = GameSounds.Explosion2;
            CollisionIsHazardous = false;
        }

        private Vector2 Center
        {
            get { return new Vector2(BoundingBox().Center.X, BoundingBox().Center.Y); }
        }

        public override Rectangle BoundingBox(Vector2 proposedPosition)
        {
            return new Rectangle((int)proposedPosition.X, (int)proposedPosition.Y, _hitBoxWidth, _hitBoxHeight);
        }

        public override void Move(CVGameTime gameTime)
        {
        }

        public override void ApplyPhysics(CVGameTime gameTime)
        {
        }

        protected override void UpdateAnimations(CVGameTime gameTime)
        {
            if (IsDead)
                return;

            _framesUntilChange--;
            if (_framesUntilChange > 0)
                return;

            // The turret opens for the frames before each bomb, then closes and fires.
            bool open = _openNext;
            CurrentStage.ReplaceTile(_column, _row, _frameGids[open ? 1 : 0]);
            _framesUntilChange = open ? OpenFrames : BetweenShotsFrames;
            _openNext = !_openNext;
            if (_openNext)
                FireBomb();
        }

        private void FireBomb()
        {
            Vector2 origin = Center + BombOffset;
            Vector2 velocity = BombDirection * BombSpeeds[Random.Next(BombSpeeds.Length)];

            var bomb = new Projectile();
            RomEffects.InitializeCannonball(bomb, new Animation(), _effects, origin, CurrentStage);
            bomb.Velocity = velocity;
            bomb.Gravity = BombGravity;
            bomb.ExplodeScreenY = BombExplodeScreenY;
            bomb.Exploded = BurstBomb;
            CurrentStage.EnemyProjectiles.Add(bomb);
        }

        private void BurstBomb(Projectile bomb)
        {
            CurrentStage.AddExplosion(bomb.WorldPosition, RomEffects.CannonballBurst(_effects, bomb.WorldPosition, CurrentStage), GameSounds.None);
        }

        public override void Die(CVGameTime gameTime)
        {
            if (IsDead)
                return;

            IsDead = true;
            Active = false;
            CurrentStage.ReplaceTile(_column, _row, _frameGids[2]);
            Vector2 center = Center;
            CurrentStage.AddExplosion(center - new Vector2(16, 16), ExplosionAnimation.CreateCopy(), ExplosionSound);
        }
    }
}
