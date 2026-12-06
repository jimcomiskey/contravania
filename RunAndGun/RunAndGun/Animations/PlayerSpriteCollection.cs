using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using RunAndGun.Actors;


namespace RunAndGun.Animations
{
    class PlayerSpriteCollection
    {

        public enum PlayerSpriteTypes
        {
            Underwater = 0,
            Wading = 1,
            GunHigh = 2,
            GunStraightUp = 3,
            GunLow = 4,
            GunNeutral = 5
        }
        public enum TurretSpriteTypes
        {
            Temporary = 0
        }
        

        // The image representing the collection of images used for animation
        Texture2D spriteStrip;

        // The number of frames that the animation contains
        int frameCount;

        // The color of the frame we will be displaying
        Color color;

        // The area of the image strip we want to display
        Rectangle sourceRect = new Rectangle();
        
        // The area where we want to display the image strip in the game
        Rectangle destinationRect = new Rectangle();

        // Width of a given frame
        public int FrameWidth
        { get { return spriteStrip.Width / frameCount; } }

        // Height of a given frame
        public int FrameHeight
        { get { return spriteStrip.Height; } }

        // Width of a given frame
        public Vector2 ScreenPosition;

        public void Initialize(Texture2D texture, Vector2 position,
            int frameCount, Color color, float scale)
        {
            this.color = color;
            ScreenPosition = position;
            spriteStrip = texture;            
            this.frameCount = frameCount;
            
        }
        
        // Draw the Animation Strip
        public void Draw(SpriteBatch spriteBatch, Player.PlayerDirection dir, float depth, PlayerSpriteTypes spriteType)
        {
            Draw(spriteBatch, dir, depth, spriteType, new Vector2(0, 0));
        }
        // The wading frame holds the body plus a bit of ripple; only its top rows (the body) are drawn.
        // The ripple animation (the underwater frame) is drawn below it and in front, so the lower body looks submerged.
        // The player's feet, and so the water surface, are 40px below the sprite origin.
        private const int WaterBodyOffset = 14;
        private const int WaterRippleOffset = 16;
        private const int WadingBodyRows = 24;

        public void Draw(SpriteBatch spriteBatch, Player.PlayerDirection dir, float depth, PlayerSpriteTypes spriteType, Vector2 offset)
        {
            if (spriteType == PlayerSpriteTypes.Wading)
            {
                Draw(spriteBatch, dir, depth, PlayerSpriteTypes.Wading, offset, WaterBodyOffset, WadingBodyRows);
                Draw(spriteBatch, dir, depth, PlayerSpriteTypes.Underwater, offset, WaterRippleOffset, FrameHeight);
                return;
            }

            int iYOffSet = spriteType == PlayerSpriteTypes.Underwater ? WaterRippleOffset : -4;

            Draw(spriteBatch, dir, depth, spriteType, offset, iYOffSet, FrameHeight);
        }

        public void DrawWaterGunPose(SpriteBatch spriteBatch, Player.PlayerDirection dir, float depth, PlayerSpriteTypes spriteType, Vector2 offset)
        {
            Draw(spriteBatch, dir, depth, spriteType, offset, WaterBodyOffset, FrameHeight);
        }

        private void Draw(SpriteBatch spriteBatch, Player.PlayerDirection dir, float depth, PlayerSpriteTypes spriteType, Vector2 offset, int verticalOffset, int height)
        {
            sourceRect = new Rectangle((int)spriteType * FrameWidth, 0, FrameWidth, height);
            destinationRect = new Rectangle((int)(ScreenPosition.X + offset.X), (int)(ScreenPosition.Y + verticalOffset + offset.Y), FrameWidth, height);

            if (dir == Player.PlayerDirection.Left)
            {
                spriteBatch.Draw(spriteStrip, destinationRect, sourceRect, color, 0, Vector2.Zero, SpriteEffects.FlipHorizontally, depth);
            }
            else
            {   
                spriteBatch.Draw(spriteStrip, destinationRect, sourceRect, color, 0, Vector2.Zero, SpriteEffects.None, depth);
            }            
        }        
        public void Draw(SpriteBatch spriteBatch, Player.PlayerDirection dir, float depth, int frameID)
        {
            sourceRect = new Rectangle((int)frameID * FrameWidth, 0, FrameWidth, FrameHeight);
            destinationRect = new Rectangle((int)ScreenPosition.X, (int)ScreenPosition.Y, FrameWidth, FrameHeight);
            
            spriteBatch.Draw(spriteStrip, destinationRect, sourceRect, color, 0, Vector2.Zero, dir == Player.PlayerDirection.Left ? SpriteEffects.None : SpriteEffects.FlipHorizontally, depth);
        }


    }
}
