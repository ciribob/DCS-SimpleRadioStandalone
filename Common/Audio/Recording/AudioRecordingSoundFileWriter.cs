using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using NAudio.SoundFile;
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Recording
{
    internal sealed class AudioRecordingSoundFileWriter : AudioRecordingWriterBase
    {

        private readonly List<SoundFileWriter> _writers = new();
        private readonly SoundFileMajorFormat _format;
        private readonly string _extension;

        private static IReadOnlyDictionary<string, SoundFileMajorFormat> FormatsByExtension { get; } = new Dictionary<string, SoundFileMajorFormat>()
            {
                { "flac", SoundFileMajorFormat.Flac  },
                { "mp3", SoundFileMajorFormat.Mp3  },
                {  "ogg", SoundFileMajorFormat.OggVorbis }
            };

        public static IReadOnlyList<string> GetSupportedExtensions()
        {
            // Limit the list for what is... useful.

            var supported = new List<string>();

            foreach (var (extension, format) in FormatsByExtension)
            {
                if (SoundFileCapabilities.IsFormatSupported(format))
                {
                    supported.Add(extension);
                }
            }

            return supported;
        }

        public AudioRecordingSoundFileWriter(IReadOnlyList<AudioRecordingStream> streams, int sampleRate, int maxSamples, string extension)
       : base(streams, sampleRate, maxSamples)
        {
            if (!FormatsByExtension.TryGetValue(extension, out _format))
            {
                throw new ArgumentException($"Unsupported type {extension}");
            }

            if (!SoundFileCapabilities.IsFormatSupported(_format))
            {
                throw new ArgumentException($"{extension} is not supported by this version of sndfile.");
            }

            _extension = extension;
        }
        public override void Start()
        {
            var now = DateTime.UtcNow;

            // streams are stored in Recordings directory, named "<date>-<time><tag>.mp3"
            var sanitisedDate = string.Join("-", now.ToLocalTime().ToShortDateString().Split(Path.GetInvalidFileNameChars()));
            var sanitisedTime = string.Join("-", now.ToLocalTime().ToLongTimeString().Split(Path.GetInvalidFileNameChars()));
            var filePathBase = $"Recordings\\{sanitisedDate}-{sanitisedTime}";

            var encodedBy = "SRS " + UpdaterChecker.FullVersion;
            var trackTotal = Streams.Count.ToString();
            var dateStr = now.ToString("O", CultureInfo.InvariantCulture);
            for (var i = 0; i < Streams.Count; i++)
            {
                var tag = Streams[i].Tag;

                if (tag == null || tag.Length == 0) tag = "";

                var path = $"{filePathBase}{tag}.{_extension}";
                _writers.Add(new(path, WaveFormat, _format, new()
                {
                    Tags = new()
                    {
                        Title = tag,
                        TrackNumber = (i + 1).ToString(),
                        Software = encodedBy,
                        Date = dateStr
                    },
                }));
            }
        }

        public override void Stop()
        {
            foreach (var stream in _writers)
            {
                stream.Dispose();
            }
        }

        protected override void DoPrepareProcessAudio()
        {
            if (_writers.Count == 0)
            {
                Start();
            }
        }

        protected override void DoProcessAudioStream(int streamIndex, ReadOnlySpan<float> samples)
        {
            _writers[streamIndex].WriteSamples(samples);
        }
    }
}
