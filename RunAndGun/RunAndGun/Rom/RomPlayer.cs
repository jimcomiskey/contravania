using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using RomExtractor.Core;
using RunAndGun.Helpers;
using System;
using System.Collections.Generic;

namespace RunAndGun
{
    /// <summary>
    /// The player, drawn from the ROM-generated player sheets (see RomExtractor.Core.SpriteSheets). Player 1 is the ROM's blue player
    /// and player 2 its red one; the other players are the blue one recolored.
    /// </summary>
    static class RomPlayer
    {
        private static readonly Dictionary<int, Texture2D> Sheets = new Dictionary<int, Texture2D>();

        public static Texture2D Load(ContentManager content, int playerId)
        {
            if (Sheets.TryGetValue(playerId, out Texture2D sheet) && !sheet.IsDisposed)
                return sheet;

            string fileName = SpriteSheets.PlayerFileName(playerId == 2 ? 1 : 0);
            if (!RomData.TryLoadSprite(content, fileName, out sheet))
                throw new InvalidOperationException("The player needs the ROM-generated " + fileName + ". Restart the game and select the ROM when asked.");
            if (playerId > 2)
                sheet = TextureHelper.SwapPlayerColor(sheet, playerId);
            Sheets[playerId] = sheet;
            return sheet;
        }

        /// <summary>
        /// Draws a frame of the sheet with the ROM's sprite origin at the given screen position. Frames below the origin can be cut off,
        /// which is how the ROM hides a player who is half sunk in water.
        /// </summary>
        public static void Draw(SpriteBatch spriteBatch, Texture2D sheet, int frame, Vector2 origin, bool flipHorizontally, bool cutBelowOrigin)
        {
            int height = cutBelowOrigin ? SpriteSheets.PlayerOriginY : SpriteSheets.PlayerCellHeight;
            var source = new Rectangle(frame * SpriteSheets.PlayerCellWidth, 0, SpriteSheets.PlayerCellWidth, height);
            var position = new Vector2((int)origin.X - SpriteSheets.PlayerOriginX, (int)origin.Y - SpriteSheets.PlayerOriginY);
            spriteBatch.Draw(sheet, position, source, Microsoft.Xna.Framework.Color.White, 0f, Vector2.Zero, 1f,
                flipHorizontally ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 1f);
        }

        // The ROM's bullet_initial_pos tables: where a bullet appears relative to the player's origin, by aim direction (up, up-right,
        // right, down-right, prone facing right, prone facing left, down-left, left, up-left, up facing left) and, in the air, for
        // aiming straight down as well.
        private static readonly Point[] GroundBulletOffsets =
        {
            new Point(5, -27), new Point(13, -16), new Point(16, -5), new Point(13, 6), new Point(16, 9),
            new Point(-16, 9), new Point(-13, 6), new Point(-16, -5), new Point(-13, -16), new Point(-5, -27),
        };

        private static readonly Point[] JumpBulletOffsets =
        {
            new Point(0, -16), new Point(15, -15), new Point(16, 0), new Point(15, 15), new Point(0, 16),
            new Point(0, 16), new Point(-15, 15), new Point(-16, 0), new Point(-15, -15), new Point(0, -16),
        };

        private static readonly Point JumpDownBulletOffset = new Point(0, 16);

        /// <summary>The ROM's aim code for a bullet fired straight down from the air (the ROM's table index 0x0B).</summary>
        public const int JumpDownAim = 11;

        /// <summary>
        /// The ROM's PLAYER_AIM_DIR: 0 up, 1 up-right, 2 right, 3 down-right, 4 prone facing right, 5 prone facing left, 6 down-left,
        /// 7 left, 8 up-left, 9 up facing left; or JumpDownAim for a bullet fired straight down in the air.
        /// </summary>
        public static int AimCode(bool jumping, bool facingLeft, bool prone, RomPlayerPose.Aim aim)
        {
            if (jumping && aim == RomPlayerPose.Aim.Down)
                return JumpDownAim;

            if (prone)
                return facingLeft ? 5 : 4;

            switch (aim)
            {
                case RomPlayerPose.Aim.Up: return facingLeft ? 9 : 0;
                case RomPlayerPose.Aim.High: return facingLeft ? 8 : 1;
                case RomPlayerPose.Aim.Low: return facingLeft ? 6 : 3;
                default: return facingLeft ? 7 : 2;
            }
        }

        public static Point BulletOffset(bool jumping, int aimCode)
        {
            if (aimCode == JumpDownAim)
                return JumpDownBulletOffset;

            return (jumping ? JumpBulletOffsets : GroundBulletOffsets)[aimCode];
        }
    }

    /// <summary>
    /// Chooses the player's frame the way the ROM does (set_player_sprite): once per game frame, from what the player is doing.
    /// </summary>
    class RomPlayerPose
    {
        public enum Aim { Neutral, Up, High, Low, Down }

        /// <summary>What the player is doing this frame.</summary>
        public struct State
        {
            public bool Dying;
            public bool FacingLeft;
            public bool OnGround;
            /// <summary>Curled up in a jump, or dropping in at the start of a life.</summary>
            public bool Jumping;
            public bool SpawnDrop;
            public bool OnWater;
            public bool Prone;
            public bool Walking;
            public Aim Aim;
        }

        // The ROM's frame tables, in sprite codes.
        private static readonly int[] WalkFrames = { 0x02, 0x03, 0x04, 0x05, 0x03, 0x06 };
        private static readonly int[] WalkRecoilFrames = { 0x0D, 0x0E, 0x0F, 0x0D, 0x0E, 0x0F };
        private static readonly int[] WalkUpFrames = { 0x10, 0x11, 0x12, 0x10, 0x11, 0x12 };
        private static readonly int[] WalkDownFrames = { 0x13, 0x14, 0x15, 0x13, 0x14, 0x15 };
        private static readonly int[] DeathFrames = { 0x0A, 0x0B, 0x0A, 0x0B, 0x0C };
        private const int Standing = 0x0F, StandingUp = 0x16, ProneFrame = 0x17, Puddle = 0x18, InWater = 0x19, ClimbingOutOfWater = 0x1A;
        private const int WaterUp = 0x1B, WaterHigh = 0x1C, WaterForward = 0x1D, Falling = 0x05, Splash = SpriteSheets.PlayerSplashCode;

        private const int WalkFrameTime = 8, JumpFrameTime = 5, DeathFrameTime = 8, WaterBobTime = 16;
        private const int SpawnDropJumpFrames = 2 * JumpFrameTime;
        private const int RecoilTime = 15, TorsoLoweredRecoil = 12;
        private const int EnterWaterTime = 16, SplashTime = 11, ExitWaterTime = 12, ClimbingOutTime = 5;

        /// <summary>Frames since the player was hit.</summary>
        public int DeathTime { get; private set; }

        public int RecoilFrames { get; private set; }

        /// <summary>The cell of the player sheet to draw.</summary>
        public int Frame { get; private set; }

        public bool FlipHorizontally { get; private set; }

        /// <summary>True when the ROM has the player's origin on the water line (16 pixels lower than on the ground).</summary>
        public bool OriginInWater { get; private set; }

        /// <summary>True for frames of which the part below the water line is hidden.</summary>
        public bool CutBelowOrigin { get; private set; }

        private bool _wasDying;
        private bool _wasJumping;
        private bool _wasOnWater;
        private int _walkTime;
        private int _jumpTime;
        private int _waterTime;
        private int _enterWater;
        private int _exitWater;

        public void StartRecoil()
        {
            RecoilFrames = RecoilTime;
        }

        public void Update(State state)
        {
            if (state.Dying)
                RecoilFrames = 0;
            else if (RecoilFrames > 0)
                RecoilFrames--;

            DeathTime = state.Dying ? (_wasDying ? DeathTime + 1 : 0) : 0;
            _wasDying = state.Dying;

            bool grounded = state.OnGround && !state.Jumping && !state.Dying;
            if (state.OnWater && !_wasOnWater)
            {
                _enterWater = EnterWaterTime;
                _exitWater = 0;
                _waterTime = 0;
            }
            else if (!state.OnWater && _wasOnWater)
            {
                _enterWater = 0;
                if (grounded)
                    _exitWater = ExitWaterTime;
            }
            _wasOnWater = state.OnWater;

            FlipHorizontally = state.FacingLeft;
            OriginInWater = false;
            CutBelowOrigin = false;

            int code;
            bool rotated = false;
            bool walked = false;
            bool lowered = RecoilFrames >= TorsoLoweredRecoil;

            if (state.Dying)
            {
                int step = Math.Min(DeathTime / DeathFrameTime, DeathFrames.Length - 1);
                if (step == DeathFrames.Length - 1 && !state.OnGround)
                    step--;
                code = DeathFrames[step];
                rotated = step == 2 || step == 3;
            }
            else if (state.Jumping)
            {
                if (!_wasJumping)
                    _jumpTime = state.SpawnDrop ? SpawnDropJumpFrames : 0;
                int step = (_jumpTime / JumpFrameTime) % 4;
                _jumpTime++;
                code = step % 2 == 0 ? 0x08 : 0x09;
                rotated = step >= 2;
            }
            else if (!state.OnGround)
            {
                code = Falling;
            }
            else if (_enterWater > 0)
            {
                code = _enterWater > SplashTime ? Falling : Splash;
                _enterWater--;
                OriginInWater = true;
                CutBelowOrigin = code == Falling;
            }
            else if (state.OnWater)
            {
                OriginInWater = true;
                if (state.Prone || state.Aim == Aim.Low)
                    code = Puddle;
                else if (RecoilFrames > 0)
                    code = state.Aim == Aim.Up ? WaterUp : state.Aim == Aim.High ? WaterHigh : WaterForward;
                else
                    code = InWater;
                lowered = lowered || (_waterTime / WaterBobTime) % 2 == 0;
                _waterTime++;
            }
            else if (_exitWater > 0)
            {
                code = _exitWater >= ClimbingOutTime ? ClimbingOutOfWater : Falling;
                _exitWater--;
                OriginInWater = true;
                CutBelowOrigin = true;
            }
            else if (state.Prone)
            {
                code = ProneFrame;
            }
            else if (state.Aim == Aim.Up)
            {
                code = StandingUp;
            }
            else if (state.Walking)
            {
                int[] frames = state.Aim == Aim.Low ? WalkDownFrames
                    : state.Aim == Aim.High ? WalkUpFrames
                    : RecoilFrames > 0 ? WalkRecoilFrames : WalkFrames;
                code = frames[(_walkTime / WalkFrameTime) % frames.Length];
                walked = true;
            }
            else
            {
                code = Standing;
            }

            _walkTime = walked ? _walkTime + 1 : 0;
            _wasJumping = state.Jumping && !state.Dying;

            Frame = SpriteSheets.PlayerFrame(code, rotated, lowered);
        }
    }
}
