using Microsoft.Xna.Framework;
using System;

namespace RunAndGun.GameObjects
{
    /// <summary>
    /// The flame gun's bullet (player_f_bullet_routine_01): a center moves along the aim like any bullet, and the bullet itself circles
    /// that center once every 16 frames, clockwise when aimed right and counterclockwise when aimed left.
    /// </summary>
    public class FlameProjectile : Projectile
    {
        // The circle's radius is 15 pixels; its X offsets over 16 frames (f_bullet_outdoor_x_swirl_amt_tbl). The Y offsets are the same
        // circle a quarter of the way ahead.
        private static readonly int[] SwirlX = { -15, -14, -11, -6, 0, 6, 11, 14, 15, 14, 11, 6, 0, -6, -11, -14 };
        private const int SwirlFrames = 16, SwirlYAdvance = 4;

        // f_bullet_initialization_tbl, by aim code (see RomPlayer.AimCode): where the circle starts and where its center is from the
        // bullet's first position.
        private static readonly int[] StartTimer = { 0x0C, 0x0E, 0x00, 0x02, 0x00, 0x08, 0x06, 0x08, 0x0A, 0x0C, 0x0C, 0x04 };
        private static readonly Point[] CenterOffset =
        {
            new Point(0, -16), new Point(11, -11), new Point(16, 0), new Point(11, 11), new Point(16, 0), new Point(-16, 0),
            new Point(-11, 11), new Point(-16, 0), new Point(-11, -11), new Point(0, -16), new Point(0, -16), new Point(0, 16),
        };

        // The ROM's Y is 16 below the engine's, and its bullets are bytes.
        private const int RomYOffset = 16;

        private Vector2 _center;
        private int _timer;
        private int _timerStep;

        /// <summary>Places the circle's center for a bullet that starts at its WorldPosition, as f_bullet_outdoor_init_center does.</summary>
        public void StartSwirl(int aim)
        {
            _timer = StartTimer[aim];
            // Aimed left (and the unused code 10 aside) the bullet circles the other way.
            _timerStep = aim == 10 || aim < 5 ? 1 : -1;

            Point offset = CenterOffset[aim];
            _center = WorldPosition + new Vector2(offset.X, offset.Y);

            // The ROM drops a bullet whose center would be above or below the byte range of the screen.
            int romCenterY = (int)WorldPosition.Y + RomYOffset + offset.Y;
            if (romCenterY < 0 || romCenterY > 255)
                Active = false;
        }

        protected override void Move()
        {
            _center += Velocity;

            int step = _timer & (SwirlFrames - 1);
            WorldPosition = new Vector2(
                (float)Math.Floor(_center.X) + SwirlX[step],
                (float)Math.Floor(_center.Y) + SwirlX[(step - SwirlYAdvance) & (SwirlFrames - 1)]);
            _timer += _timerStep;
        }
    }
}
