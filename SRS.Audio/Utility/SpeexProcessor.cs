using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility.Speex;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using System;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility
{
    /// <summary>Noise suppression for the microphone, with the player's settings.</summary>
    public class SpeexProcessor : IDisposable
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private Preprocessor speex;
        private readonly ISettingsStore<ClientSettings> store;
        private ClientSettings applied;

        public SpeexProcessor(ISettingsStore<ClientSettings> store, int frameSize, int sampleRate)
        {
            this.store = store;
            try
            {
                speex = new Preprocessor(frameSize, sampleRate) { AutomaticGainControl = false };
            }
            catch (DllNotFoundException ex)
            {
                // we only ship it for Windows
                Logger.Warn(ex, "No noise suppression: speexdsp is missing");
            }
        }

        #region Disposable

        // https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/implementing-dispose#base-class-with-managed-resources
        private bool _isDisposed;

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_isDisposed)
            {
                _isDisposed = true;
                if (disposing)
                {
                    speex?.Dispose();
                    speex = null;
                }
            }
        }

        #endregion Disposable

        public void Process(ArraySegment<short> frame)
        {
            if (speex == null) return;

            ApplySettings();
            speex.Process(frame);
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