using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RunAndGun.Actors;
using RunAndGun.Animations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace RunAndGun.GameObjects
{
    public class EnemyGun
    {
        private Enemy _owner;
        private Texture2D _effectsSheet;
        public EnemyGun(Enemy owner, Texture2D effectsSheet)
        {
            _owner = owner;
            _effectsSheet = effectsSheet;
        }
        public void AddProjectile(Stage currentStage, Vector2 position, int angle, float projectileSpeed)
        {
            Projectile projectile = new Projectile();
            RomEffects.InitializeBullet(projectile, new Animation(), _effectsSheet, position, angle, currentStage, projectileSpeed);
            currentStage.EnemyProjectiles.Add(projectile);
        }
    }
}
