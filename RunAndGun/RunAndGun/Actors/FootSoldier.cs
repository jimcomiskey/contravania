using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using RunAndGun.GameObjects;
using SpriteSheets = RomExtractor.Core.SpriteSheets;

namespace RunAndGun.Actors
{
    /// <summary>
    /// The ROM's running man (soldier_routine_*). Its sprite frames, run speeds, walk animation, turning rules, firing and hit
    /// boxes come from the ROM, and its timers are counted in 60Hz frames. Walking uses the engine's physics; the jump off a ledge, the
    /// splash in water and the flight when shot (soldier_routine_02, _09, _0a, _04 and _05) follow the ROM's motion.
    /// </summary>
    class FootSoldier : Enemy
    {
        private enum State { Waiting, Running, Shooting, Splashing, Dying }

        private const double Frame = 1000.0 / 60;
        // The ROM's horizontal level speeds, in pixels per frame, and the speed it keeps while it is off a ledge.
        private const float RunSpeedLeft = 1.0f, RunSpeedRight = 1.25f, AirSpeed = 0.625f;
        private const int WalkFrameTicks = 8, WalkFrames = 6;
        private const int FirstShotWalkDelay = 0x10, NextShotWalkDelay = 0x80, FirstBulletDelay = 8, BulletDelay = 0x10, RecoilFrames = 6;
        // How often the ROM lets a soldier turn around at a ledge or wall before it jumps off or runs into it.
        private const int MaxTurns = 2;
        // The ROM's bullet speed code 6.
        private const float BulletSpeed = 1.75f;

        // ENEMY_ATTRIBUTES: bit 0 runs right, bit 1 turns around at ledges, bits 2-3 pick the firing (none, standing or crouching).
        private const int RunRightAttribute = 1, TurnAtLedgeAttribute = 2, FireAttributes = 0x0C, CrouchFireAttributes = 5, StartDelayShift = 4;
        private static readonly int[] StartDelays = { 1, 0x10, 0x20, 0x30 };
        // soldier_num_bullets_tbl, picked at random.
        private static readonly int[] BulletCounts = { 1, 1, 2, 1, 2, 1, 2, 2 };
        // soldier_bullet_x_offset and soldier_bullet_y_offset, relative to the soldier's origin.
        private const int BulletOffsetX = 16, StandingBulletOffsetY = -9, CrouchingBulletOffsetY = 10;

        // The frames of the sprite strip (see RomExtractor.Core.SpriteSheets.SoldierCodes).
        private const int FrameShootStanding = 6, FrameShootCrouching = 7, FrameSplash = 8, FramePuddle = 9, FrameJumping = 10, FrameShot = 11;

        // The jump off a ledge, as (X, Y) speeds for a soldier running left (soldier_velocity_tbl: a high short jump or a low long one), and
        // which of the two soldier_vel_index_tbl picks for each random number; gravity pulls 1/16 pixel per frame faster each frame.
        private static readonly Vector2[] JumpSpeeds = { new Vector2(-0xB8 / 256f, -2f), new Vector2(-0xA0 / 256f, -1f) };
        private static readonly int[] JumpChoices = { 0, 0, 1, 0, 1, 0, 1, 1 };
        private const float JumpGravity = 0x10 / 256f;
        // A player at least this far below the soldier makes it favor the low jump.
        private const int FarBelow = 0x10;

        // The flight of a soldier that was shot: up at 3.5 pixels per frame with gravity of 0x30/256, pushed back at 0.375, for 16 frames.
        private const float DeathRise = -3.5f, DeathPush = 0x60 / 256f, DeathGravity = 0x30 / 256f;
        private const int DeathFrames = 0x10, ScreenEdge = 0x10;

        // The splash in water: lowered 16 pixels, then 8 more for the puddle, each for 8 frames.
        private const int SplashDrop = 0x10, PuddleDrop = 8, SplashFrames = 8;

        // Platforms are 4 pixels below the top of their tile, and a ROM cell is 16 pixels high.
        private const int PlatformSurface = 4, CellSize = 16;

        private static readonly Random Random = new Random();
        private static readonly Vector2 SpriteOrigin = new Vector2(SpriteSheets.OriginX, SpriteSheets.OriginY);

        private readonly Texture2D _sheet;
        private readonly Rectangle _standingBox;
        private readonly Rectangle _crouchingBox;
        private readonly bool _turnsAtLedges;
        private readonly bool _fires;
        private readonly bool _crouchesToFire;
        private readonly EnemyGun _gun;

        private State _state = State.Waiting;
        private double _elapsed;
        private int _startDelay;
        private int _walkDelay = FirstShotWalkDelay;
        private int _walkTicks;
        private int _frame;
        private int _turns;
        private int _attackDelay;
        private int _bulletsRemaining;
        private int _recoilFrames;
        private bool _crouching;
        private bool _landed;
        private bool _jumping;
        private Vector2 _jumpSpeed;
        private Vector2 _flightSpeed;
        private int _flightFrames;
        private bool _flightStarting;
        private int _splashDelay;

        public FootSoldier(ContentManager content, Vector2 position, Stage stage, string enemytype, int romAttribute, IDictionary<string, string> properties)
            : base(content, position, stage, enemytype)
        {
            string spriteSheet = properties["SpriteSheet"];
            if (!RomData.TryLoadSprite(content, spriteSheet, out _sheet))
                throw new InvalidOperationException("The running man needs the ROM-generated " + spriteSheet);

            _health = int.Parse(properties["Health"]) * Projectile.DefaultDamage;
            _standingBox = ParseBox(properties["HitBox"]);
            _crouchingBox = ParseBox(properties["CrouchHitBox"]);

            direction = (romAttribute & RunRightAttribute) != 0 ? Player.PlayerDirection.Right : Player.PlayerDirection.Left;
            _turnsAtLedges = (romAttribute & TurnAtLedgeAttribute) != 0;
            _fires = (romAttribute & FireAttributes) != 0;
            _crouchesToFire = (romAttribute & FireAttributes) >= CrouchFireAttributes;
            _startDelay = StartDelays[(romAttribute >> StartDelayShift) & 3];

            RomEffects.InitializeExplosion(ExplosionAnimation, content, properties, position, CurrentStage);
            ExplosionSound = GameSounds.Explosion1;

            _gun = new EnemyGun(this, RomEffects.Load(content, properties));
        }

        private Vector2 Origin
        {
            get { return WorldPosition + SpriteOrigin; }
        }

        public override Vector2 RomOrigin { get { return Origin; } }

        public override int RomCollisionCode { get { return _crouching ? RomPlayerBoxes.CrouchingMan : RomPlayerBoxes.Man; } }

        // The ROM's box, cut off at the feet (16 pixels below the origin) so that the soldier stands on the platform.
        public override Rectangle BoundingBox(Vector2 proposedPosition)
        {
            Rectangle box = _crouching ? _crouchingBox : _standingBox;
            int top = (int)proposedPosition.Y + SpriteSheets.OriginY + box.Top;
            int feet = (int)proposedPosition.Y + SpriteSheets.CellHeight;
            return new Rectangle((int)proposedPosition.X + SpriteSheets.OriginX + box.Left, top, box.Width, feet - top);
        }

        public override Rectangle BulletBox()
        {
            Rectangle box = _crouching ? _crouchingBox : _standingBox;
            return new Rectangle((int)Origin.X + box.Left, (int)Origin.Y + box.Top, box.Width, box.Height);
        }

        public override void Move(CVGameTime gameTime)
        {
            if (IsOnGround)
                _landed = true;

            _elapsed += gameTime.ElapsedGameTime.TotalMilliseconds;
            while (_elapsed >= Frame)
            {
                _elapsed -= Frame;
                Tick();
            }

            Velocity.X = RunVelocity();
        }

        private float RunVelocity()
        {
            if (_state != State.Running || !_landed || _jumping)
                return 0;

            float sign = direction == Player.PlayerDirection.Left ? -1 : 1;
            if (!IsOnGround)
                return sign * AirSpeed;
            return direction == Player.PlayerDirection.Left ? -RunSpeedLeft : RunSpeedRight;
        }

        // The ROM moves these soldiers itself while they jump, splash or fly.
        public override void ApplyPhysics(CVGameTime gameTime)
        {
            if (_jumping || _state == State.Splashing || _state == State.Dying)
                return;

            base.ApplyPhysics(gameTime);
        }

        // One 60Hz frame of soldier_routine_02 (running) and soldier_routine_03 (shooting).
        private void Tick()
        {
            if (_recoilFrames > 0)
                _recoilFrames--;

            switch (_state)
            {
                case State.Waiting:
                    if (--_startDelay <= 0)
                        _state = State.Running;
                    break;
                case State.Running:
                    TickRunning();
                    break;
                case State.Shooting:
                    TickShooting();
                    break;
                case State.Splashing:
                    TickSplashing();
                    break;
                case State.Dying:
                    TickDying();
                    break;
            }
        }

        private void TickRunning()
        {
            if (_jumping)
            {
                TickJumping();
                return;
            }

            if (!_landed)
                return;

            if (!IsOnGround)
            {
                _frame = FrameJumping;
                return;
            }

            if (_frame == FrameJumping)
                _frame = 0;

            if (CurrentStage.GetRomCollisionCode(Origin.X, FeetY + 1) == Stage.RomWater)
            {
                StartSplash();
                return;
            }

            if (_turns < MaxTurns)
            {
                if (HitsWall() || (_turnsAtLedges && !HasGroundAhead()))
                {
                    direction = direction == Player.PlayerDirection.Left ? Player.PlayerDirection.Right : Player.PlayerDirection.Left;
                    _turns++;
                    return;
                }
            }

            if (!HasGroundAhead())
            {
                StartJump();
                return;
            }

            if (_fires && --_walkDelay == 0)
            {
                _walkDelay = NextShotWalkDelay;
                _attackDelay = FirstBulletDelay;
                _bulletsRemaining = BulletCounts[Random.Next(BulletCounts.Length)];
                _crouching = _crouchesToFire;
                _state = State.Shooting;
                return;
            }

            if (++_walkTicks % WalkFrameTicks == 0)
                _frame = (_frame + 1) % WalkFrames;
        }

        private void TickShooting()
        {
            _frame = _crouching ? FrameShootCrouching : FrameShootStanding;
            if (--_attackDelay != 0)
                return;

            if (--_bulletsRemaining < 0)
            {
                _crouching = false;
                _frame = 0;
                _state = State.Running;
                return;
            }

            _attackDelay = BulletDelay;
            Fire();
        }

        private void Fire()
        {
            bool left = direction == Player.PlayerDirection.Left;
            Vector2 start = Origin + new Vector2(left ? -BulletOffsetX : BulletOffsetX, _crouching ? CrouchingBulletOffsetY : StandingBulletOffsetY);
            // The angles are clock positions times 30 degrees: 9 o'clock is left, 3 o'clock is right.
            _gun.AddProjectile(CurrentStage, start, left ? 270 : 90, BulletSpeed);
            _recoilFrames = RecoilFrames;
        }

        private float FeetY
        {
            get { return WorldPosition.Y + SpriteSheets.CellHeight; }
        }

        // soldier_routine_02 when the soldier runs out of floor: it jumps, higher when a player is not far below it, and a ledge it can't
        // turn from is the cliff it jumps off.
        private void StartJump()
        {
            int table = 0;
            Player nearest = CurrentStage.Players.Where(p => p.IsInPlay).OrderBy(p => Math.Abs(p.BoundingBox().Center.X - Origin.X)).FirstOrDefault();
            if (nearest != null && nearest.RomScreenY - FeetY >= FarBelow)
                table = 4;

            Vector2 speed = JumpSpeeds[JumpChoices[table + Random.Next(4)]];
            _jumpSpeed = new Vector2(direction == Player.PlayerDirection.Left ? speed.X : -speed.X, speed.Y);
            _jumping = true;
            IsOnGround = false;
            Velocity = Vector2.Zero;
            _frame = FrameJumping;
            TickJumping();
        }

        // soldier_routine_02 while jumping: only a falling soldier looks for a landing, which is floor (it walks on) or water (it splashes).
        private void TickJumping()
        {
            _frame = FrameJumping;
            if (_jumpSpeed.Y >= 0)
            {
                int code = CurrentStage.GetRomCollisionCode(Origin.X, FeetY);
                if (code == Stage.RomFloor || code == Stage.RomSolid)
                {
                    Land();
                    return;
                }
                if (code == Stage.RomWater)
                {
                    StartSplash();
                    return;
                }
            }

            _jumpSpeed.Y += JumpGravity;
            if (!HitsWall())
                WorldPosition.X += _jumpSpeed.X;
            WorldPosition.Y += _jumpSpeed.Y;

            if (FeetY > CurrentStage.MapHeight * CurrentStage.TileHeight)
                Active = false;
        }

        private void Land()
        {
            _jumping = false;
            _frame = 0;
            float surface = (int)FeetY / CellSize * CellSize + PlatformSurface;
            WorldPosition.Y = surface - SpriteSheets.CellHeight;
            PreviousBottom = surface;
            Velocity = Vector2.Zero;
            IsOnGround = true;
        }

        // soldier_routine_09: the soldier sinks into the water.
        private void StartSplash()
        {
            _jumping = false;
            _state = State.Splashing;
            _frame = FrameSplash;
            _splashDelay = SplashFrames;
            WorldPosition.Y += SplashDrop;
            Velocity = Vector2.Zero;
        }

        // soldier_routine_0a: the splash, then the puddle, then the soldier is gone.
        private void TickSplashing()
        {
            if (--_splashDelay > 0)
                return;

            _splashDelay = SplashFrames;
            if (++_frame > FramePuddle)
            {
                Active = false;
                return;
            }
            WorldPosition.Y += PuddleDrop;
        }

        // soldier_routine_04: a soldier that is shot doesn't explode at once; it is thrown up and back, and explodes after 16 frames.
        public override void Die(CVGameTime gameTime)
        {
            if (IsDead)
                return;

            IsDead = true;
            VulnerableToBullets = false;
            CollisionIsHazardous = false;
            _jumping = false;
            _crouching = false;
            _recoilFrames = 0;
            _state = State.Dying;
            _frame = FrameShot;
            _flightFrames = DeathFrames;
            _flightStarting = true;

            float push = direction == Player.PlayerDirection.Left ? DeathPush : -DeathPush;
            float screenX = Origin.X - CurrentStage.CameraPosition.X;
            _flightSpeed = new Vector2(screenX < ScreenEdge || screenX >= Game.iScreenModelWidth - ScreenEdge ? 0 : push, DeathRise);
            Velocity = Vector2.Zero;
        }

        // soldier_routine_05: the soldier rises, slowing down, through anything in its way.
        private void TickDying()
        {
            if (_flightStarting)
            {
                _flightStarting = false;
                return;
            }

            _flightSpeed.Y += DeathGravity;
            WorldPosition += _flightSpeed;
            if (--_flightFrames == 0)
                Explode();
        }

        private bool HitsWall()
        {
            float step = direction == Player.PlayerDirection.Left ? -2 : 2;
            Rectangle ahead = BoundingBox(new Vector2(WorldPosition.X + step, WorldPosition.Y));
            for (int y = ahead.Top / CurrentStage.TileHeight; y <= (ahead.Bottom - 1) / CurrentStage.TileHeight; y++)
            {
                for (int x = (int)Math.Floor((float)ahead.Left / CurrentStage.TileWidth); x <= (ahead.Right - 1) / CurrentStage.TileWidth; x++)
                {
                    StageTile tile = CurrentStage.getStageTileByGridPosition(x, y);
                    if (tile != null && tile.IsImpassable() && ahead.Intersects(CurrentStage.getTileBoundsByGridPosition(x, y)))
                        return true;
                }
            }
            return false;
        }

        // The ROM looks for floor under the soldier's origin where it is about to be after the next step.
        private bool HasGroundAhead()
        {
            float x = Origin.X + RunVelocity();
            int feet = (int)WorldPosition.Y + SpriteSheets.CellHeight;
            int column = (int)Math.Floor(x / CurrentStage.TileWidth);
            int row = (int)Math.Floor((float)(feet + 1) / CurrentStage.TileHeight);
            StageTile tile = CurrentStage.getStageTileByGridPosition(column, row);
            if (tile == null)
                return false;
            if (tile.IsImpassable())
                return true;
            if (!tile.IsPlatform() || tile.IsWaterPlatform())
                return false;

            var probe = new Rectangle((int)x - 1, feet - 1, 2, 3);
            return CurrentStage.getTilePlatformBoundsByGridPosition(column, row).Any(platform => probe.Intersects(platform.PlatformBounds));
        }

        protected override Vector2 ExplosionPosition
        {
            get { return Origin - new Vector2(16, 16); }
        }

        protected override void UpdateAnimations(CVGameTime gameTime)
        {
            // do nothing.
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            // The ROM moves every tile of the sprite down a pixel for a few frames after a shot.
            Vector2 position = ScreenPosition + (_recoilFrames > 0 ? new Vector2(0, 1) : Vector2.Zero);
            var destination = new Rectangle((int)position.X, (int)position.Y, SpriteSheets.CellWidth, SpriteSheets.CellHeight);
            var source = new Rectangle(_frame * SpriteSheets.CellWidth, 0, SpriteSheets.CellWidth, SpriteSheets.CellHeight);
            // The ROM's frames face right.
            spriteBatch.Draw(_sheet, destination, source, Color.White, 0, Vector2.Zero, direction == Player.PlayerDirection.Left ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 1f);

            base.Draw(spriteBatch);
        }
    }
}
