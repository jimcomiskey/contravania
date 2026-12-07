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
    /// The plated door in the Jungle boss wall, the target that ends the stage. Like the turrets it is part of the
    /// background: while it lives it is invisible, and when it is destroyed the ROM draws the tunnel to the next
    /// level one super-tile at a time, each with an explosion (see the boss_wall_plated_door routines).
    /// </summary>
    class BossDoor : Enemy
    {
        private const int FramesBeforeTunnel = 30;
        private const int FramesBetweenPieces = 8;
        private const int FramesAfterTunnel = 48;
        // How far the player's feet are above the top of the opening's floor when he runs into the tunnel; see Player.BeginBossExit.
        private const float OpeningFloorOffset = 33f;

        private class TunnelPiece
        {
            public int Column;
            public int Row;
            public int Gid;
            public StageTile.TileCollisionType Collision;
            public Vector2 ExplosionCenter;
        }

        private readonly int _hitBoxWidth;
        private readonly int _hitBoxHeight;
        private readonly List<TunnelPiece> _tunnel;

        private bool _sirenPlayed;
        private bool _tunnelStarted;
        private int _framesUntilNextStep;
        private int _nextPiece;

        public BossDoor(ContentManager content, Vector2 position, Stage stage, string enemytype, IDictionary<string, string> properties)
            : base(content, position, stage, enemytype)
        {
            _health = int.Parse(properties["Health"]) * Projectile.DefaultDamage;
            _hitBoxWidth = int.Parse(properties["HitWidth"]);
            _hitBoxHeight = int.Parse(properties["HitHeight"]);
            _tunnel = properties["TunnelPieces"].Split(';').Select(ParsePiece).ToList();

            ExplosionAnimation.Initialize(content.Load<Texture2D>("Sprites/Explosion2"), position, 32, 32, 5, 150, Color.White, 1f, false, false, CurrentStage);
            ExplosionSound = GameSounds.Explosion3;
            CollisionIsHazardous = false;

            // The wall is solid until it is destroyed; its face is at the center of the first tunnel column.
            CurrentStage.BossBarrierX = _tunnel[0].ExplosionCenter.X;
        }

        private static TunnelPiece ParsePiece(string text)
        {
            string[] parts = text.Split(',');
            return new TunnelPiece
            {
                Column = int.Parse(parts[0]),
                Row = int.Parse(parts[1]),
                Gid = int.Parse(parts[2]),
                Collision = ParseCollision(parts[3]),
                ExplosionCenter = new Vector2(int.Parse(parts[4]), int.Parse(parts[5]))
            };
        }

        private static StageTile.TileCollisionType ParseCollision(string name)
        {
            switch (name)
            {
                case "Platform": return StageTile.TileCollisionType.Platform;
                case "PlatformHalfdrop": return StageTile.TileCollisionType.PlatformHalfDrop;
                case "Water": return StageTile.TileCollisionType.PlatformWater;
                case "Impassable": return StageTile.TileCollisionType.Impassable;
                default: return StageTile.TileCollisionType.None;
            }
        }

        /// <summary>Where the player should aim for when he leaves through the tunnel: its entrance, at the height of its floor.</summary>
        public Vector2 TunnelEntrance
        {
            get
            {
                TunnelPiece floor = _tunnel.First(p => p.Collision == StageTile.TileCollisionType.PlatformHalfDrop);
                List<Platform> platforms = CurrentStage.getTilePlatformBoundsByGridPosition(floor.Column, floor.Row);
                return new Vector2(_tunnel[0].ExplosionCenter.X, platforms[0].PlatformBounds.Top - OpeningFloorOffset);
            }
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
            if (!_sirenPlayed)
            {
                _sirenPlayed = true;
                RomAudio.PlayEffect(GameSounds.RedAlert);
            }

            if (_tunnelStarted)
                UpdateTunnel();
        }

        private void UpdateTunnel()
        {
            if (--_framesUntilNextStep > 0)
                return;

            if (_nextPiece >= _tunnel.Count)
            {
                Active = false;
                return;
            }

            TunnelPiece piece = _tunnel[_nextPiece++];
            CurrentStage.ReplaceTile(piece.Column, piece.Row, piece.Gid, piece.Collision);
            CurrentStage.AddExplosion(piece.ExplosionCenter - new Vector2(16, 16), ExplosionAnimation.CreateCopy(), GameSounds.Explosion2);
            _framesUntilNextStep = _nextPiece < _tunnel.Count ? FramesBetweenPieces : FramesAfterTunnel;
        }

        public override void Die(CVGameTime gameTime)
        {
            if (IsDead)
                return;

            IsDead = true;
            VulnerableToBullets = false;

            // Ends the stage: clears the other enemies and the music, then waits for the explosions before the player exits.
            CurrentStage.StartComplete(gameTime, this);
            RomAudio.PlayMusic(GameSounds.BossDestroyed);

            Rectangle box = BoundingBox();
            CurrentStage.AddExplosion(new Vector2(box.Center.X - 16, box.Center.Y - 16), ExplosionAnimation.CreateCopy(), ExplosionSound);

            _tunnelStarted = true;
            _framesUntilNextStep = FramesBeforeTunnel;
        }
    }
}
