using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using RunAndGun.Animations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace RunAndGun.GameObjects
{
    public enum GunType { Standard, MachineGun, Rapid, Spread };
    public class PlayerGun
    {
        public GunType GunType { get; set; }
        private double _recoilTimeRemaining;

        Texture2D _bulletSheet;
        private int _soundProjectileHit;
        private int _soundGunshot;

        public bool Automatic {get; set; }
        public bool Rapid { get; set; }

        public PlayerGun()
        {
            GunType = GunType.Standard;
            _recoilTimeRemaining = 0;
        }
        public void Initialize(ContentManager content, GunType gunType)
        {
            GunType = gunType;
            Automatic = false;

            switch (GunType)
            {
                case GunType.Standard:
                    _soundGunshot = GameSounds.StandardGunshot;
                    break;
                case GunType.Spread:
                    _soundGunshot = GameSounds.SpreadGunshot;
                    break;
                case GunType.MachineGun:
                    _soundGunshot = GameSounds.MachineGunshot;
                    Automatic = true;
                    break;
            }

            _bulletSheet = RomPlayerBullets.Load(content);
            _soundProjectileHit = GameSounds.ProjectileHit;
        }
        public double RecoilTimeRemaining
        {
            get { return _recoilTimeRemaining; }
            set { _recoilTimeRemaining = value; }
        }
        public List<Projectile> Fire(Vector2 gunBarrelLocation, int gunAngle, Stage currentStage)
        {
            if (_recoilTimeRemaining <= 0)
            {
                switch (GunType)
                {
                    default:
                        _recoilTimeRemaining = 0.15;
                        break;
                }
            }

            if (Rapid)
                _recoilTimeRemaining /= 2;

            RomAudio.PlayEffect(_soundGunshot);

            var projectiles = new List<Projectile>();
            switch (GunType)
            {
                case GunType.Standard:
                case GunType.MachineGun:
                    projectiles.Add(CreateBullet(gunBarrelLocation, gunAngle, currentStage));
                    break;
                case GunType.Spread:
                    int spreadAngle = 15;
                    projectiles.Add(CreateBullet(gunBarrelLocation, gunAngle, currentStage));
                    projectiles.Add(CreateBullet(gunBarrelLocation, gunAngle - spreadAngle < 0 ? 360 + gunAngle - spreadAngle : gunAngle - spreadAngle, currentStage));
                    projectiles.Add(CreateBullet(gunBarrelLocation, gunAngle + spreadAngle > 360 ? gunAngle + spreadAngle - 360 : gunAngle + spreadAngle, currentStage));
                    break;
            }

            return projectiles;
        }
        private Projectile CreateBullet(Vector2 position, int angle, Stage currentStage)
        {
            var projectile = new Projectile();
            RomPlayerBullets.InitializeBullet(projectile, GunType, _bulletSheet, position, angle, currentStage, _soundProjectileHit, 3f);
            return projectile;
        }

        public void Update(CVGameTime gameTime)
        {
            if (_recoilTimeRemaining > 0)
            {
                _recoilTimeRemaining -= (float)gameTime.ElapsedGameTime.TotalSeconds;
                if (_recoilTimeRemaining < 0)
                {
                    _recoilTimeRemaining = 0;
                }
            }
        }
    }
}
