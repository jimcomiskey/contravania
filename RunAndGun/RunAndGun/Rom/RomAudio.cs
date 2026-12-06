using System;
using Microsoft.Xna.Framework.Audio;
using RomExtractor.Core;

namespace RunAndGun
{
    /// <summary>
    /// Music and sound effects from the player's own Contra ROM. The game's sound driver runs live (see
    /// RomExtractor.Core.LiveSoundPlayer) and its output is streamed to the sound card in small buffers, so effects
    /// interrupt music the way they do on the console. Call Update every frame to keep the buffers filled.
    /// </summary>
    static class RomAudio
    {
        // One buffer is about one video frame of sound; keeping a few queued trades a little latency for safety against hitches.
        private const int SamplesPerBuffer = Apu.SampleRate / 60;
        private const int QueuedBuffers = 5;

        private static LiveSoundPlayer _player;
        private static DynamicSoundEffectInstance _output;
        private static readonly short[] _samples = new short[SamplesPerBuffer];
        private static readonly byte[] _bytes = new byte[SamplesPerBuffer * 2];
        private static bool _paused;

        /// <summary>True when ROM audio is ready to use; otherwise the game keeps playing its own content-pipeline audio.</summary>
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
            _paused = false;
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
            _output = null;
            _player = null;
            _paused = false;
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
            if (_player != null)
                _player.Play(soundId);
        }

        public static void Stop()
        {
            if (_player != null)
                _player.Stop();
        }

        public static void Pause()
        {
            if (_output == null || _paused)
                return;
            _output.Pause();
            _paused = true;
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

            while (_output.PendingBufferCount < QueuedBuffers)
            {
                _player.Read(_samples);
                Buffer.BlockCopy(_samples, 0, _bytes, 0, _bytes.Length);
                _output.SubmitBuffer(_bytes);
            }
        }
    }
}
