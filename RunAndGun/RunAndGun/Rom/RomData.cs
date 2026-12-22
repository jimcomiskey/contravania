using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using RomExtractor.Core;

namespace RunAndGun
{
    /// <summary>
    /// Game data derived from the player's own Contra (USA) ROM. Nothing from the ROM is stored in the repository:
    /// on first launch the player is asked for the ROM, the stage data is generated into a per-user folder,
    /// and later launches reuse it (or regenerate it, see ReloadRomOnLaunch).
    ///
    /// Settings (appsettings.json, "Game" section; a false boolean is the same as leaving it out):
    ///   RomPath            Path to the ROM. When empty, the path remembered from the last run is used, else the player is asked.
    ///   ReloadRomOnLaunch  Regenerate the data from the ROM on every launch instead of only when it is missing or outdated.
    ///   RomDataPath        Where the generated data goes. Defaults to %LocalAppData%\Contravania\RomData.
    /// Supported ROM stages (see PlayerStartingLevel in Game.cs): 0 Jungle, 4 Snow Field.
    /// </summary>
    static class RomData
    {
        // Contravania stage id -> ROM stage name (RomExtractor.Core.StageData.Names).
        private static readonly Dictionary<string, string> RomStageNames = new Dictionary<string, string>
        {
            { "Contra1-1Jungle", "Jungle" },
            { "ContraRom4SnowField", "SnowField" }
        };

        // ROM stage number (PlayerStartingLevel) -> Contravania stage id.
        private static readonly Dictionary<int, string> LevelStageIds = new Dictionary<int, string>
        {
            { 0, "Contra1-1Jungle" },
            { 4, "ContraRom4SnowField" }
        };

        public static bool TryGetStageIdForLevel(int level, out string stageId)
        {
            return LevelStageIds.TryGetValue(level, out stageId);
        }

        private static byte[] _soundPrg;

        /// <summary>A PRG-sized array holding the ROM's sound driver and samples, or null when no ROM data is available.</summary>
        public static byte[] SoundPrg
        {
            get
            {
                if (_soundPrg == null && _manifest != null)
                {
                    byte[] banks = RomAssetGenerator.ReadSoundBanks(_directory);
                    if (banks != null)
                        _soundPrg = SoundDriver.ExpandBanks(banks);
                }
                return _soundPrg;
            }
        }

        /// <summary>The music the ROM starts for a stage (from the ROM's own level table). False when the stage is not a ROM stage.</summary>
        public static bool TryGetStageMusicId(string stageId, out int musicId)
        {
            musicId = 0;
            if (SoundPrg == null)
                return false;
            foreach (KeyValuePair<int, string> level in LevelStageIds)
            {
                if (level.Value == stageId)
                {
                    musicId = SoundDriver.LevelMusicId(SoundPrg, level.Key);
                    return true;
                }
            }
            return false;
        }
        private static string _directory;
        private static RomAssetGenerator.Manifest _manifest;

        /// <summary>Loads a sprite strip generated from the ROM (see RomExtractor.Core.SpriteSheets). False when no ROM data is available.</summary>
        public static bool TryLoadSprite(ContentManager content, string fileName, out Texture2D texture)
        {
            texture = null;
            string path = _manifest == null ? null : Path.Combine(_directory, fileName);
            if (path == null || !File.Exists(path))
                return false;

            GraphicsDevice device = ((IGraphicsDeviceService)content.ServiceProvider.GetService(typeof(IGraphicsDeviceService))).GraphicsDevice;
            using (FileStream stream = File.OpenRead(path))
                texture = Texture2D.FromStream(device, stream);
            return true;
        }

        public static bool TryGetStageTmxPath(string stageId, out string tmxPath)
        {
            tmxPath = null;
            if (_manifest != null &&
                RomStageNames.TryGetValue(stageId, out string romStageName) &&
                _manifest.Stages.TryGetValue(romStageName, out string tmxFile))
            {
                tmxPath = Path.Combine(_directory, tmxFile);
            }
            return tmxPath != null;
        }

        public static void Prepare(IDictionary<string, string> settings)
        {
            _manifest = null;
            _soundPrg = null;
            _directory = settings.TryGetValue("RomDataPath", out string configuredDirectory) && !string.IsNullOrWhiteSpace(configuredDirectory)
                ? configuredDirectory
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Contravania", "RomData");

            RomAssetGenerator.Manifest existing = RomAssetGenerator.ReadManifest(_directory);
            if (existing != null && !settings.ContainsKey("ReloadRomOnLaunch"))
            {
                Trace.TraceInformation("Using ROM data generated earlier in {0}", _directory);
                _manifest = existing;
                return;
            }

            settings.TryGetValue("RomPath", out string romPath);
            if (string.IsNullOrWhiteSpace(romPath) || !File.Exists(romPath))
            {
                string remembered = RomAssetGenerator.ReadRememberedRomPath(_directory);
                romPath = remembered != null && File.Exists(remembered) ? remembered : null;
            }

            while (true)
            {
                if (romPath == null)
                    romPath = AskForRom();
                if (romPath == null)
                    break;

                try
                {
                    _manifest = RomAssetGenerator.Generate(romPath, _directory);
                    Trace.TraceInformation("ROM data generated from {0} into {1}", romPath, _directory);
                    return;
                }
                catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException)
                {
                    Trace.TraceError("Could not generate ROM data from {0}: {1}", romPath, ex);
                    if (!RomDialogs.ShowRetryError("Could not read " + romPath + "\n\n" + ex.Message + "\n\nChoose another ROM?"))
                        break;
                    romPath = null;
                }
            }

            // No usable ROM: fall back to whatever was generated before, if it is still intact.
            _manifest = RomAssetGenerator.ReadManifest(_directory);
        }

        private static string AskForRom()
        {
            return RomDialogs.AskForRom(
                "Contravania builds its Contra stage data from your own copy of the Contra (USA) NES ROM. " +
                "Nothing from the ROM is stored in the game's files.\n\nSelect the ROM now?",
                "Select your Contra (USA) ROM");
        }
    }
}
