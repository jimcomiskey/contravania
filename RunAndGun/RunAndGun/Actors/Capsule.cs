using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using RunAndGun.GameObjects;
using SpriteSheets = RomExtractor.Core.SpriteSheets;

namespace RunAndGun.Actors
{
    /// <summary>
    /// The ROM's flying capsule (flying_capsule_routine_*). It appears at the left of the screen when the scroll reaches its trigger,
    /// flies right at a constant speed and bobs up and down like a spring, and drops the weapon item it carries when it is shot.
    /// Its movement is counted in 60Hz frames, in the ROM's 8.8 fixed point.
    /// </summary>
    class Capsule : Enemy
    {
        private const double Frame = 1000.0 / 60;
        // flying_capsule_vel_tbl: 1.5 pixels per frame to the right, starting at the bottom of the wave: #$20 below the spawn height.
        private const float Speed = 1.5f;
        private const int StartDepth = 0x20, AppearX = 0x10;
        // set_flying_capsule_path: the spring pulls twice the distance from the spawn height, in 1/256 pixel per frame.
        private const int SpringPull = 2;
        private static readonly Vector2 SpriteOrigin = new Vector2(SpriteSheets.OriginX, SpriteSheets.OriginY);

        private readonly ContentManager _content;
        private readonly Texture2D _sheet;
        private readonly Rectangle _box;
        private readonly string _itemType;
        private readonly string _itemSheet;
        private readonly int _spawnY;
        private readonly float _triggerX;

        private double _elapsed;
        private float _x;
        private int _y;
        private int _velocityY;

        // The position is the ROM's: the capsule's origin, at the height it appears.
        public Capsule(ContentManager content, Vector2 position, Stage stage, IDictionary<string, string> properties)
            : base(content, position, stage, "Capsule")
        {
            _content = content;
            _itemType = properties["ItemType"];
            _itemSheet = properties["ItemSheet"];
            if (!RomData.TryLoadSprite(content, _itemSheet, out _sheet))
                throw new InvalidOperationException("The capsule needs the ROM-generated " + _itemSheet);

            _health = int.Parse(properties["Health"]) * Projectile.DefaultDamage;
            _box = ParseBox(properties["HitBox"]);

            _spawnY = (int)position.Y;
            _y = (_spawnY + StartDepth) << 8;
            _x = position.X;
            _triggerX = position.X - AppearX;
            UpdatePosition();

            ExplosionAnimation.Initialize(content.Load<Texture2D>("Sprites/Explosion1"), position, 36, 36, 3, 150, Color.White, 1f, false, false, this.CurrentStage);
            ExplosionSound = GameSounds.Explosion1;
            CollisionIsHazardous = false;
        }

        private Vector2 Origin
        {
            get { return new Vector2((int)_x, _y >> 8); }
        }

        private void UpdatePosition()
        {
            WorldPosition = Origin - SpriteOrigin;
        }

        public override Rectangle BoundingBox(Vector2 proposedPosition)
        {
            return new Rectangle((int)proposedPosition.X + SpriteSheets.OriginX + _box.Left, (int)proposedPosition.Y + SpriteSheets.OriginY + _box.Top, _box.Width, _box.Height);
        }

        // The capsule appears at the left edge of the screen once the scroll reaches its trigger.
        public override bool SpawnConditionsMet()
        {
            if (CurrentStage.CameraPosition.X < _triggerX)
                return false;

            _x = CurrentStage.CameraPosition.X + AppearX;
            UpdatePosition();
            return true;
        }

        public override void Move(CVGameTime gameTime)
        {
            _elapsed += gameTime.ElapsedGameTime.TotalMilliseconds;
            while (_elapsed >= Frame)
            {
                _elapsed -= Frame;
                Tick();
            }
            UpdatePosition();
        }

        public override void ApplyPhysics(CVGameTime gameTime)
        {
            // the capsule flies on its own.
        }

        // One 60Hz frame of flying_capsule_routine_01.
        private void Tick()
        {
            _velocityY -= SpringPull * ((_y >> 8) - _spawnY);
            _y += _velocityY;
            _x += Speed;
        }

        public override void Die(CVGameTime gameTime)
        {
            if (IsDead)
                return;
            IsDead = true;

            Vector2 origin = Origin;
            ExplosionAnimation.WorldPosition = origin - new Vector2(18, 18);
            CurrentStage.ActiveEnemies.Add(new PlayerItem(_content, origin, CurrentStage, _itemType, _itemSheet));
            base.Die(gameTime);
        }

        protected override void UpdateAnimations(CVGameTime gametime)
        {
            // Do nothing; this sprite is not animated.
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            var destination = new Rectangle((int)ScreenPosition.X, (int)ScreenPosition.Y, SpriteSheets.CellWidth, SpriteSheets.CellHeight);
            var source = new Rectangle(SpriteSheets.CapsuleFrame * SpriteSheets.CellWidth, 0, SpriteSheets.CellWidth, SpriteSheets.CellHeight);
            spriteBatch.Draw(_sheet, destination, source, Color.White);

            base.Draw(spriteBatch);
        }
    }
}
