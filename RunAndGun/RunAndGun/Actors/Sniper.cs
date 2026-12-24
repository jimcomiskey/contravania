using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Audio;
using RunAndGun.Animations;
using RunAndGun.GameObjects;
using RunAndGun.Helpers;
using SpriteSheets = RomExtractor.Core.SpriteSheets;

namespace RunAndGun.Actors
{
    public class Sniper : Enemy
    {
        // The ROM's three rifle men (the ENEMY_ATTRIBUTES of a sniper).
        private enum SniperKind { Standing = 0, Hiding = 1, Boss = 2 }

        // The ROM runs a sniper once per 60Hz frame, and all of its delays are counted in those frames.
        private const double Frame = 1000.0 / 60;
        private const int BetweenShotsDelay = 0x18, StandingRestDelay = 0x80, ShownDelay = 0x80, StepDelay = 8, RecoilFrames = 6;
        // The per kind tables of sniper_routine_00 to sniper_routine_03.
        private static readonly int[] StartDelay = { 1, 0x30, 0x80 };
        private static readonly int[] HiddenDelay = { 1, 0x60, 0x80 };
        private static readonly int[] FirstShotDelay = { 0x40, 4, 0x10 };
        private static readonly int[] ShotsPerAttack = { 3, 1, 3 };
        // Where the bullets start relative to the sniper's origin when aiming up, straight and down (sniper_bullet_x_offset and sniper_bullet_y_offset).
        private static readonly Vector2[] MuzzleOffsets = { new Vector2(13, -18), new Vector2(15, -11), new Vector2(15, 6) };

        // Where the sniper's origin (the ROM's enemy position) is within the 24x40 box that places it.
        private static readonly Vector2 SpriteOrigin = new Vector2(12, 24);
        // The boss sniper sits this far below (and left of) its risen position while it hides.
        private static readonly Vector2 HiddenOffset = new Vector2(-1, 14);
        private const int BoxWidth = 24, BoxHeight = 40;

        // The frames of the sprite strip (see RomExtractor.Core.SpriteSheets.SniperCodes).
        private const int FrameHidden = 0, FrameAimStraight = 3, FrameAimUp = 4, FrameAimDown = 5;

        private EnemyGun _gun;

        private readonly SniperKind _kind;
        private readonly Texture2D _sheet;
        private int _routine = 1;
        private int _frame;
        private int _animationDelay;
        private int _attackDelay;
        private int _shotsRemaining;
        private int _recoilFrames;
        private bool _risen;
        private double _elapsed;
        private int _targetClockAngle;

        public Sniper(ContentManager content, Vector2 position, Stage stage, string enemytype, int romAttribute, IDictionary<string, string> properties)
            : base(content, position, stage, enemytype)
        {
            _kind = (SniperKind)romAttribute;
            string spriteSheet = properties["SpriteSheet"];
            if (!RomData.TryLoadSprite(content, spriteSheet, out _sheet))
                throw new InvalidOperationException("The sniper needs the ROM-generated " + spriteSheet);

            // The ROM starts the sniper facing left, and only lets bullets and the player touch it while it is out.
            direction = Player.PlayerDirection.Left;
            _animationDelay = StartDelay[(int)_kind];
            _frame = _kind == SniperKind.Standing ? FrameAimStraight : FrameHidden;
            SetExposed(_kind == SniperKind.Standing);

            RomEffects.InitializeExplosion(ExplosionAnimation, content, properties, position, this.CurrentStage);
            ExplosionSound = GameSounds.Explosion1;

            _gun = new EnemyGun(this, RomEffects.Load(content, properties));
        }

        protected override Vector2 ExplosionPosition
        {
            get
            {
                Rectangle box = BoundingBox();
                return new Vector2(box.Center.X - 16, box.Center.Y - 16);
            }
        }

        public override Rectangle BoundingBox(Vector2 proposedPosition)
        {
            EnemyMoveSpeed = 0.0f;

            return new Rectangle((int)proposedPosition.X + 7, (int)proposedPosition.Y + 10, BoxWidth - 12, BoxHeight - 10);
        }

        public override Rectangle BulletBox()
        {
            return RomPlayerBoxes.BulletRegion(RomCollisionCode, new Point((int)RomOrigin.X, (int)RomOrigin.Y));
        }

        public override Vector2 RomOrigin { get { return WorldPosition + SpriteOrigin; } }

        public override int RomCollisionCode { get { return RomPlayerBoxes.Man; } }

        // The ROM's snipers stay where they are placed instead of falling to the platform beneath.
        public override void ApplyPhysics(CVGameTime gameTime)
        {
        }

        public override void Move(CVGameTime gameTime)
        {
            _elapsed += gameTime.ElapsedGameTime.TotalMilliseconds;
            while (_elapsed >= Frame)
            {
                _elapsed -= Frame;
                Tick();
            }
        }

        // One 60Hz frame of the ROM's sniper_routine_01 (coming out of hiding), sniper_routine_02 (attacking) and
        // sniper_routine_03 (going back into hiding). Standing snipers never leave the attack routine.
        private void Tick()
        {
            int kind = (int)_kind;
            if (_recoilFrames > 0)
                _recoilFrames--;

            switch (_routine)
            {
                case 1:
                    if (--_animationDelay != 0)
                        return;
                    if (_kind != SniperKind.Standing)
                    {
                        _animationDelay = StepDelay;
                        if (++_frame < FrameAimStraight)
                            return;
                        if (_kind == SniperKind.Hiding)
                            _frame--; // a hiding sniper stays crouched behind its bush
                        else
                            _risen = true;
                    }
                    SetExposed(true);
                    _attackDelay = FirstShotDelay[kind];
                    _shotsRemaining = ShotsPerAttack[kind];
                    _routine = 2;
                    break;

                case 2:
                    if (--_attackDelay != 0)
                        return;
                    if (--_shotsRemaining < 0)
                    {
                        if (_kind == SniperKind.Standing)
                        {
                            _shotsRemaining = ShotsPerAttack[kind];
                            _attackDelay = StandingRestDelay;
                        }
                        else
                        {
                            _frame = _kind == SniperKind.Hiding ? 2 : FrameAimStraight;
                            _animationDelay = ShownDelay;
                            _routine = 3;
                        }
                        return;
                    }
                    _attackDelay = BetweenShotsDelay;
                    Fire();
                    break;

                case 3:
                    if (--_animationDelay != 0)
                        return;
                    SetExposed(false);
                    _animationDelay = StepDelay;
                    if (--_frame == 0)
                    {
                        _animationDelay = HiddenDelay[kind];
                        _routine = 1;
                    }
                    if (_kind == SniperKind.Boss && _frame == 2)
                        _risen = false;
                    break;
            }
        }

        // The ROM only lets bullets and the player touch the sniper while it is out.
        private void SetExposed(bool exposed)
        {
            VulnerableToBullets = exposed;
            CollisionIsHazardous = exposed;
        }

        private void Fire()
        {
            Player nearestPlayer = (Player)TargetingLogic.FindNearest(this.BoundingBox().Center.ToVector(), CurrentStage.Players);
            direction = nearestPlayer.WorldPosition.X < this.WorldPosition.X ? Player.PlayerDirection.Left : Player.PlayerDirection.Right;

            // Aiming up, straight or down picks both the muzzle position and the frame.
            int aim;
            if (_kind == SniperKind.Hiding)
            {
                // A hiding sniper only shoots straight ahead, and stays crouched.
                _targetClockAngle = direction == Player.PlayerDirection.Left ? 9 : 3;
                aim = 1;
            }
            else
            {
                _targetClockAngle = TargetingLogic.FindClockPosition(this.BoundingBox().Center.ToVector(), nearestPlayer.WorldPosition);
                if (_targetClockAngle == 3 || _targetClockAngle == 9)
                    aim = 1;
                else if (_targetClockAngle > 9 || _targetClockAngle < 3)
                    aim = 0;
                else
                    aim = 2;
                _frame = aim == 0 ? FrameAimUp : aim == 1 ? FrameAimStraight : FrameAimDown;
            }

            Vector2 offset = MuzzleOffsets[aim];
            Vector2 start = WorldPosition + SpriteOrigin + new Vector2(direction == Player.PlayerDirection.Left ? -offset.X : offset.X, offset.Y);
            _gun.AddProjectile(this.CurrentStage, start, _targetClockAngle * 30, 1.2f);
            _recoilFrames = RecoilFrames;
        }

        protected override void UpdateAnimations(CVGameTime gameTime)
        {
            // do nothing. 
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            base.Draw(spriteBatch);

            // The ROM moves every tile of the sprite down a pixel for a few frames after a shot.
            Vector2 origin = ScreenPosition + SpriteOrigin
                + (_kind == SniperKind.Boss && !_risen ? HiddenOffset : Vector2.Zero)
                + (_recoilFrames > 0 ? new Vector2(0, 1) : Vector2.Zero);
            var destination = new Rectangle((int)origin.X - SpriteSheets.OriginX, (int)origin.Y - SpriteSheets.OriginY, SpriteSheets.CellWidth, SpriteSheets.CellHeight);
            var source = new Rectangle(_frame * SpriteSheets.CellWidth, 0, SpriteSheets.CellWidth, SpriteSheets.CellHeight);
            // The ROM's frames face right.
            spriteBatch.Draw(_sheet, destination, source, Color.White, 0, Vector2.Zero, direction == Player.PlayerDirection.Left ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 1f);
        }
    }
}
