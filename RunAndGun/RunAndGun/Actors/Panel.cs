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
    /// The weapon box (the ROM's pill box sensor). It is part of the background: the ROM redraws its super-tile to open and
    /// close it and, once shot, to show the level's destroyed tile, so this actor only swaps the stage tile and drops the weapon.
    /// Delays (in 60Hz frames) come from the ROM's weapon_box routines.
    /// </summary>
    class Panel : Enemy
    {
        private enum Routine { Waiting, Animating }

        private const double Frame = 1000.0 / 60;
        private const int ActivateScreenX = 0xF0, ShutDownScreenX = 0x18;
        private const int InitialDelay = 0x20, FrameDelay = 8, RestDelay = 0x40;
        // The ROM gives the box 1 HP while it is open, and an HP no bullet can take off while it is closed.
        private const int OpenHealth = 1;

        // FrameGids: closed, partially open, open and destroyed.
        private const int ClosedFrame = 0, OpenFrame = 2, DestroyedFrame = 3;

        private readonly ContentManager _contentManager;
        private readonly string _itemType;
        private readonly string _itemSheet;
        private readonly int _hitBoxWidth;
        private readonly int _hitBoxHeight;
        private readonly int _column;
        private readonly int _row;
        private readonly int[] _frameGids;

        private Routine _routine = Routine.Waiting;
        private double _elapsed;
        private int _delay = InitialDelay;
        private int _frame = 1;
        private bool _open;

        public Panel(ContentManager content, Vector2 position, Stage stage, IDictionary<string, string> properties)
            : base(content, position, stage, "Panel")
        {
            _contentManager = content;
            _itemType = properties["ItemType"];
            _itemSheet = properties["ItemSheet"];
            _hitBoxWidth = int.Parse(properties["HitWidth"]);
            _hitBoxHeight = int.Parse(properties["HitHeight"]);
            _column = int.Parse(properties["Column"]);
            _row = int.Parse(properties["Row"]);
            _frameGids = properties["FrameGids"].Split(',').Select(int.Parse).ToArray();
            _health = OpenHealth * Projectile.DefaultDamage;

            VulnerableToBullets = false;
            CollisionIsHazardous = false;

            ExplosionAnimation.Initialize(content.Load<Texture2D>("Sprites/Explosion2"), position, 32, 32, 5, 150, Color.White, 1f, false, false, CurrentStage);
            ExplosionSound = GameSounds.Explosion2;
        }

        // The center of the 32x32 super-tile the box is drawn in.
        private Vector2 BoxCenter
        {
            get { return new Vector2(_column * CurrentStage.TileWidth + CurrentStage.TileWidth / 2, _row * CurrentStage.TileHeight + CurrentStage.TileHeight / 2); }
        }

        private float ScreenX
        {
            get { return BoxCenter.X - CurrentStage.CameraPosition.X; }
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

        // One 60Hz frame of weapon_box_routine_01 and weapon_box_routine_02.
        private void Tick()
        {
            if (_routine == Routine.Waiting && ScreenX >= ActivateScreenX)
                return;

            // The ROM closes the box and removes it once it has scrolled close to the left of the screen.
            if (ScreenX < ShutDownScreenX)
            {
                Draw(ClosedFrame);
                Active = false;
                return;
            }

            if (--_delay != 0)
                return;

            if (_routine == Routine.Waiting)
            {
                _delay = FrameDelay;
                _routine = Routine.Animating;
                return;
            }

            _delay = FrameDelay;
            Draw(_frame);
            if (!_open)
            {
                if (_frame < OpenFrame)
                {
                    _frame++;
                    return;
                }

                _frame--;
                _open = true;
                VulnerableToBullets = true;
            }
            else
            {
                if (_frame != ClosedFrame)
                {
                    _frame--;
                    return;
                }

                _frame++;
                _open = false;
                VulnerableToBullets = false;
            }

            _delay = RestDelay;
            _routine = Routine.Waiting;
        }

        public override void Die(CVGameTime gameTime)
        {
            if (IsDead)
                return;

            IsDead = true;
            Active = false;
            Draw(DestroyedFrame);
            CurrentStage.AddExplosion(BoxCenter - new Vector2(16, 16), ExplosionAnimation.CreateCopy(), ExplosionSound);
            CurrentStage.ActiveEnemies.Add(new PlayerItem(_contentManager, BoxCenter, CurrentStage, _itemType, _itemSheet));
        }
    }
}
