using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Recording;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using NLog;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio
{
    internal sealed class ClientEffectsRecorderTap : IRecorderTap, IDisposable
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private readonly AudioRecordingManager audioRecordingManager = AudioRecordingManager.Instance;

        public void Record(int radioId, string radioModel, IReadOnlyList<TransmissionFrame> frames, ReadOnlySpan<float> ambientNoise, ReadOnlySpan<float> selfNoise)
        {
            if (frames.Count == 0)
                return;

            try
            {
                var longestFrameLength = frames.Max((frame) => frame.Audio.Length);
                using var recorderBuffer = new PooledArray<float>(longestFrameLength);
                recorderBuffer.Span.Clear();

                // To maintain legacy behavior, recorder does not have tones added in.
                using var recordableFrames = audioRecordingManager.Filter(frames);
                // Always run so it stays coherent with the main pipeline.

                pipeline.ProcessSegments(recorderBuffer.Span, recordableFrames.Frames, ambientNoise, selfNoise, radioModel);
                if (recordableFrames.Frames.Count > 0)
                {
                    // Don't record if we have no recordable segments (we would only have statics, and legacy behavior was silence).
                    // Append client audio will filter based on whether recording is active or not.
                    audioRecordingManager.AppendClientAudio(recorderBuffer.Span, radioId);
                }
            }
            catch (Exception e)
            {
                logger.Warn(e, $"Error recording frames for {radioId}");
            }
        }

        private readonly ClientEffectsPipeline pipeline = new();
        private bool disposedValue;

        private void Dispose(bool disposing)
        {
            if (!disposedValue)
            {
                if (disposing)
                {
                    pipeline.Dispose();
                }

                disposedValue = true;
            }
        }

        public void Dispose()
        {
            // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }
}
