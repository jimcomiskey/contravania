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
    /// Its movement is counted in 60Hz frames, one per update, in the ROM's 8.8 fixed point.
    /// </summary>
    class Capsule : Enemy
    {
        // flying_capsule_vel_tbl: 1.5 pixels per frame to the right, starting at the bottom of the wave: #$20 below the spawn height.
        private const float Speed = 1.5f;
        private const int StartDepth = 0x20, AppearX = 0x10, SpawnScreenX = 0xF0, FirstDrawnFrame = 3;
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

        private float _x;
        private int _y;
        private int _velocityY;
        private int _frames;

        // The position is the ROM's capsule origin, in the engine's coordinates (the ROM's sprite coordinates are 16px below them).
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

            RomEffects.InitializeExplosion(ExplosionAnimation, content, properties, position, CurrentStage);
            ExplosionSound = GameSounds.Explosion1;
            CollisionIsHazardous = false;
        }

        protected override Vector2 ExplosionPosition
        {
            get { return Origin - new Vector2(16, 16); }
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

        // The ROM creates the capsule at the right edge of the screen when the scroll reaches its trigger. It does nothing that frame.
        public override bool SpawnConditionsMet()
        {
            if (CurrentStage.CameraPosition.X < _triggerX)
                return false;

            _x = CurrentStage.CameraPosition.X + SpawnScreenX;
            _y = _spawnY << 8;
            UpdatePosition();
            return true;
        }

        public override void Move(CVGameTime gameTime)
        {
            // flying_capsule_routine_00 runs the frame after it is created: it puts the capsule at the left edge, with no movement.
            // flying_capsule_routine_01 starts moving and drawing it the frame after that.
            if (_frames == 1)
            {
                _x = CurrentStage.CameraPosition.X + AppearX;
                _y = (_spawnY + StartDepth) << 8;
                _velocityY = 0;
            }
            else if (_frames > 1)
            {
                Tick();
            }

            if (_frames < FirstDrawnFrame)
                _frames++;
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
            CurrentStage.ActiveEnemies.Add(new PlayerItem(_content, origin, CurrentStage, _itemType, _itemSheet));
            base.Die(gameTime);
        }

        protected override void UpdateAnimations(CVGameTime gametime)
        {
            // Do nothing; this sprite is not animated.
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            if (_frames < FirstDrawnFrame)
                return;

            var destination = new Rectangle((int)ScreenPosition.X, (int)ScreenPosition.Y, SpriteSheets.CellWidth, SpriteSheets.CellHeight);
            var source = new Rectangle(SpriteSheets.CapsuleFrame * SpriteSheets.CellWidth, 0, SpriteSheets.CellWidth, SpriteSheets.CellHeight);
            spriteBatch.Draw(_sheet, destination, source, Color.White);

            base.Draw(spriteBatch);
        }
    }
}
