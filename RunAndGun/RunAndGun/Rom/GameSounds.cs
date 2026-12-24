namespace RunAndGun
{
    /// <summary>
    /// The IDs in the Contra ROM's sound table that the game plays for each of its sounds (see RomAudio).
    /// The ROM keeps music and effects in one table; these are the effect and jingle entries.
    /// </summary>
    static class GameSounds
    {
        /// <summary>No sound; passed where a sound is optional.</summary>
        public const int None = -1;

        public const int StandardGunshot = 0x0A;
        public const int SpreadGunshot = 0x12;
        public const int FlameGunshot = 0x10;
        public const int LaserGunshot = 0x0E;
        public const int MachineGunshot = 0x0C;
        public const int ProjectileHit = 0x16;

        public const int Explosion1 = 0x24;
        public const int Explosion2 = 0x24;
        public const int Explosion3 = 0x25;

        public const int ItemPickup = 0x1F;
        public const int PlayerLand = 0x03;
        public const int PlayerDeath = 0x52;

        public const int Pause = 0x54;
        public const int RedAlert = 0x1B;

        /// <summary>The stage-complete jingle.</summary>
        public const int Fanfare = 0x46;

        /// <summary>Plays when a boss is destroyed, before the stage-complete jingle.</summary>
        public const int BossDestroyed = 0x57;
    }
}
