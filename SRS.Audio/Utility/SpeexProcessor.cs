using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility.Speex;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using System;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility
{
    /// <summary>
    ///     Noise suppression for the microphone, with the player's settings. It delays the sound by 10 ms, or not at all
    ///     while it is off.
    /// </summary>
    public sealed class SpeexProcessor : IDisposable
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private readonly ISettingsStore<ClientSettings> store;
        private ClientSettings applied;
        private Preprocessor speex;

        public SpeexProcessor(ISettingsStore<ClientSettings> store, int sampleRate)
        {
            this.store = store;
            try
            {
                // Speex holds back one frame, so a frame of 40 ms would be a delay of 40 ms. It is made for 10 to 20 ms
                speex = new Preprocessor(sampleRate / 100, sampleRate) { AutomaticGainControl = false };
            }
            catch (DllNotFoundException ex)
            {
                // we only ship it for Windows
                Logger.Warn(ex, "No noise suppression: speexdsp is missing");
            }
        }

        public void Dispose()
        {
            speex?.Dispose();
            speex = null;
        }

        /// <param name="sound">Any multiple of 10 ms.</param>
        public void Process(ArraySegment<short> sound)
        {
            if (speex == null) return;

            ApplySettings();
            if (!applied.Denoise) return;

            for (var at = 0; at + speex.FrameSize <= sound.Count; at += speex.FrameSize)
                speex.Process(sound.Slice(at, speex.FrameSize));
        }

        private void ApplySettings()
        {
            // settings never change in place, so the same object means there is nothing to do
            var settings = store.Current;
            if (ReferenceEquals(settings, applied)) return;
            applied = settings;

            if (settings.Denoise != speex.Denoise) speex.Denoise = settings.Denoise;
            if (settings.DenoiseAttenuation != speex.DenoiseAttenuation)
                speex.DenoiseAttenuation = settings.DenoiseAttenuation;
        }
    }
}