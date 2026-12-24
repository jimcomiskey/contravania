// Projectile.cs
//Using declarations
using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Audio;
using RunAndGun.Actors;
using System.Collections.Generic;
using RunAndGun.Animations;

namespace RunAndGun.GameObjects
{
    public class Projectile
    {
        // Image representing the Projectile
        //public Texture2D Texture;
        private Animation _image = null;                
        
        public virtual Animation Image()
        {
            return _image;            
        }
        private int _soundProjectileHit;
        private Stage _currentStage;

        // Position of the Projectile relative to the upper left side of the screen
        public Vector2 WorldPosition;
        public Vector2 ScreenPosition
        {
            get { return WorldPosition - _currentStage.CameraPosition; }
        }

        // State of the Projectile
        public bool Active;

        // The amount of damage the projectile can inflict to an enemy
        public int Damage;

        public Vector2 Velocity;
        private float _projectileSpeed = 3.5f;

        public const int DefaultDamage = 2;

        // Frames the projectile waits before its first move (the ROM's player bullets spend their first frame being set up).
        public int DelayFrames;

        // The laser's segments wait out their delay unseen and unable to hit anything (the ROM's bullet routine 0 draws no sprite and
        // takes part in no collision test).
        public bool HiddenWhileDelayed;
        public bool Armed { get { return !(HiddenWhileDelayed && DelayFrames > 0); } }

        // When set, the projectile ends once its screen position leaves this area instead of the screen's edges.
        public Rectangle? ActiveArea;

        // Lobbed projectiles (such as the boss's bombs) fall with this acceleration (pixels per frame, each frame) and
        // burst when they reach ExplodeScreenY; they are allowed to arc above the top of the screen.
        public float Gravity;
        public float ExplodeScreenY = float.MaxValue;
        public Action<Projectile> Exploded;

        
        // The size of the area that hurts, when it is not the size of the image.
        public Point HitSize;

        // The ROM's collision box code of the bullet, for the test against the player.
        public int RomCollisionCode = RomPlayerBoxes.Bullet;

        public int Width()
        {
            return HitSize.X > 0 ? HitSize.X : Image().FrameWidth;
            
        }

        public int Height()
        {
            return HitSize.Y > 0 ? HitSize.Y : Image().FrameHeight;            
        }


        //public void Initialize(Texture2D texture, SoundEffect hitsound, Vector2 position, int angle, Stage stage, float p_projectileSpeed)
        //{

        //    double radians = (Math.PI / 180) * angle;

            
        //    //Image = new Animation();

        //    //Texture = texture;
        //    ImageTexture = texture;
        //    soundProjectileHit = hitsound;
        //    currentStage = stage;
        //    WorldPosition = position;

        //    //Image.Initialize(texture, position, 3, 10, Color.White, 1, true, currentStage);

        //    Velocity = new Vector2((float)Math.Sin(radians), -(float)Math.Cos(radians)) * p_projectileSpeed;
        //    projectileSpeed = p_projectileSpeed;

        //    Active = true;

        //    Damage = 2;
        //}
        public void Initialize(Animation animation, int hitsound, Vector2 position, int angle, Stage stage, float p_projectileSpeed)
        {

            double radians = (Math.PI / 180) * angle;

            Initialize(animation, hitsound, position, new Vector2((float)Math.Sin(radians), -(float)Math.Cos(radians)) * p_projectileSpeed, stage);
        }

        public void Initialize(Animation animation, int hitsound, Vector2 position, Vector2 velocity, Stage stage)
        {
            _image = animation;
            _soundProjectileHit = hitsound;
            _currentStage = stage;
            WorldPosition = position;

            Velocity = velocity;
            _projectileSpeed = velocity.Length();

            Active = true;

            Damage = DefaultDamage;
        }
        public void PlayHitSound()
        {
            RomAudio.PlayEffect(_soundProjectileHit);
        }
        //public void Initialize(Texture2D texture, Vector2 position, Player player, Stage stage)
        //{
        //    Image = new Animation();
            
        //    //Texture = texture;
        //    currentStage = stage;
        //    WorldPosition = position;

        //    Image.Initialize(texture, position, 3, 10, Color.White, 1, true, currentStage);

        //    if (player.gunDirection == Player.GunDirection.StraightUp)
        //        Velocity = new Vector2(0, -projectileSpeed);
        //    else if (player.gunDirection == Player.GunDirection.StraightDown)
        //        Velocity = new Vector2(0, projectileSpeed);
        //    else
        //    {
        //        int directionFactor;
        //        if (player.playerDirection == Player.PlayerDirection.Right)
        //            directionFactor = 1;
        //        else
        //            directionFactor = -1;

        //        switch (player.gunDirection)
        //        {
        //            case Player.GunDirection.High:
        //                Velocity = new Vector2(projectileSpeed * directionFactor, -((projectileSpeed * 2) / 3));
        //                break;
        //            case Player.GunDirection.Low:
        //                Velocity = new Vector2(projectileSpeed * directionFactor, ((projectileSpeed * 2) / 3));
        //                break;
        //            default:
        //                Velocity = new Vector2(projectileSpeed * directionFactor, 0);
        //                break;
        //        }
        //    }

            
        //    Active = true;

        //    Damage = 2;

        //}

        // One frame of movement.
        protected virtual void Move()
        {
            Velocity.Y += Gravity;
            WorldPosition += Velocity;
        }

        public void Update(CVGameTime gameTime, Vector2 cameraPosition)
        {
            if (DelayFrames > 0)
            {
                DelayFrames--;
                return;
            }

            Move();

            Image().Update(gameTime);
            Image().WorldPosition = WorldPosition;
            //if (Direction == Player.GunDirection.Right)
            //    Position.X += projectileMoveSpeed;
            //else if (Direction == Player.GunDirection.Left)
            //    Position.X -= projectileMoveSpeed;

            if (ScreenPosition.Y >= ExplodeScreenY)
            {
                Active = false;
                if (Exploded != null)
                    Exploded(this);
                return;
            }

            if (ActiveArea.HasValue)
            {
                var pixel = new Point((int)Math.Floor(ScreenPosition.X), (int)Math.Floor(ScreenPosition.Y));
                if (!ActiveArea.Value.Contains(pixel))
                    Active = false;
                return;
            }

            // Deactivate the bullet if it goes out of screen
            bool aboveScreen = ScreenPosition.Y < 0 && Gravity == 0;
            if (ScreenPosition.X < 0 || aboveScreen || ScreenPosition.X > Game.iScreenModelWidth || ScreenPosition.Y > Game.iScreenModelHeight)
                Active = false;            
        }

        public void Draw(SpriteBatch spriteBatch, Vector2 cameraPosition)
        {
            if (!Armed)
                return;
            Image().Draw(spriteBatch, Player.PlayerDirection.Right, 1);            
        }
    }
}
