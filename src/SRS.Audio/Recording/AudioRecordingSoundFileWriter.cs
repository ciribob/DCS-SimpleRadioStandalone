using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NAudio.SoundFile;
using SRS.Protocol;

namespace SRS.Audio.Recording;

/// <summary>Records with libsndfile. It comes with SRS on Windows; elsewhere it is part of the system.</summary>
internal sealed class AudioRecordingSoundFileWriter : AudioRecordingWriterBase
{
    // of all it knows, those that are useful
    private static readonly Dictionary<string, SoundFileMajorFormat> Formats = new()
    {
        { "mp3", SoundFileMajorFormat.Mp3 },
        { "flac", SoundFileMajorFormat.Flac },
        { "ogg", SoundFileMajorFormat.OggVorbis }
    };

    private readonly string _extension;
    private readonly SoundFileMajorFormat _format;
    private readonly List<SoundFileWriter> _writers = [];

    public AudioRecordingSoundFileWriter(IReadOnlyList<AudioRecordingStream> streams, int sampleRate, int maxSamples,
        string extension) : base(streams, sampleRate, maxSamples)
    {
        if (!Formats.TryGetValue(extension, out _format)) throw new ArgumentException($"Unsupported type {extension}");
        if (!SoundFileCapabilities.IsFormatSupported(_format))
            throw new ArgumentException($"{extension} is not supported by this version of sndfile.");

        _extension = extension;
    }

    /// <summary>What this computer's version can write.</summary>
    public static IEnumerable<string> SupportedFormats()
    {
        foreach (var (extension, format) in Formats)
            if (IsSupported(format))
                yield return extension;
    }

    private static bool IsSupported(SoundFileMajorFormat format)
    {
        try
        {
            return SoundFileCapabilities.IsFormatSupported(format);
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "No libsndfile: only Opus recordings");
            return false;
        }
    }

    public override void Start()
    {
        // streams are stored in Recordings directory, named "<date>-<time><tag>.<extension>"
        var now = DateTime.Now;
        var date = string.Join("-", now.ToShortDateString().Split(Path.GetInvalidFileNameChars()));
        var time = string.Join("-", now.ToLongTimeString().Split(Path.GetInvalidFileNameChars()));
        for (var i = 0; i < Streams.Count; i++)
        {
            var tag = Streams[i].Tag ?? "";
            var path = Path.Combine("Recordings", $"{date}-{time}{tag}.{_extension}");
            _writers.Add(new SoundFileWriter(path, WaveFormat, _format, new SoundFileWriterOptions
            {
                Tags = new SoundFileTags
                {
                    Title = tag,
                    TrackNumber = (i + 1).ToString(CultureInfo.InvariantCulture),
                    Software = "SRS " + SRSVersion.Current,
                    Date = now.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)
                }
            }));
        }
    }

    public override void Stop()
    {
        // what came since the last look: at most two buffers full
        ProcessAudio();
        ProcessAudio();
        Complete(_writers, writer => writer.Dispose());
    }

    protected override void DoPrepareProcessAudio()
    {
        if (_writers.Count == 0) Start();
    }

    protected override void DoProcessAudioStream(int streamIndex, ReadOnlySpan<float> samples)
    {
        _writers[streamIndex].WriteSamples(samples);
    }
}
