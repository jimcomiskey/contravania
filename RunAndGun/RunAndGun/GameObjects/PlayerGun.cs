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
    public enum GunType { Standard, MachineGun, Rapid, Spread, Flame };
    public class PlayerGun
    {
        public GunType GunType { get; set; }

        // The ROM keeps ten bullet slots per player. A new bullet takes the first free slot among the first few: four for the
        // standard gun, six for the machine gun, ten for the spread gun (create_bullet_max_*).
        private const int SlotCount = 10, StandardSlots = 4, MachineGunSlots = 6;
        private const int SpreadBulletsPerShot = 5;
        private readonly Projectile[] _slots = new Projectile[SlotCount];

        // PLAYER_M_WEAPON_FIRE_TIME: the machine gun's frame count and burst count (high nibble) between shots.
        private int _machineGunFireTime;

        private static readonly List<Projectile> NoBullets = new List<Projectile>();

        Texture2D _bulletSheet;
        private int _soundProjectileHit;
        private int _soundGunshot;

        public bool Rapid { get; set; }

        public PlayerGun()
        {
            GunType = GunType.Standard;
        }
        public void Initialize(ContentManager content, GunType gunType)
        {
            GunType = gunType;

            switch (GunType)
            {
                case GunType.Standard:
                    _soundGunshot = GameSounds.StandardGunshot;
                    break;
                case GunType.Spread:
                    _soundGunshot = GameSounds.SpreadGunshot;
                    break;
                case GunType.Flame:
                    _soundGunshot = GameSounds.FlameGunshot;
                    break;
                case GunType.MachineGun:
                    _soundGunshot = GameSounds.MachineGunshot;
                    break;
            }

            _bulletSheet = RomPlayerBullets.Load(content);
            _soundProjectileHit = GameSounds.ProjectileHit;
        }

        /// <summary>Keeps the bullets the player's previous gun still has in the air and its fire timing, as the ROM does when the weapon changes.</summary>
        public void TakeOver(PlayerGun previous)
        {
            Array.Copy(previous._slots, _slots, SlotCount);
            _machineGunFireTime = previous._machineGunFireTime;
        }

        /// <summary>
        /// Runs the ROM's check_player_fire for one frame and returns the bullets it makes. The standard and spread guns fire when the
        /// button goes down, the machine gun while it is held.
        /// </summary>
        /// <param name="aim">The ROM's aim code (see RomPlayer.AimCode).</param>
        public List<Projectile> Update(bool buttonDown, bool buttonPressed, Vector2 gunBarrelLocation, int aim, Stage currentStage)
        {
            bool machineGun = GunType == GunType.MachineGun;
            if (!(machineGun ? buttonDown : buttonPressed))
            {
                // Waiting for the button lets the machine gun fire again straight away.
                int low = _machineGunFireTime & 0x0F;
                _machineGunFireTime = low < 7 ? low + 1 : low;
                return NoBullets;
            }

            var projectiles = new List<Projectile>();
            switch (GunType)
            {
                case GunType.Standard:
                    AddBullet(projectiles, StandardSlots, gunBarrelLocation, RomPlayerBullets.Velocity(Rapid, aim), currentStage);
                    break;
                case GunType.MachineGun:
                    if (MachineGunIsReady())
                    {
                        if (!AddBullet(projectiles, MachineGunSlots, gunBarrelLocation, RomPlayerBullets.Velocity(Rapid, aim), currentStage))
                            _machineGunFireTime = 7;
                    }
                    break;
                case GunType.Flame:
                    AddBullet(projectiles, StandardSlots, gunBarrelLocation, RomPlayerBullets.FlameVelocity(Rapid, aim), currentStage, aim);
                    break;
                case GunType.Spread:
                    for (int i = 0; i < SpreadBulletsPerShot; i++)
                    {
                        if (!AddBullet(projectiles, SlotCount, gunBarrelLocation, RomPlayerBullets.SpreadVelocity(Rapid, aim, i), currentStage))
                            break;
                    }
                    break;
            }

            if (projectiles.Count > 0)
                RomAudio.PlayEffect(_soundGunshot);

            return projectiles;
        }

        // gen_m_bullet_if_delay_met: shots come every 8 frames; after the sixth of a burst the gun waits 15 frames.
        private bool MachineGunIsReady()
        {
            _machineGunFireTime++;
            int delay = _machineGunFireTime >= 0x60 ? 0x0F : 0x08;
            if ((_machineGunFireTime & 0x0F) < delay)
                return false;

            int next = _machineGunFireTime + 0x10;
            _machineGunFireTime = (next >= 0x70 ? 0 : next) & 0xF0;
            return true;
        }

        private bool AddBullet(List<Projectile> projectiles, int slotCount, Vector2 position, Vector2 velocity, Stage currentStage, int aim = 0)
        {
            for (int i = 0; i < slotCount; i++)
            {
                if (_slots[i] != null && _slots[i].Active)
                    continue;

                Projectile projectile;
                if (GunType == GunType.Flame)
                {
                    var flame = new FlameProjectile();
                    RomPlayerBullets.InitializeBullet(flame, GunType, _bulletSheet, position, velocity, currentStage, _soundProjectileHit);
                    flame.StartSwirl(aim);
                    projectile = flame;
                }
                else
                {
                    projectile = new Projectile();
                    RomPlayerBullets.InitializeBullet(projectile, GunType, _bulletSheet, position, velocity, currentStage, _soundProjectileHit);
                }
                _slots[i] = projectile;
                projectiles.Add(projectile);
                return true;
            }
            return false;
        }
    }
}
