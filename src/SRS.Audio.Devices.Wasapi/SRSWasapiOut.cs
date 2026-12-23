using System;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace SRS.Audio.Devices.Wasapi;

/// <summary>
///     Support for playback using Wasapi
/// </summary>
internal class SRSWasapiOut : IWavePlayer, IWavePosition
{
    private readonly bool _isUsingEventSync;
    private readonly MMDevice _mmDevice;
    private readonly AudioClientShareMode _shareMode;
    private readonly SynchronizationContext _syncContext;
    private AudioClient _audioClient;
    private int _bufferFrameCount;
    private int _bytesPerFrame;
    private bool _dmoResamplerNeeded;
    private EventWaitHandle _frameEventWaitHandle;
    private int _latencyMilliseconds;
    private volatile PlaybackState _playbackState;
    private Thread _playThread;
    private byte[] _readBuffer;
    private AudioRenderClient _renderClient;
    private IWaveProvider _sourceProvider;
    private bool _windowsN;

    /// <summary>
    ///     WASAPI Out shared mode, defauult
    /// </summary>
    public SRSWasapiOut() :
        this(GetDefaultAudioEndpoint(), AudioClientShareMode.Shared, true, 200)
    {
    }

    /// <summary>
    ///     WASAPI Out using default audio endpoint
    /// </summary>
    /// <param name="shareMode">ShareMode - shared or exclusive</param>
    /// <param name="latency">Desired latency in milliseconds</param>
    public SRSWasapiOut(AudioClientShareMode shareMode, int latency) :
        this(GetDefaultAudioEndpoint(), shareMode, true, latency)
    {
    }

    /// <summary>
    ///     WASAPI Out using default audio endpoint
    /// </summary>
    /// <param name="shareMode">ShareMode - shared or exclusive</param>
    /// <param name="useEventSync">true if sync is done with event. false use sleep.</param>
    /// <param name="latency">Desired latency in milliseconds</param>
    public SRSWasapiOut(AudioClientShareMode shareMode, bool useEventSync, int latency) :
        this(GetDefaultAudioEndpoint(), shareMode, useEventSync, latency)
    {
    }

    /// <summary>
    ///     Creates a new WASAPI Output
    /// </summary>
    /// <param name="device">Device to use</param>
    /// <param name="shareMode"></param>
    /// <param name="useEventSync">true if sync is done with event. false use sleep.</param>
    /// <param name="latency">Desired latency in milliseconds</param>
    public SRSWasapiOut(MMDevice device, AudioClientShareMode shareMode, bool useEventSync, int latency)
    {
        _audioClient = device.AudioClient;
        _mmDevice = device;
        _shareMode = shareMode;
        _isUsingEventSync = useEventSync;
        _latencyMilliseconds = latency;
        _syncContext = SynchronizationContext.Current;
        OutputWaveFormat = _audioClient.MixFormat; // allow the user to query the default format for shared mode streams
    }

    public SRSWasapiOut(MMDevice device, AudioClientShareMode shareMode, bool useEventSync, int latency, bool windowsN)
        : this(device, shareMode, useEventSync, latency)
    {
        _windowsN = windowsN;
    }

    /// <summary>
    ///     Playback Stopped
    /// </summary>
    public event EventHandler<StoppedEventArgs> PlaybackStopped;

    /// <summary>
    ///     Gets a <see cref="Wave.WaveFormat" /> instance indicating the format the hardware is using.
    /// </summary>
    public WaveFormat OutputWaveFormat { get; private set; }

    #region IDisposable Members

    /// <summary>
    ///     Dispose
    /// </summary>
    public void Dispose()
    {
        if (_audioClient != null)
        {
            Stop();

            _audioClient.Dispose();
            _audioClient = null;
            _renderClient = null;
        }
    }

    #endregion

    /// <summary>
    ///     Gets the current position in bytes from the wave output device.
    ///     (n.b. this is not the same thing as the position within your reader
    ///     stream)
    /// </summary>
    /// <returns>Position in bytes</returns>
    public long GetPosition()
    {
        if (_playbackState == PlaybackState.Stopped) return 0;
        return (long)_audioClient.AudioClockClient.AdjustedPosition;
    }

    public static MMDevice GetDefaultAudioEndpoint()
    {
        if (Environment.OSVersion.Version.Major < 6)
            throw new NotSupportedException("WASAPI supported only on Windows Vista and above");
        var enumerator = new MMDeviceEnumerator();
        return enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console);
    }

    private void PlayThread()
    {
        ResamplerDmoStream resamplerDmoStream = null;
        var playbackProvider = _sourceProvider;
        Exception exception = null;
        WdlResamplingSampleProvider resamplerWdlStream = null;
        try
        {
            if (_dmoResamplerNeeded)
            {
                if (!_windowsN)
                {
                    resamplerDmoStream = new ResamplerDmoStream(_sourceProvider, OutputWaveFormat);
                    playbackProvider = resamplerDmoStream;
                }
                else
                {
                    resamplerWdlStream = new WdlResamplingSampleProvider(_sourceProvider.ToSampleProvider(),
                        OutputWaveFormat.SampleRate);
                    playbackProvider = resamplerWdlStream.ToWaveProvider();
                }
            }

            // fill a whole buffer
            _bufferFrameCount = _audioClient.BufferSize;
            _bytesPerFrame = OutputWaveFormat.Channels * OutputWaveFormat.BitsPerSample / 8;
            _readBuffer = new byte[_bufferFrameCount * _bytesPerFrame];
            FillBuffer(playbackProvider, _bufferFrameCount);

            // Create WaitHandle for sync
            var waitHandles = new WaitHandle[] { _frameEventWaitHandle };

            _audioClient.Start();

            while (_playbackState != PlaybackState.Stopped)
            {
                // If using Event Sync, Wait for notification from AudioClient or Sleep half latency
                var indexHandle = 0;
                if (_isUsingEventSync)
                    indexHandle = WaitHandle.WaitAny(waitHandles, 3 * _latencyMilliseconds, false);
                else
                    Thread.Sleep(_latencyMilliseconds / 2);

                // If still playing and notification is ok
                if (_playbackState == PlaybackState.Playing && indexHandle != WaitHandle.WaitTimeout)
                {
                    // See how much buffer space is available.
                    int numFramesPadding;
                    if (_isUsingEventSync)
                        // In exclusive mode, always ask the max = bufferFrameCount = audioClient.BufferSize
                        numFramesPadding = _shareMode == AudioClientShareMode.Shared ? _audioClient.CurrentPadding : 0;
                    else
                        numFramesPadding = _audioClient.CurrentPadding;
                    var numFramesAvailable = _bufferFrameCount - numFramesPadding;
                    if (numFramesAvailable > 10) // see https://naudio.codeplex.com/workitem/16363
                        FillBuffer(playbackProvider, numFramesAvailable);
                }
                else if (indexHandle == WaitHandle.WaitTimeout)
                {
                    // a device that is gone doesn't signal any more. This throws then
                    _ = _audioClient.CurrentPadding;
                }
            }

            Thread.Sleep(_latencyMilliseconds / 2);
            _audioClient.Stop();
            if (_playbackState == PlaybackState.Stopped) _audioClient.Reset();
        }
        catch (Exception e)
        {
            exception = e;
        }
        finally
        {
            if (resamplerDmoStream != null) resamplerDmoStream.Dispose();
            RaisePlaybackStopped(exception);
        }
    }

    private void RaisePlaybackStopped(Exception e)
    {
        var handler = PlaybackStopped;
        if (handler != null)
        {
            if (_syncContext == null)
                handler(this, new StoppedEventArgs(e));
            else
                _syncContext.Post(state => handler(this, new StoppedEventArgs(e)), null);
        }
    }

    private void FillBuffer(IWaveProvider playbackProvider, int frameCount)
    {
        var buffer = _renderClient.GetBuffer(frameCount);
        var readLength = frameCount * _bytesPerFrame;
        var read = playbackProvider.Read(_readBuffer, 0, readLength);
        if (read == 0) _playbackState = PlaybackState.Stopped;
        Marshal.Copy(_readBuffer, 0, buffer, read);
        var actualFrameCount = read / _bytesPerFrame;
        /*if (actualFrameCount != frameCount)
        {
            Debug.WriteLine(String.Format("WASAPI wanted {0} frames, supplied {1}", frameCount, actualFrameCount ));
        }*/
        _renderClient.ReleaseBuffer(actualFrameCount, AudioClientBufferFlags.None);
    }

    private WaveFormat GetFallbackFormat()
    {
        var correctSampleRateFormat = _audioClient.MixFormat;
        /*WaveFormat.CreateIeeeFloatWaveFormat(
        audioClient.MixFormat.SampleRate,
        audioClient.MixFormat.Channels);*/

        if (!_audioClient.IsFormatSupported(_shareMode, correctSampleRateFormat))
        {
            // Iterate from Worst to Best Format
            WaveFormatExtensible[] bestToWorstFormats =
            {
                new(
                    OutputWaveFormat.SampleRate, 32,
                    OutputWaveFormat.Channels),
                new(
                    OutputWaveFormat.SampleRate, 24,
                    OutputWaveFormat.Channels),
                new(
                    OutputWaveFormat.SampleRate, 16,
                    OutputWaveFormat.Channels)
            };

            // Check from best Format to worst format ( Float32, Int24, Int16 )
            for (var i = 0; i < bestToWorstFormats.Length; i++)
            {
                correctSampleRateFormat = bestToWorstFormats[i];
                if (_audioClient.IsFormatSupported(_shareMode, correctSampleRateFormat)) break;
                correctSampleRateFormat = null;
            }

            // If still null, then test on the PCM16, 2 channels
            if (correctSampleRateFormat == null)
            {
                // Last Last Last Chance (Thanks WASAPI)
                correctSampleRateFormat = new WaveFormatExtensible(OutputWaveFormat.SampleRate, 16, 2);
                if (!_audioClient.IsFormatSupported(_shareMode, correctSampleRateFormat))
                    throw new NotSupportedException("Can't find a supported format to use");
            }
        }

        return correctSampleRateFormat;
    }

    #region IWavePlayer Members

    /// <summary>
    ///     Begin Playback
    /// </summary>
    public void Play()
    {
        if (_playbackState != PlaybackState.Playing)
        {
            if (_playbackState == PlaybackState.Stopped)
            {
                _playThread = new Thread(PlayThread);
                _playbackState = PlaybackState.Playing;
                _playThread.Start();
            }
            else
            {
                _playbackState = PlaybackState.Playing;
            }
        }
    }

    /// <summary>
    ///     Stop playback and flush buffers
    /// </summary>
    public void Stop()
    {
        if (_playbackState != PlaybackState.Stopped)
        {
            _playbackState = PlaybackState.Stopped;
            _playThread.Join();
            _playThread = null;
        }
    }

    /// <summary>
    ///     Stop playback without flushing buffers
    /// </summary>
    public void Pause()
    {
        if (_playbackState == PlaybackState.Playing) _playbackState = PlaybackState.Paused;
    }

    /// <summary>
    ///     Initialize for playing the specified wave stream
    /// </summary>
    /// <param name="waveProvider">IWaveProvider to play</param>
    public void Init(IWaveProvider waveProvider)
    {
        long latencyRefTimes = _latencyMilliseconds * 10000;
        OutputWaveFormat = waveProvider.WaveFormat;
        // first attempt uses the WaveFormat from the WaveStream
        WaveFormatExtensible closestSampleRateFormat;
        if (!_audioClient.IsFormatSupported(_shareMode, OutputWaveFormat, out closestSampleRateFormat))
        {
            // Use closesSampleRateFormat (in sharedMode, it equals usualy to the audioClient.MixFormat)
            // See documentation : http://msdn.microsoft.com/en-us/library/ms678737(VS.85).aspx 
            // They say : "In shared mode, the audio engine always supports the mix format"
            // The MixFormat is more likely to be a WaveFormatExtensible.
            if (closestSampleRateFormat == null)
                OutputWaveFormat = GetFallbackFormat();
            else
                OutputWaveFormat = closestSampleRateFormat;

            if (!_windowsN)
                try
                {
                    // just check that we can make it.
                    using (new ResamplerDmoStream(waveProvider, OutputWaveFormat))
                    {
                    }
                }
                catch (Exception)
                {
                    // On Windows 10 some poorly coded drivers return a bad format in to closestSampleRateFormat
                    // In that case, try and fallback as if it provided no closest (e.g. force trying the mix format)
                    OutputWaveFormat = GetFallbackFormat();
                    try
                    {
                        using (new ResamplerDmoStream(waveProvider, OutputWaveFormat))
                        {
                        }
                    }
                    catch (Exception)
                    {
                        //still something wrong - assume windows N and DMO is broken in some way
                        _windowsN = true;
                    }
                }

            _dmoResamplerNeeded = true;
        }
        else
        {
            _dmoResamplerNeeded = false;
        }

        _sourceProvider = waveProvider;

        // If using EventSync, setup is specific with shareMode
        if (_isUsingEventSync)
        {
            // Init Shared or Exclusive
            if (_shareMode == AudioClientShareMode.Shared)
            {
                // With EventCallBack and Shared, both latencies must be set to 0 (update - not sure this is true anymore)
                // 
                _audioClient.Initialize(_shareMode, AudioClientStreamFlags.EventCallback, latencyRefTimes, 0,
                    OutputWaveFormat, Guid.Empty);

                // Windows 10 returns 0 from stream latency, resulting in maxing out CPU usage later
                var streamLatency = _audioClient.StreamLatency;
                if (streamLatency != 0)
                    // Get back the effective latency from AudioClient
                    _latencyMilliseconds = (int)(streamLatency / 10000);
            }
            else
            {
                // With EventCallBack and Exclusive, both latencies must equals
                _audioClient.Initialize(_shareMode, AudioClientStreamFlags.EventCallback, latencyRefTimes,
                    latencyRefTimes,
                    OutputWaveFormat, Guid.Empty);
            }

            // Create the Wait Event Handle
            _frameEventWaitHandle = new EventWaitHandle(false, EventResetMode.AutoReset);
            _audioClient.SetEventHandle(_frameEventWaitHandle.SafeWaitHandle.DangerousGetHandle());
        }
        else
        {
            // Normal setup for both sharedMode
            _audioClient.Initialize(_shareMode, AudioClientStreamFlags.None, latencyRefTimes, 0,
                OutputWaveFormat, Guid.Empty);
        }

        // Get the RenderClient
        _renderClient = _audioClient.AudioRenderClient;
    }

    /// <summary>
    ///     Playback State
    /// </summary>
    public PlaybackState PlaybackState => _playbackState;

    /// <summary>
    ///     Volume
    /// </summary>
    public float Volume
    {
        get => 1;
        set
        {
            // if (value < 0) throw new ArgumentOutOfRangeException("value", "Volume must be between 0.0 and 1.0");
            // if (value > 1) throw new ArgumentOutOfRangeException("value", "Volume must be between 0.0 and 1.0");
            // mmDevice.AudioEndpointVolume.MasterVolumeLevelScalar = value;
        }
    }

    /// <summary>
    ///     Retrieve the AudioStreamVolume object for this audio stream
    /// </summary>
    /// <remarks>
    ///     This returns the AudioStreamVolume object ONLY for shared audio streams.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     This is thrown when an exclusive audio stream is being used.
    /// </exception>
    public AudioStreamVolume AudioStreamVolume
    {
        get
        {
            if (_shareMode == AudioClientShareMode.Exclusive)
                throw new InvalidOperationException("AudioStreamVolume is ONLY supported for shared audio streams.");
            return _audioClient.AudioStreamVolume;
        }
    }

    #endregion
}