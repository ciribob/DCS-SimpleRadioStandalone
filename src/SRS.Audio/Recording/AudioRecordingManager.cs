using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLog;
using SRS.Audio.Mixing;
using SRS.Protocol;

namespace SRS.Audio.Recording;

internal class AudioRecordingManager
{
    private const int MAX_BUFFER_SECONDS = 3;

    // TODO: should this be something more dynamic or in a more global scope?
    private const int MAX_RADIOS = 11;
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

    // full queues carry per-radio hydrated audio samples reconstructed from the raw data.
    private readonly List<AudioRecordingStreamHydrated> _clientFullQueues;

    // raw queues carry per-radio dehydrated audio samples.
    private readonly List<CircularFloatBuffer> _clientRawQueues;

    private readonly IClientAudioContext _context;
    private readonly List<AudioRecordingStreamHydrated> _playerFullQueues;
    private readonly List<CircularFloatBuffer> _playerRawQueues;
    private readonly List<AudioRecordingStream> _radioFullQueues;

    // TODO: drop in favor of AudioManager.OUTPUT_SAMPLE_RATE
    private int SampleRate { get; } = Constants.OUTPUT_SAMPLE_RATE;
    private int MaxSamples => SampleRate * MAX_BUFFER_SECONDS;

    private AudioRecordingWriterBase _audioRecordingWriter;
    private string _clientGuid; //player guid
    private volatile bool _stop;
    private Thread _thread;

    public AudioRecordingManager(IClientAudioContext context)
    {
        _context = context;
        _stop = true;

        _clientRawQueues = new List<CircularFloatBuffer>();
        _playerRawQueues = new List<CircularFloatBuffer>();
        _clientFullQueues = new List<AudioRecordingStreamHydrated>();
        _playerFullQueues = new List<AudioRecordingStreamHydrated>();
        _radioFullQueues = new List<AudioRecordingStream>();
    }

    private void ProcessQueues()
    {
        var timer = new Stopwatch();
        long tickTime;

        var isRecording = false;

        var clientBuffer = new float[MaxSamples];
        var playerBuffer = new float[MaxSamples];

        timer.Start();

        // wait until we have some audio to record. avoids a bunch of dead air at recording start.
        while (!_stop && !isRecording)
        {
            tickTime = timer.ElapsedMilliseconds;

            Thread.Sleep(500);

            // if we're recording audio, check to see if any mixdown queue has data. if so,
            // start recording. if we're not recording, just run this thread doing nothing.
            for (var i = 0; i < MAX_RADIOS; i++)
                if (_playerRawQueues[i].Count > 0 || _clientRawQueues[i].Count > 0)
                {
                    for (var j = 0; j < MAX_RADIOS; j++)
                    {
                        _clientFullQueues[j].StartRecording(tickTime);
                        _playerFullQueues[j].StartRecording(tickTime);
                    }

                    isRecording = true;
                    break;
                }
        }

        _logger.Info("Transmission recording started.");

        // record audio. pull samples from the raw queues and hydrate them in the full queues.
        // once we've swept through all the queues, update the output file(s) as necessary.
        // the processing occurs at a beat rate, or tick, of ~500ms. in each tick, we pull all
        // samples that have arrived from the user of the manager, inject dead air as needed,
        // and stream available audio to the recording files.
        //
        // the algorithm assumes that, to first order, the dead air is reflected in intervals
        // between writes to the raw queues (by AppendPlayerAudio() and AppendClientAudio()
        // methods). that is, raw queue writes for clips separated by, say, 2s of dead air will
        // be roughly 2s apart. this should naturally happen as long as the rest of the client
        // is providing audio as it occurs and not buffering.
        //
        // this assumption can be lifted by tracking more detailed timing information on when
        // groups of samples in the queue appear in the "real" audio stream in addition to the
        // samples themselves.
        while (!_stop && isRecording)
        {
            try
            {
                Collect();
                _audioRecordingWriter.ProcessAudio();
            }
            catch (Exception ex)
            {
                _logger.Error($"Recording process failed: {ex}");
            }

            Thread.Sleep(500);
        }

        _logger.Info("Transmission recording ended, draining audio.");

        // drain audio. will spin for a bit to let everyone catch their breath. _stop should
        // prevent any additional samples from coming in. pad out all the full queues to have
        // the same number of samples. the shutdown of _audioRecordingWriter will drain this
        // to any recording files.

        Thread.Sleep(500);
        if (isRecording) Collect(); // what came after the last look

        var maxSamples = int.MinValue;
        var minSamples = int.MaxValue;
        for (var i = 0; i < MAX_RADIOS; i++)
        {
            var samples = _playerFullQueues[i].Count();
            maxSamples = Math.Max(maxSamples, samples);
            minSamples = Math.Min(minSamples, samples);

            samples = _clientFullQueues[i].Count();
            maxSamples = Math.Max(maxSamples, samples);
            minSamples = Math.Min(minSamples, samples);
        }

        var fillBuf = new float[maxSamples - minSamples];
        for (var i = 0; i < MAX_RADIOS; i++)
        {
            _playerFullQueues[i].Write(fillBuf, maxSamples - _playerFullQueues[i].Count());
            _clientFullQueues[i].Write(fillBuf, maxSamples - _clientFullQueues[i].Count());
        }

        timer.Stop();

        _logger.Info("Stop recording thread");
        return;

        void Collect()
        {
            tickTime = timer.ElapsedMilliseconds;
            for (var i = 0; i < MAX_RADIOS; i++)
            {
                var playerAudioLength = _playerRawQueues[i].Read(playerBuffer);
                _playerFullQueues[i].WriteRawSamples(tickTime, playerBuffer, playerAudioLength);

                var clientAudioLength = _clientRawQueues[i].Read(clientBuffer);
                _clientFullQueues[i].WriteRawSamples(tickTime, clientBuffer, clientAudioLength);
            }
        }
    }

    private AudioRecordingWriterBase CreateWriter()
    {
        // one file with a mix of all radios, or a file for each
        return _context.Recording.SingleFileMixdown
            ? CreateWriter([new AudioRecordingStreamMixer(_radioFullQueues, "-All")], SampleRate, MaxSamples)
            : CreateWriter(_radioFullQueues, SampleRate, MaxSamples);
    }

    private AudioRecordingWriterBase CreateWriter(IReadOnlyList<AudioRecordingStream> streams, int sampleRate, int maxSamples)
    {
        // one that this computer's libsndfile can't write
        var desired = _context.Recording.RecordingFormat;
        if (desired != "opus")
            try
            {
                return new AudioRecordingSoundFileWriter(streams, sampleRate, maxSamples, desired);
            }
            catch (Exception e)
            {
                _logger.Warn(e, $"Cannot setup recording for type {desired} - falling back to opus.");
            }

        return new AudioRecordingOpusWriter(streams, sampleRate, maxSamples);
    }

    public void Start(string clientGuid)
    {
        _clientGuid = clientGuid;
        if (!_context.Recording.RecordAudio)
        {
            _logger.Info("Transmission recording disabled");
            return;
        }

        _logger.Info("Transmission recording waiting for audio.");

        // clear out existing queue lists and rebuild them from scratch. queues include
        // dehydrated (w/o dead air) and hydrated (w/ dead air) per-radio sample queues for
        // client and player sources. also, set up a mixer to combine player and client
        // sources into a per-radio audio stream.

        _clientRawQueues.Clear();
        _playerRawQueues.Clear();
        _clientFullQueues.Clear();
        _playerFullQueues.Clear();
        _radioFullQueues.Clear();

        for (var i = 0; i < MAX_RADIOS; i++)
        {
            _clientRawQueues.Add(new CircularFloatBuffer(MaxSamples));
            _playerRawQueues.Add(new CircularFloatBuffer(MaxSamples));

            _clientFullQueues.Add(new AudioRecordingStreamHydrated(MaxSamples, $"{i}.c"));
            _playerFullQueues.Add(new AudioRecordingStreamHydrated(MaxSamples, $"{i}.p"));

            var streams = new List<AudioRecordingStream>
            {
                _clientFullQueues[i],
                _playerFullQueues[i]
            };
            _radioFullQueues.Add(new AudioRecordingStreamMixer(streams, $"-Radio-{i}"));
        }

        // a folder that can't be written to is no reason to lose the connection
        try
        {
            _audioRecordingWriter = CreateWriter();
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Can't record");
            return;
        }

        _stop = false;
        _thread = new Thread(Run);
        _thread.Start();
    }

    /// <summary>Not a background thread: the program doesn't end before the files are complete.</summary>
    private void Run()
    {
        try
        {
            ProcessQueues();
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Recording failed");
        }

        // nobody catches what goes wrong on this thread, and it would end the program
        try
        {
            _audioRecordingWriter.Stop();
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Could not complete the recording");
        }

        _logger.Info("Transmission recording stopped.");
    }

    /// <summary>Ends the recording, and waits a moment for the files.</summary>
    public void Stop()
    {
        _stop = true;
        _thread?.Join(2000);
    }

    /// <summary>Whether it is worth preparing sound for the recording.</summary>
    public bool IsRecording => !_stop && _context.Recording.RecordAudio;

    public void AppendPlayerAudio(ReadOnlySpan<float> audio, int radioId)
    {
        if (IsRecording) _playerRawQueues[radioId].Write(audio);
    }

    public void AppendClientAudio(ReadOnlySpan<float> audio, int radioId)
    {
        if (IsRecording) _clientRawQueues[radioId].Write(audio);
    }

    /// <summary>
    ///     What may be recorded. Players who don't want that become silence, or a tone: that is how long they talked.
    /// </summary>
    internal RecordableFrames Filter(IReadOnlyList<TransmissionFrame> frames)
    {
        var filtered = new RecordableFrames(frames.Count);
        try
        {
            foreach (var frame in frames)
            {
                if (!_context.TryGetClient(frame.OriginalClientGuid, out var client)) continue;

                // Assume that client intends to record their outgoing transmissions
                if (client.AllowRecord || frame.OriginalClientGuid == _clientGuid)
                {
                    filtered.Add(frame);
                    continue;
                }

                var replacement = new PooledArray<float>(frame.Audio.Length);
                if (_context.Recording.DisallowedAudioTone)
                    SampleMath.SineWaveOut(frame.Audio.Length, SampleRate, 0.25).CopyTo(replacement.Span);
                else
                    replacement.Span.Clear();
                filtered.AddOwned(new TransmissionFrame
                {
                    Guid = frame.Guid,
                    OriginalClientGuid = frame.OriginalClientGuid,
                    Receiver = frame.Receiver,
                    Audio = replacement
                });
            }

            return filtered;
        }
        catch
        {
            filtered.Dispose();
            throw;
        }
    }
}

internal sealed class RecordableFrames(int capacity) : IDisposable
{
    private readonly List<TransmissionFrame> _frames = new(capacity);
    private readonly List<TransmissionFrame> _owned = [];

    public IReadOnlyList<TransmissionFrame> Frames => _frames;

    public void Dispose()
    {
        foreach (var frame in _owned) frame.Dispose();
        _owned.Clear();
    }

    public void Add(TransmissionFrame frame)
    {
        _frames.Add(frame);
    }

    /// <summary>One that nobody else disposes.</summary>
    public void AddOwned(TransmissionFrame frame)
    {
        _owned.Add(frame);
        _frames.Add(frame);
    }
}
