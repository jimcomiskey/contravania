using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Audio;
using RomExtractor.Core;

namespace RunAndGun
{
    /// <summary>
    /// Music and sound effects from the player's own Contra ROM. The game's sound driver runs live (see
    /// RomExtractor.Core.LiveSoundPlayer) and its output is streamed to the sound card in small buffers, so effects
    /// interrupt music the way they do on the console. Call Update every frame to keep the buffers filled.
    /// Without ROM data (or with DoNotUseRomAudio) nothing here plays and effects are silent.
    /// </summary>
    static class RomAudio
    {
        // One buffer is about one video frame of sound; keeping a few queued trades a little latency for safety against hitches.
        private const int SamplesPerBuffer = Apu.SampleRate / 60;
        private const int QueuedBuffers = 5;

        private static LiveSoundPlayer _player;
        private static DynamicSoundEffectInstance _output;

        // While the game is paused the main sound is frozen, so the pause jingle is run by a second driver on its own output.
        private static LiveSoundPlayer _jinglePlayer;
        private static DynamicSoundEffectInstance _jingleOutput;
        private static bool _jinglePlaying;

        private static readonly short[] _samples = new short[SamplesPerBuffer];
        private static readonly byte[] _bytes = new byte[SamplesPerBuffer * 2];
        private static bool _paused;
        private static readonly Dictionary<int, double> _effectSeconds = new Dictionary<int, double>();

        /// <summary>True when ROM audio is ready to use.</summary>
        public static bool Available { get { return _player != null; } }

        public static bool IsPaused { get { return _paused; } }

        /// <summary>True while a requested sound (music or jingle) is still playing.</summary>
        public static bool IsPlaying { get { return _player != null && _player.Active; } }

        public static void Initialize()
        {
            Shutdown();

            byte[] prg = RomData.SoundPrg;
            if (prg == null)
                return;

            _player = new LiveSoundPlayer(prg);
            _output = new DynamicSoundEffectInstance(Apu.SampleRate, AudioChannels.Mono);
            _jinglePlayer = new LiveSoundPlayer(prg);
            _jingleOutput = new DynamicSoundEffectInstance(Apu.SampleRate, AudioChannels.Mono);
            _paused = false;
            _jinglePlaying = false;
            Update();
            _output.Play();
        }

        public static void Shutdown()
        {
            if (_output != null)
            {
                _output.Stop();
                _output.Dispose();
            }
            if (_jingleOutput != null)
            {
                _jingleOutput.Stop();
                _jingleOutput.Dispose();
            }
            _output = null;
            _jingleOutput = null;
            _player = null;
            _jinglePlayer = null;
            _paused = false;
            _jinglePlaying = false;
        }

        /// <summary>Starts a sound by its ID in the ROM's sound table, replacing whatever the music was doing.</summary>
        public static void PlayMusic(int soundId)
        {
            if (_player == null)
                return;
            _player.Stop();
            _player.Play(soundId);
            Resume();
        }

        /// <summary>Starts a sound that may interrupt the channels it needs while the rest keeps playing.</summary>
        public static void PlayEffect(int soundId)
        {
            if (_player != null && soundId >= 0)
                _player.Play(soundId);
        }

        public static void Stop()
        {
            if (_player != null)
                _player.Stop();
        }

        /// <summary>Freezes the sound immediately, optionally playing a jingle (such as the pause sound) while it is frozen.</summary>
        public static void Pause(int jingleId = GameSounds.None)
        {
            if (_output == null || _paused)
                return;
            _output.Pause();
            _paused = true;

            if (jingleId >= 0)
            {
                _jinglePlayer.Stop();
                _jinglePlayer.Play(jingleId);
                if (!_jinglePlaying)
                {
                    _jingleOutput.Play();
                    _jinglePlaying = true;
                }
            }
        }

        public static void Resume()
        {
            if (_output == null || !_paused)
                return;
            _output.Resume();
            _paused = false;
        }

        public static void Update()
        {
            if (_output == null)
                return;

            if (!_paused)
                Feed(_player, _output);

            if (_jinglePlaying)
            {
                if (_jinglePlayer.Active)
                {
                    Feed(_jinglePlayer, _jingleOutput);
                }
                else if (_jingleOutput.PendingBufferCount == 0)
                {
                    _jingleOutput.Stop();
                    _jinglePlaying = false;
                }
            }
        }

        private static void Feed(LiveSoundPlayer player, DynamicSoundEffectInstance output)
        {
            while (output.PendingBufferCount < QueuedBuffers)
            {
                player.Read(_samples);
                Buffer.BlockCopy(_samples, 0, _bytes, 0, _bytes.Length);
                output.SubmitBuffer(_bytes);
                if (!player.Active && output == _jingleOutput)
                    break;
            }
        }

        // How long a sound plays on its own, in seconds (0 without ROM audio). Measured once by running the driver for it.
        public static double EffectSeconds(int soundId)
        {
            if (_player == null)
                return 0;
            if (!_effectSeconds.TryGetValue(soundId, out double seconds))
            {
                SoundRecording recording = SoundDriver.Record(RomData.SoundPrg, soundId, 60 * 10);
                seconds = recording.FrameCount / 60.0;
                _effectSeconds[soundId] = seconds;
            }
            return seconds;
        }
    }
}
