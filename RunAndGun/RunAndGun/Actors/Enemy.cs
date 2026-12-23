using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using RunAndGun.GameObjects;

namespace RunAndGun.Actors
{
    public abstract class Enemy : Actors.Actor
    {
        
        protected RunAndGun.Actors.Player.PlayerDirection direction;

        protected float EnemyMoveSpeed;

        protected int _health;

        public int Health
        {
            get { return _health; }            
        }
        public void SustainDamage(CVGameTime gameTime, int damage)
        {
            _health -= damage;
            if (_health <= 0)
            {
                Die(gameTime);
            }
        }

        public bool Active;        
        public bool CollisionIsHazardous = true;
        public bool VulnerableToBullets;
        public bool BulletProof;
        public bool IsDead;

        // Boxes are exported as "left,top,width,height" relative to the actor's sprite origin.
        protected static Rectangle ParseBox(string value)
        {
            int[] v = value.Split(',').Select(int.Parse).ToArray();
            return new Rectangle(v[0], v[1], v[2], v[3]);
        }

        public Enemy(ContentManager content, Vector2 position, Stage stage, string enemytype)
        {
            Name = enemytype;
            Active = true;
            _health = 1;            
            VulnerableToBullets = true;
            direction = Player.PlayerDirection.Left;
            EnemyMoveSpeed = 0.0f;

            WorldPosition = position;
            CurrentStage = stage;            
        }
        

        protected abstract void UpdateAnimations(CVGameTime gameTime);

        public void Update(CVGameTime gameTime)
        {
            
            UpdateAnimations(gameTime);

            Move(gameTime);

            ApplyPhysics(gameTime);

            // if enemy goes off-screen or health runs out, deactivate
            if (this.BoundingBox().Right < CurrentStage.CameraPosition.X || this.BoundingBox().Left > CurrentStage.CameraPosition.X + Game.iScreenModelWidth + (this.BoundingBox().X - this.WorldPosition.X))
            {   Active = false;                
            }
            else if (_health <= 0 && !IsDead)
            {
                Die(gameTime);
            }

        }
        
        protected void ChangeDirection()
        {
            Velocity.X = -Velocity.X;

            if (Math.Abs((int)Velocity.X) > 0)
            {
                if (this.direction == Player.PlayerDirection.Right)
                    this.direction = Player.PlayerDirection.Left;
                else
                    this.direction = Player.PlayerDirection.Right;
            }
        }

        public override Rectangle BoundingBox()
        {
            return BoundingBox(this.WorldPosition);
        }
        public abstract Rectangle BoundingBox(Vector2 proposedPosition);        

        // The ROM's enemy position and collision box code, which decide whether the enemy touches the player.
        public virtual Vector2 RomOrigin
        {
            get { throw new NotSupportedException(GetType().Name + " has no ROM collision origin."); }
        }

        public virtual int RomCollisionCode
        {
            get { throw new NotSupportedException(GetType().Name + " has no ROM collision code."); }
        }

        // The ROM's bullet collision box (table 04 of collision_box_codes), which the player's bullets are tested against.
        // Enemies whose bounding box already is that box (the boss wall pieces and the capsule) need no override.
        public virtual Rectangle BulletBox()
        {
            return BoundingBox();
        }

        public virtual bool SpawnConditionsMet()
        {
            return this.BoundingBox().Intersects(CurrentStage.ScreenCoordinates());
        }
        
        // The top left of the explosion when the enemy dies.
        protected virtual Vector2 ExplosionPosition
        {
            get { return WorldPosition; }
        }

        public override void Die(CVGameTime gameTime)
        {
            Explode();
        }

        protected void Explode()
        {
            CurrentStage.AddExplosion(ExplosionPosition, this.ExplosionAnimation, this.ExplosionSound);
            Active = false;
        }
        
        public override int Width
        {
            get { return this.BoundingBox().Width; }
        }

    }
}
