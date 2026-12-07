using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using RunAndGun.Animations;
using RunAndGun.GameObjects;
using RunAndGun.Helpers;

namespace RunAndGun.Actors
{
    /// <summary>
    /// The wall cannon (the ROM's red turret). It is part of the background: the ROM redraws its super-tile to raise it out of
    /// the ground, aim it and finally destroy it, so this actor only swaps the stage tile and fires the bullets. Timings (in 60Hz
    /// frames), muzzle positions and aim limits come from the ROM's red_turret routines.
    /// </summary>
    class Cannon : Enemy
    {
        private enum Routine { WaitingForPlayer, Emerging, Aiming, Retracting }

        private const double Frame = 1000.0 / 60;
        private const int ActivateScreenX = 0xF0, ShutDownScreenX = 0x30;
        private const int EmergeFrameDelay = 4, FirstAttackDelay = 0x28, AimDelay = 0x10, BulletDelay = 0x10, RestDelay = 0x50;
        private const int BulletsPerBurst = 3;
        // The ROM aims in 12 directions, starting with 0 at the right and going clockwise. The cannon only uses left, up left and up up left.
        private const int AimDirections = 12, AimLeft = 6, AimUpUpLeft = 8;
        // Where a bullet starts relative to the center of the cannon for each aim (red_turret_bullet_offset_tbl).
        private static readonly int[] MuzzleX = { -14, -14, -8 };
        private static readonly int[] MuzzleY = { 0, -8, -16 };
        // The ROM only fires if the player is no lower than this far below the cannon and is to its left.
        private const int FiringRangeBelow = 0x20;
        // The ROM's bullet speed code 5.
        private const float BulletSpeed = 1.625f;

        // FrameGids: the 4 emerging tiles (the first is the empty background, the last aims left), then aiming up left and up up left.
        private const int EmptyFrame = 0, EmergeFrames = 4, AimLeftFrame = 3;

        private readonly int _hitBoxWidth;
        private readonly int _hitBoxHeight;
        private readonly int _column;
        private readonly int _row;
        private readonly int[] _frameGids;
        private readonly EnemyGun _gun;

        private Routine _routine = Routine.WaitingForPlayer;
        private double _elapsed;
        private int _delay;
        private int _frame;
        private int _aim = AimLeft;
        private int _attackDelay;
        private int _bulletsRemaining;

        public Cannon(ContentManager content, Vector2 position, Stage stage, string enemytype, IDictionary<string, string> properties)
            : base(content, position, stage, enemytype)
        {
            _health = int.Parse(properties["Health"]) * Projectile.DefaultDamage;
            _hitBoxWidth = int.Parse(properties["HitWidth"]);
            _hitBoxHeight = int.Parse(properties["HitHeight"]);
            _column = int.Parse(properties["Column"]);
            _row = int.Parse(properties["Row"]);
            _frameGids = properties["FrameGids"].Split(',').Select(int.Parse).ToArray();

            // Bullets and the player only touch the cannon once it has risen.
            VulnerableToBullets = false;
            CollisionIsHazardous = false;

            ExplosionAnimation.Initialize(content.Load<Texture2D>("Sprites/Explosion2"), position, 32, 32, 5, 150, Color.White, 1f, false, false, CurrentStage);
            ExplosionSound = GameSounds.Explosion2;

            _gun = new EnemyGun(this, content.Load<Texture2D>("Sprites/Projectiles/basicbullet"));
        }

        // The center of the 32x32 super-tile the cannon is drawn in.
        private Vector2 CannonCenter
        {
            get { return new Vector2(_column * CurrentStage.TileWidth + CurrentStage.TileWidth / 2, _row * CurrentStage.TileHeight + CurrentStage.TileHeight / 2); }
        }

        private float ScreenX
        {
            get { return CannonCenter.X - CurrentStage.CameraPosition.X; }
        }

        public override Rectangle BoundingBox(Vector2 proposedPosition)
        {
            EnemyMoveSpeed = 0.0f;
            return new Rectangle((int)proposedPosition.X, (int)proposedPosition.Y, _hitBoxWidth, _hitBoxHeight);
        }

        public override void ApplyPhysics(CVGameTime gameTime)
        {
        }

        protected override void UpdateAnimations(CVGameTime gameTime)
        {
        }

        public override void Move(CVGameTime gameTime)
        {
            if (IsDead)
                return;

            _elapsed += gameTime.ElapsedGameTime.TotalMilliseconds;
            while (_elapsed >= Frame && !IsDead && Active)
            {
                _elapsed -= Frame;
                Tick();
            }
        }

        private void Draw(int frame)
        {
            CurrentStage.ReplaceTile(_column, _row, _frameGids[frame]);
        }

        // The frame that draws the cannon aiming in direction 6 (left) to 8 (up up left).
        private static int AimFrame(int aim)
        {
            return aim == AimLeft ? AimLeftFrame : EmergeFrames + aim - AimLeft - 1;
        }

        // One 60Hz frame of red_turret_routine_01 to red_turret_routine_04.
        private void Tick()
        {
            switch (_routine)
            {
                case Routine.WaitingForPlayer:
                    if (ScreenX >= ActivateScreenX)
                        return;
                    _delay = 1;
                    _frame = 0;
                    _routine = Routine.Emerging;
                    break;

                case Routine.Emerging:
                    if (--_delay != 0)
                        return;
                    _delay = EmergeFrameDelay;
                    Draw(_frame);
                    if (++_frame < EmergeFrames)
                        return;
                    VulnerableToBullets = true;
                    _attackDelay = FirstAttackDelay;
                    _bulletsRemaining = BulletsPerBurst - 1;
                    _delay = AimDelay;
                    _routine = Routine.Aiming;
                    break;

                case Routine.Aiming:
                    if (ScreenX < ShutDownScreenX)
                    {
                        VulnerableToBullets = false;
                        _frame = EmergeFrames - 2;
                        _delay = 1;
                        _routine = Routine.Retracting;
                        return;
                    }
                    if (--_delay == 0)
                    {
                        _delay = AimDelay;
                        TurnTowardsPlayer();
                    }
                    if (--_attackDelay != 0)
                        return;
                    Fire();
                    break;

                case Routine.Retracting:
                    if (--_delay != 0)
                        return;
                    _delay = EmergeFrameDelay;
                    Draw(_frame);
                    if (--_frame >= 0)
                        return;
                    Active = false;
                    break;
            }
        }

        // The ROM moves the cannon one direction closer to the player's, within the directions it can aim.
        private void TurnTowardsPlayer()
        {
            Player nearestPlayer = (Player)TargetingLogic.FindNearest(CannonCenter, CurrentStage.Players);
            // The ROM's directions start at the right and the clock's at the top.
            int target = (TargetingLogic.FindClockPosition(CannonCenter, nearestPlayer.BoundingBox().Center.ToVector()) + AimDirections - 3) % AimDirections;
            target = target > AimUpUpLeft ? AimUpUpLeft : target < AimLeft ? AimLeft : target;
            if (target == _aim)
                return;

            _aim += target > _aim ? 1 : -1;
            Draw(AimFrame(_aim));
        }

        private bool PlayerInFiringRange()
        {
            Player nearestPlayer = (Player)TargetingLogic.FindNearest(CannonCenter, CurrentStage.Players);
            Vector2 player = nearestPlayer.BoundingBox().Center.ToVector();
            return CannonCenter.Y + FiringRangeBelow >= player.Y && CannonCenter.X >= player.X;
        }

        // A burst is 3 bullets BulletDelay frames apart, followed by a rest.
        private void Fire()
        {
            _attackDelay = BulletDelay;
            if (--_bulletsRemaining < 0)
            {
                _bulletsRemaining = BulletsPerBurst - 1;
                _attackDelay = RestDelay;
            }

            if (!PlayerInFiringRange())
                return;

            Vector2 start = CannonCenter + new Vector2(MuzzleX[_aim - AimLeft], MuzzleY[_aim - AimLeft]);
            int clockPosition = (_aim + 3) % AimDirections;
            _gun.AddProjectile(CurrentStage, start, clockPosition * 30, BulletSpeed);
        }

        public override void Die(CVGameTime gameTime)
        {
            if (IsDead)
                return;

            IsDead = true;
            Active = false;
            Draw(EmptyFrame);
            CurrentStage.AddExplosion(CannonCenter - new Vector2(16, 16), ExplosionAnimation.CreateCopy(), ExplosionSound);
        }
    }
}
