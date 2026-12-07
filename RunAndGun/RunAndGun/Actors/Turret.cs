using System;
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
    /// The rotating gun. It is part of the background: the ROM redraws its super-tile to open, aim and finally destroy it,
    /// so this actor only swaps the stage tile and fires the bullets. Timings (in 60Hz frames), muzzle positions and the
    /// aim directions come from the ROM's rotating_gun routines.
    /// </summary>
    class Turret : Enemy
    {
        private enum Routine { WaitingForPlayer, Opening, Aiming, Firing }

        private const double Frame = 1000.0 / 60;
        private const int ActivateScreenX = 0xF0, ShutDownScreenX = 0x18;
        private const int OpeningDelay = 8, FirstAimDelay = 8, FireDelay = 8, BetweenBulletsDelay = 0x10;
        private const int AimDirections = 12, StartAim = 6;
        // The ROM scales its delays by the player's weapon strength (0 to 3); Contravania doesn't have one, so it uses the weakest.
        private const int WeaponStrength = 0;
        private static readonly int[] RotationDelay = { 0x30, 0x28, 0x20, 0x18 };
        private static readonly int[] AttackRestDelay = { 0x80, 0x60, 0x40, 0x30 };
        private static readonly int[] BulletsPerAttack = { 1, 2, 3, 3 };
        // Where a bullet starts relative to the center of the gun for each aim direction (rotating_gun_bullet_x_offset_tbl and _y_offset_tbl).
        private static readonly int[] MuzzleX = { 0x0d, 0x0c, 0x07, 0x00, -7, -12, -13, -12, -7, 0x00, 0x07, 0x0c };
        private static readonly int[] MuzzleY = { 0x00, 0x07, 0x0c, 0x0d, 0x0c, 0x07, 0x00, -7, -12, -13, -12, -7 };
        // The ROM's bullet speed code 4.
        private const float BulletSpeed = 1.5f;

        // FrameGids: closed, opening, one per aim direction (0 is right, going clockwise) and destroyed.
        private const int ClosedFrame = 0, OpeningFrame = 1, FirstAimFrame = 2, DestroyedFrame = FirstAimFrame + AimDirections;

        private readonly int _hitBoxWidth;
        private readonly int _hitBoxHeight;
        private readonly int _column;
        private readonly int _row;
        private readonly int[] _frameGids;
        private readonly int _bulletsPerAttack;
        private readonly EnemyGun _gun;

        private Routine _routine = Routine.WaitingForPlayer;
        private double _elapsed;
        private int _delay;
        private int _openingStep;
        private int _aim = StartAim;
        private int _bulletsRemaining;

        public Turret(ContentManager content, Vector2 position, Stage stage, string enemytype, int romAttribute, IDictionary<string, string> properties)
            : base(content, position, stage, enemytype)
        {
            _health = int.Parse(properties["Health"]) * Projectile.DefaultDamage;
            _hitBoxWidth = int.Parse(properties["HitWidth"]);
            _hitBoxHeight = int.Parse(properties["HitHeight"]);
            _column = int.Parse(properties["Column"]);
            _row = int.Parse(properties["Row"]);
            _frameGids = properties["FrameGids"].Split(',').Select(int.Parse).ToArray();
            _bulletsPerAttack = BulletsPerAttack[romAttribute & 3];

            // Bullets and the player only touch the gun once it is open.
            VulnerableToBullets = false;
            CollisionIsHazardous = false;

            ExplosionAnimation.Initialize(content.Load<Texture2D>("Sprites/Explosion2"), position, 32, 32, 5, 150, Color.White, 1f, false, false, CurrentStage);
            ExplosionSound = GameSounds.Explosion2;

            _gun = new EnemyGun(this, content.Load<Texture2D>("Sprites/Projectiles/basicbullet"));
        }

        // The center of the 32x32 super-tile the gun is drawn in.
        private Vector2 GunCenter
        {
            get { return new Vector2(_column * CurrentStage.TileWidth + CurrentStage.TileWidth / 2, _row * CurrentStage.TileHeight + CurrentStage.TileHeight / 2); }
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

        private float ScreenX
        {
            get { return GunCenter.X - CurrentStage.CameraPosition.X; }
        }

        private void Draw(int frame)
        {
            CurrentStage.ReplaceTile(_column, _row, _frameGids[frame]);
        }

        // One 60Hz frame of rotating_gun_routine_01 to rotating_gun_routine_04.
        private void Tick()
        {
            switch (_routine)
            {
                case Routine.WaitingForPlayer:
                    if (ScreenX >= ActivateScreenX)
                        return;
                    _delay = OpeningDelay;
                    _routine = Routine.Opening;
                    break;

                case Routine.Opening:
                    if (--_delay != 0)
                        return;
                    _delay = OpeningDelay;
                    // The gun draws closed, opening and then aiming left.
                    Draw(_openingStep == 0 ? ClosedFrame : _openingStep == 1 ? OpeningFrame : FirstAimFrame + StartAim);
                    if (++_openingStep < 3)
                        return;
                    VulnerableToBullets = true;
                    _delay = FirstAimDelay;
                    _routine = Routine.Aiming;
                    break;

                case Routine.Aiming:
                    if (ShutDownIfOffScreen())
                        return;
                    if (--_delay != 0)
                        return;
                    _delay = RotationDelay[WeaponStrength];
                    if (TurnTowardsPlayer())
                    {
                        _bulletsRemaining = _bulletsPerAttack;
                        _delay = FireDelay;
                        _routine = Routine.Firing;
                    }
                    break;

                case Routine.Firing:
                    if (ShutDownIfOffScreen())
                        return;
                    if (--_delay != 0)
                        return;
                    Fire();
                    _delay = BetweenBulletsDelay;
                    if (--_bulletsRemaining > 0)
                        return;
                    _delay = AttackRestDelay[WeaponStrength];
                    _routine = Routine.Aiming;
                    break;
            }
        }

        // The ROM closes the gun and removes it once it has scrolled close to the left of the screen.
        private bool ShutDownIfOffScreen()
        {
            if (ScreenX >= ShutDownScreenX)
                return false;

            Draw(ClosedFrame);
            Active = false;
            return true;
        }

        // Moves the gun one direction closer to the player, and returns whether it now aims at the player.
        private bool TurnTowardsPlayer()
        {
            Player nearestPlayer = (Player)TargetingLogic.FindNearest(GunCenter, CurrentStage.Players);
            // The ROM's directions start at the right and the clock's at the top.
            int target = (TargetingLogic.FindClockPosition(GunCenter, nearestPlayer.BoundingBox().Center.ToVector()) + AimDirections - 3) % AimDirections;
            int clockwiseDistance = (target - _aim + AimDirections) % AimDirections;
            if (clockwiseDistance != 0)
                _aim = (_aim + (clockwiseDistance <= AimDirections / 2 ? 1 : AimDirections - 1)) % AimDirections;

            Draw(FirstAimFrame + _aim);
            return _aim == target;
        }

        private void Fire()
        {
            Vector2 start = GunCenter + new Vector2(MuzzleX[_aim], MuzzleY[_aim]);
            int clockPosition = (_aim + 3) % AimDirections;
            _gun.AddProjectile(CurrentStage, start, clockPosition * 30, BulletSpeed);
        }

        public override void Die(CVGameTime gameTime)
        {
            if (IsDead)
                return;

            IsDead = true;
            Active = false;
            Draw(DestroyedFrame);
            CurrentStage.AddExplosion(GunCenter - new Vector2(16, 16), ExplosionAnimation.CreateCopy(), ExplosionSound);
        }
    }
}
