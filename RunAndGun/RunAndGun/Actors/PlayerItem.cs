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
    /// The ROM's weapon item (weapon_item_routine_*) that a capsule or weapon box drops. It is thrown up and to the right, falls
    /// back down, bounces off the screen's edges and walls, and lands on the first floor it finds. Its movement is counted in 60Hz
    /// frames, in the ROM's 8.8 fixed point.
    /// </summary>
    class PlayerItem : Enemy
    {
        // weapon_item_init_vel_tbl for horizontal levels: up 3 pixels per frame and right half a pixel per frame.
        private const double Frame = 1000.0 / 60;
        private const int LaunchVelocityY = -0x300, LaunchVelocityX = 0x80, Gravity = 0x10;
        // The item lands when it is 8 pixels above the floor.
        private const int FloorProbe = 8, LandingDrop = 10;
        // set_outdoor_weapon_item_vel and the bounce rules of weapon_item_routine_01.
        private const int RemoveLeft = 8, BounceLeft = 0x18, BounceRight = 0xE8, WallProbe = 10, FloorMinimumY = 0x20, ScreenHeight = 256, LastCollisionRow = 0xE0;
        // The engine's Y is the ROM's minus 16; the ROM's constants below are in its own.
        private const int RomYShift = 16;
        private const int FalconPaletteFrames = 8;

        // The ROM's weapons in order, as exported by the capsules and weapon boxes.
        private static readonly string[] Weapons = { "Rapid", "Machine", "Flame", "Spread", "Laser", "Barrier", "Falcon" };
        private static readonly Vector2 SpriteOrigin = new Vector2(SpriteSheets.OriginX, SpriteSheets.OriginY);
        // The sprites are 24x16 around the origin.
        private static readonly Rectangle Box = new Rectangle(-12, -8, 24, 16);

        private readonly Texture2D _sheet;
        private readonly int _frame;
        private readonly bool _flashes;

        private double _elapsed;
        private int _ticks;
        private int _x, _y;
        private int _velocityX = LaunchVelocityX, _velocityY = LaunchVelocityY;
        private bool _landed;

        public string ItemType { get; }
        public PlayerGun Gun { get; }

        // The position is the ROM's: the item's origin, which is the center of its sprite.
        public PlayerItem(ContentManager content, Vector2 position, Stage stage, string itemType, string itemSheet)
            : base(content, position, stage, itemType)
        {
            ItemType = itemType;
            _frame = Array.IndexOf(Weapons, itemType);
            if (_frame < 0)
                throw new ArgumentException("Unknown weapon item " + itemType);
            _flashes = itemType == "Falcon";

            if (!RomData.TryLoadSprite(content, itemSheet, out _sheet))
                throw new InvalidOperationException("The weapon items need the ROM-generated " + itemSheet);

            _x = (int)position.X << 8;
            _y = (int)position.Y << 8;
            UpdatePosition();

            ExplosionSound = GameSounds.ItemPickup;
            CollisionIsHazardous = false;
            VulnerableToBullets = false;

            // The other weapons are not implemented yet, so picking them up does nothing to the player.
            switch (itemType)
            {
                case "Machine":
                    Gun = new PlayerGun();
                    Gun.Initialize(content, GunType.MachineGun);
                    break;
                case "Rapid":
                    Gun = new PlayerGun();
                    Gun.GunType = GunType.Rapid;
                    break;
                case "Spread":
                    Gun = new PlayerGun();
                    Gun.Initialize(content, GunType.Spread);
                    break;
                case "Flame":
                    Gun = new PlayerGun();
                    Gun.Initialize(content, GunType.Flame);
                    break;
                case "Laser":
                    Gun = new PlayerGun();
                    Gun.Initialize(content, GunType.Laser);
                    break;
            }
        }

        private Vector2 Origin
        {
            get { return new Vector2(_x >> 8, _y >> 8); }
        }

        public override Vector2 RomOrigin { get { return Origin; } }

        public override int RomCollisionCode { get { return RomPlayerBoxes.Item; } }

        private void UpdatePosition()
        {
            WorldPosition = Origin - SpriteOrigin;
        }

        public override Rectangle BoundingBox(Vector2 proposedPosition)
        {
            return new Rectangle((int)proposedPosition.X + SpriteSheets.OriginX + Box.Left, (int)proposedPosition.Y + SpriteSheets.OriginY + Box.Top, Box.Width, Box.Height);
        }

        public override void ApplyPhysics(CVGameTime gameTime)
        {
            // the item moves on its own.
        }

        public override void Move(CVGameTime gameTime)
        {
            _elapsed += gameTime.ElapsedGameTime.TotalMilliseconds;
            while (_elapsed >= Frame && Active)
            {
                _elapsed -= Frame;
                Tick();
            }
            UpdatePosition();
        }

        // One 60Hz frame of weapon_item_routine_01 (flying and falling) or weapon_item_routine_02 (landed).
        private void Tick()
        {
            _ticks++;

            // set_outdoor_weapon_item_vel: the item stays where it is in the world, and is removed when it leaves the screen.
            _x += _velocityX;
            _y += _velocityY;
            if ((_x >> 8) - CurrentStage.CameraPosition.X < RemoveLeft || RomY >= ScreenHeight)
            {
                Active = false;
                return;
            }

            if (_landed)
            {
                if (!GroundBelow())
                    _landed = false;
                return;
            }

            // The ROM does not look for floors while the item rises (its fast velocity byte is negative) or is above the top of the screen.
            if (RomY >= FloorMinimumY && _velocityY >> 8 >= 0 && GroundBelow())
            {
                // add_a_with_vert_scroll_to_enemy_y_pos: the item snaps to the top of its 16 pixel row and then sinks 10 pixels.
                _y = ((RomY & ~0x0F) + LandingDrop - RomYShift) << 8;
                _velocityX = 0;
                _velocityY = 0;
                _landed = true;
                return;
            }

            float screenX = (_x >> 8) - CurrentStage.CameraPosition.X;
            if (_velocityX < 0)
            {
                if (screenX < BounceLeft || SolidAt(-WallProbe))
                    _velocityX = -_velocityX;
            }
            else if (screenX >= BounceRight || SolidAt(WallProbe))
            {
                _velocityX = -_velocityX;
            }
            _velocityY += Gravity;
        }

        // The ROM's screen Y, which is 16 pixels below the engine's.
        private int RomY
        {
            get { return (_y >> 8) + RomYShift; }
        }

        // The ROM's background collision at an engine position: any code but empty.
        private int CollisionAt(int x, int y)
        {
            return CurrentStage.GetRomCollisionCode(x, y);
        }

        private bool GroundBelow()
        {
            // The ROM has no collision data past the last row of the screen.
            if (RomY + FloorProbe >= LastCollisionRow)
                return false;
            return CollisionAt(_x >> 8, (_y >> 8) + FloorProbe) != Stage.RomEmpty;
        }

        // Only the levels that ask for it (not the Jungle) turn an item back at a wall.
        private bool SolidAt(int offsetX)
        {
            if (!CurrentStage.ItemsCollideWithWalls)
                return false;
            return CollisionAt((_x >> 8) + offsetX, Math.Max(_y >> 8, 0)) == Stage.RomSolid;
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            // The ROM hides the item while it is above the top of the screen.
            if (RomY < 0)
                return;

            int frame = _flashes ? SpriteSheets.FalconFrame + ((_ticks / FalconPaletteFrames) % SpriteSheets.FalconPalettes) : _frame;
            var destination = new Rectangle((int)ScreenPosition.X, (int)ScreenPosition.Y, SpriteSheets.CellWidth, SpriteSheets.CellHeight);
            var source = new Rectangle(frame * SpriteSheets.CellWidth, 0, SpriteSheets.CellWidth, SpriteSheets.CellHeight);
            spriteBatch.Draw(_sheet, destination, source, Color.White);

            base.Draw(spriteBatch);
        }

        protected override void UpdateAnimations(CVGameTime gameTime)
        {
            // do nothing.
        }

        // Picking up an item does not explode it.
        public override void Die(CVGameTime gameTime)
        {
            RomAudio.PlayEffect(ExplosionSound);
            Active = false;
        }
    }
}
