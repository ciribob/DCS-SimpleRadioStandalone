using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.CoreAudioApi;
using NAudio.Effects;
using NAudio.Wave;
using NLog;
using System;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio
{
    internal sealed class CaptureProvider : IDisposable
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private readonly Channel<PooledArray<float>> _packetsInChannel = Channel.CreateUnbounded<PooledArray<float>>(new UnboundedChannelOptions()
        {
            SingleReader = true,
            SingleWriter = true,
        });

        private readonly Channel<PooledArray<float>> _packetsOutChannel = Channel.CreateUnbounded<PooledArray<float>>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true
        });

        private readonly float[] _bufferedInput = new float[Constants.MIC_SEGMENT_FRAMES];
        private int _bufferedCount = 0;

        public ChannelReader<PooledArray<float>> SamplePackets => _packetsOutChannel.Reader;

        private ChannelWriter<PooledArray<float>> SamplePacketsWriter => _packetsOutChannel.Writer;

        private readonly WasapiRecorder _wasapiRecorder;
        private NoiseSuppressionEffect _denoiser = new();

        public CaptureProvider(MMDevice device, WaveFormat format)
        {
            if (!WineDetector.IsRunningUnderWine())
            {
                try
                {
                    if (device != null)
                    {
                        device.AudioEndpointVolume.Mute = false;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex, "Failed to forcibly unmute: " + ex.Message);
                }
            }


            _wasapiRecorder = new WasapiRecorderBuilder()
                .WithDevice(device) // null is routed to default.
                .WithLowLatency()
                .WithCommunicationsMode()
                .WithSharedMode()
                .WithEventSync()
                .WithFormat(format)
                .Build();

            Logger.Info($"Recorder format: {_wasapiRecorder.WaveFormat}");
            _wasapiRecorder.DataAvailable += WasapiRecorderOnDataAvailable;
            _wasapiRecorder.RecordingStopped += WasapiRecorderOnRecordingStopped;

            _denoiser.Configure(_wasapiRecorder.WaveFormat);

            Task.Run(PreprocessAsync);
            _wasapiRecorder.StartRecording();
        }

        public void Dispose()
        {
            _wasapiRecorder.StopRecording();
            _wasapiRecorder.Dispose();

            GC.SuppressFinalize(this);
        }

        #region WASAPI Capture Event Handlers
        private void WasapiRecorderOnRecordingStopped(object sender, StoppedEventArgs e)
        {
            Logger.Error("Recording Stopped");
            _packetsInChannel.Writer.Complete();
        }

        private void WasapiRecorderOnDataAvailable(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
        {
            var asSamples = MemoryMarshal.Cast<byte, float>(buffer);

            // https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudiorenderclient-releasebuffer
            // Treat as pure silence, ignore the values in the packet.
            var forceSilence = (flags & AudioClientBufferFlags.Silent) != 0;
            // https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudiorenderclient-releasebuffer
            // We need to copy to an intermediate buffer, since the input one is RO.
            while (!asSamples.IsEmpty)
            {
                var samplesToCopy = Math.Min(_bufferedInput.Length - _bufferedCount, asSamples.Length);
                var destinationSpan = _bufferedInput.AsSpan(_bufferedCount, samplesToCopy);
                if (!forceSilence)
                {
                    asSamples.Slice(0, samplesToCopy).CopyTo(destinationSpan);
                }
                else
                {
                    destinationSpan.Clear();
                }

                _bufferedCount += samplesToCopy;
                if (_bufferedCount == _bufferedInput.Length)
                {
                    var pushed = new PooledArray<float>(_bufferedInput.Length);
                    _bufferedInput.AsSpan().CopyTo(pushed.Span);

                    // Send to internal preprocessing queue.
                    _packetsInChannel.Writer.TryWrite(pushed);
                    _bufferedCount = 0;
                }

                // Advance to the next slice to process.
                asSamples = asSamples.Slice(samplesToCopy);
            }
        }
        #endregion

        #region Preprocessing
        private async Task PreprocessAsync()
        {
            Logger.Info("Recording preprocessor starting.");
            var reader = _packetsInChannel.Reader;
            long lastSettingsRefresh = 0;
            var settingsRefreshInterval = TimeSpan.FromSeconds(5);
            await foreach (var incoming in reader.ReadAllAsync().ConfigureAwait(false))
            {
                // TODO: Should have a better flow to refresh settings.
                var now = DateTime.Now.Ticks;
                if (TimeSpan.FromTicks(now - lastSettingsRefresh) > settingsRefreshInterval)
                {
                    // preprocess (denoise, etc).
                    _denoiser.Bypass = !GlobalSettingsStore.Instance.GetClientSettingBool(GlobalSettingsKeys.Denoise);
                    lastSettingsRefresh = now;
                }
                
                _denoiser.Process(incoming.Span);
                // Push out to consumer
                await SamplePacketsWriter.WriteAsync(incoming).ConfigureAwait(false);
            }
            SamplePacketsWriter.Complete();
            Logger.Info("Recording preprocessor stopping.");
        }
        #endregion
    }
}
