using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.Wave;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;

/// <summary>
///     Microphones and speakers through miniaudio, on Windows and Linux. On Windows devices have the same ids as in
///     WasapiBackend. The default device follows the choice of the system while it is open.
/// </summary>
public sealed unsafe class MiniAudioBackend : IAudioBackend
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan Period = TimeSpan.FromMilliseconds(10);

    // never closed: a program has one backend for as long as it runs
    private readonly IntPtr _context;
    private readonly Lock _lock = new();

    public MiniAudioBackend()
    {
        Native.Check(Native.srs_audio_create(out _context), "No sound system");
    }

    public IReadOnlyList<AudioDevice> Inputs()
    {
        return List(1);
    }

    public IReadOnlyList<AudioDevice> Outputs()
    {
        return List(0);
    }

    public bool IsAvailable(string deviceId)
    {
        return Find(1).Concat(Find(0)).Any(device => device.Id == deviceId);
    }

    public IAudioStream OpenInput(string deviceId, int sampleRate, AudioCaptured captured)
    {
        // miniaudio's own choice for how many periods
        return new Stream(this, deviceId, sampleRate, 1, Period, 0, null, captured);
    }

    public IAudioStream OpenOutput(string deviceId, ISampleProvider source, TimeSpan buffer)
    {
        var periods = Math.Max(2, (int)Math.Round(buffer / Period));
        return new Stream(this, deviceId, source.WaveFormat.SampleRate, source.WaveFormat.Channels, buffer / periods,
            periods, source, null);
    }

    private List<AudioDevice> List(int microphones)
    {
        var devices = Find(microphones);
        foreach (var device in devices)
            Logger.Info($"Audio {(microphones == 1 ? "Input" : "Output")} - {device.Name} {device.Id}");
        return devices;
    }

    private List<AudioDevice> Find(int microphones)
    {
        var devices = new List<AudioDevice>();
        var handle = GCHandle.Alloc(devices);
        try
        {
            lock (_lock)
            {
                Native.Check(
                    Native.srs_audio_list(_context, microphones, &OnFound, GCHandle.ToIntPtr(handle)),
                    "Can't list the sound devices");
            }
        }
        finally
        {
            handle.Free();
        }

        return devices;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnFound(IntPtr user, byte* id, byte* name)
    {
        ((List<AudioDevice>)GCHandle.FromIntPtr(user).Target)!.Add(new AudioDevice(
            Marshal.PtrToStringUTF8((IntPtr)id), Marshal.PtrToStringUTF8((IntPtr)name)));
    }

    private sealed class Stream : IAudioStream
    {
        private readonly AudioCaptured _captured;
        private readonly int _channels;
        private readonly ISampleProvider _source;
        private readonly IntPtr _stream;
        private readonly Lock _close = new();
        private volatile bool _closed;
        private int _failed;
        private GCHandle _handle;
        private float[] _samples;

        public Stream(MiniAudioBackend backend, string deviceId, int rate, int channels, TimeSpan period, int periods,
            ISampleProvider source, AudioCaptured captured)
        {
            _source = source;
            _captured = captured;
            _channels = channels;
            // more than a device asks for at once, so that the callback has no need to allocate
            _samples = source == null ? [] : new float[rate * channels / 5];
            _handle = GCHandle.Alloc(this);
            try
            {
                lock (backend._lock)
                {
                    Native.Check(Native.srs_audio_open(backend._context, source == null ? 1 : 0, deviceId, (uint)rate,
                            (uint)channels, (uint)(rate * period.TotalSeconds), (uint)periods, &OnData, &OnStopped,
                            GCHandle.ToIntPtr(_handle), out _stream),
                        source == null ? "Can't open the microphone" : "Can't open the speakers");
                }
            }
            catch
            {
                _handle.Free();
                throw;
            }
        }

        public event Action<Exception> Failed;

        public void Start()
        {
            Native.Check(Native.srs_audio_start(_stream), "Can't start the sound device");
        }

        public void Dispose()
        {
            lock (_close)
            {
                if (_closed) return;
                _closed = true;
                // waits for the callbacks
                Native.srs_audio_close(_stream);
                _handle.Free();
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static void OnData(IntPtr user, void* sound, uint frames)
        {
            var stream = (Stream)GCHandle.FromIntPtr(user).Target!;
            try
            {
                if (stream._source == null)
                {
                    if (stream._failed == 0) stream._captured(new ReadOnlySpan<short>(sound, (int)frames));
                }
                else
                {
                    stream.Play(new Span<float>(sound, (int)frames * stream._channels));
                }
            }
            catch (Exception ex)
            {
                // must not get into native code
                stream.Fail(ex);
            }
        }

        private void Play(Span<float> sound)
        {
            sound.Clear();
            if (_failed != 0) return;

            if (_samples.Length < sound.Length) _samples = new float[sound.Length];
            var read = _source.Read(_samples, 0, sound.Length);
            _samples.AsSpan(0, read).CopyTo(sound);
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static void OnStopped(IntPtr user)
        {
            var stream = (Stream)GCHandle.FromIntPtr(user).Target!;
            if (!stream._closed) stream.Fail(new InvalidOperationException("The device is gone"));
        }

        /// <summary>Not on the thread of the device: whoever is told may close it, which waits for that thread.</summary>
        private void Fail(Exception ex)
        {
            if (Interlocked.Exchange(ref _failed, 1) != 0) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                if (_closed) return;
                Logger.Error(ex, _source == null ? "Recording Stopped" : "Playback stopped");
                Failed?.Invoke(ex);
            });
        }
    }
}