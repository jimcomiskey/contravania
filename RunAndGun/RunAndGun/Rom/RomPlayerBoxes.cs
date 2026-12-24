using Microsoft.Xna.Framework;
using System;

namespace RunAndGun
{
    /// <summary>
    /// How the ROM decides that an enemy, an enemy bullet or an item touches the player (check_players_collision). The player is a single point, his sprite
    /// origin, and the enemy carries a box around its own origin that depends on the enemy's collision code and on what the player is doing.
    /// </summary>
    static class RomPlayerBoxes
    {
        // Player states, the rows of the ROM's collision_box_codes tables.
        public const int InWater = 0, Jumping = 1, Crouching = 2, Standing = 3;

        // Enemy collision codes: running man and rifle man, regular bullet, weapon capsule and box, cannonball and the crouching running man.
        public const int Man = 0, Bullet = 1, Item = 2, Cannonball = 5, CrouchingMan = 0x0B;

        // The boxes of the codes used so far, as in the ROM tables: top, left, height and width relative to the enemy's origin.
        private static readonly int[][] Boxes =
        {
            // Man
            new[] { -0x0F, -0x09, 0x28, 0x12,   -0x16, -0x08, 0x1E, 0x10,   -0x0C, -0x0F, 0x0D, 0x1E,   -0x0D, -0x08, 0x24, 0x10 },
            // Bullet
            new[] { -0x02, -0x07, 0x14, 0x14,   -0x0A, -0x06, 0x0C, 0x0C,   -0x0D, -0x0C, 0x04, 0x18,   -0x10, -0x05, 0x1F, 0x0A },
            // Item
            new[] { -0x08, -0x0D, 0x1A, 0x1A,   -0x0F, -0x0B, 0x12, 0x16,   -0x14, -0x13, 0x10, 0x26,   -0x16, -0x0B, 0x2B, 0x16 },
            // Cannonball
            new[] { -0x03, -0x08, 0x10, 0x10,   -0x0B, -0x07, 0x0E, 0x0E,   -0x0F, -0x0E, 0x06, 0x1C,   -0x12, -0x07, 0x23, 0x0E },
            // CrouchingMan
            new[] { 0x08, -0x0F, 0x12, 0x1E,   0x00, -0x0E, 0x10, 0x1C,   -0x04, -0x15, 0x08, 0x2A,   -0x07, -0x0E, 0x25, 0x1C },
        };

        private static int Row(int collisionCode)
        {
            switch (collisionCode)
            {
                case Man: return 0;
                case Bullet: return 1;
                case Item: return 2;
                case Cannonball: return 3;
                case CrouchingMan: return 4;
                default: throw new NotSupportedException("The collision box of enemy code " + collisionCode + " has not been added yet.");
            }
        }

        /// <summary>The box a player's bullet is tested against (table 04), for the codes whose enemies don't export it with the stage.</summary>
        public static Rectangle BulletRegion(int collisionCode, Point enemyOrigin)
        {
            switch (collisionCode)
            {
                case Man: return new Rectangle(enemyOrigin.X - 0x0B, enemyOrigin.Y - 0x12, 0x16, 0x24);
                default: throw new NotSupportedException("The bullet box of enemy code " + collisionCode + " has not been added yet.");
            }
        }

        /// <summary>
        /// Whether a player's bullet, a single point, is inside a bullet box. The ROM subtracts with the carry clear (bullet_enemy_collision_test),
        /// so the box includes its bottom and right edge instead of its top and left ones.
        /// </summary>
        public static bool BulletInside(Rectangle box, Point bullet)
        {
            return bullet.X > box.Left && bullet.X <= box.Right && bullet.Y > box.Top && bullet.Y <= box.Bottom;
        }

        /// <summary>The area the player's origin has to be in to touch an enemy with the given origin and collision code.</summary>
        public static Rectangle Region(int playerState, int collisionCode, Point enemyOrigin)
        {
            int[] box = Boxes[Row(collisionCode)];
            int i = playerState * 4;
            return new Rectangle(enemyOrigin.X + box[i + 1], enemyOrigin.Y + box[i], box[i + 3], box[i + 2]);
        }

        /// <summary>Whether the player's origin is inside the box of an enemy with the given origin and collision code.</summary>
        public static bool Contains(int playerState, int collisionCode, Point player, Point enemyOrigin)
        {
            return Region(playerState, collisionCode, enemyOrigin).Contains(player);
        }
    }
}
