using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concentus;
using Concentus.Oggfile;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.SoundFile;
using NAudio.Wave;
using SRS.Audio.ThirdParty.Opus.Core;
using SRS.ExternalAudio.Audio;
using SRS.ExternalAudio.Client;
using SRS.Protocol;

namespace SRS.Programs.Tests.ExternalAudio;

/// <summary>Every kind of file becomes the same voice.</summary>
[TestClass]
public class SoundFilesTests
{
    private readonly string _folder = Directory.CreateTempSubdirectory("srs-sounds").FullName;

    [TestCleanup]
    public void Cleanup()
    {
        Directory.Delete(_folder, true);
    }

    [TestMethod]
    [Timeout(30000)]
    [DataRow("wav", 44100, 2)]
    [DataRow("wav", 16000, 1)]
    [DataRow("mp3", 44100, 2)]
    [DataRow("ogg", 48000, 1)]
    [DataRow("flac", 48000, 2)]
    [DataRow("opus", 48000, 1)]
    public async Task AFileBecomesVoice(string kind, int rate, int channels)
    {
        var file = Write(kind, rate, channels, 2);
        var voice = await EncodeAsync(new Program.Options { File = file, Gender = "female", Volume = 0.5f, Caching = 1 });

        Assert.AreEqual(2.0, voice.Length / 16000.0, 0.15, "seconds");
        var middle = voice[8000..24000];
        var pitch = middle.Zip(middle.Skip(1), (a, b) => a < 0 && b >= 0).Count(up => up);
        Assert.AreEqual(440, pitch, 3);
        Assert.AreEqual(0.2, middle.Max(), 0.03, "0.4 at half the volume");
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task ALongFileStartsAtOnce()
    {
        var file = Write("wav", 48000, 2, 600);
        var time = Stopwatch.StartNew();
        using var stop = new CancellationTokenSource();
        var frames = await new AudioGenerator(new Program.Options { File = file, Gender = "male", Volume = 1, Caching = 1 })
            .StartEncodingAsync(stop.Token);
        Assert.IsTrue(await frames.WaitToReadAsync(stop.Token));
        Assert.IsLessThan(3000, time.ElapsedMilliseconds);
        Assert.IsLessThanOrEqualTo(25, frames.Count, "no more than the cache holds");
        await stop.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in frames.ReadAllAsync())
            {
            }
        });
        File.Delete(file); // it is closed
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task ATextIsSpoken()
    {
        var voice = await EncodeAsync(new Program.Options { Text = "Hello", Gender = "female", Volume = 1, speed = 1, Caching = 1 });
        Assert.IsGreaterThan(0.05f, voice.Max());
    }

    private static async Task<float[]> EncodeAsync(Program.Options options)
    {
        var frames = await new AudioGenerator(options).StartEncodingAsync(CancellationToken.None);
        using var decoder = OpusDecoder.Create(16000, 1);
        var voice = new List<float>();
        await foreach (var frame in frames.ReadAllAsync())
        {
            var decoded = new float[Constants.MIC_SEGMENT_FRAMES];
            decoder.DecodeFloat(frame, decoded);
            voice.AddRange(decoded);
        }

        return voice.ToArray();
    }

    private string Write(string kind, int rate, int channels, int seconds)
    {
        var file = Path.Combine(_folder, "sound." + kind);
        var sound = Enumerable.Range(0, rate * seconds * channels)
            .Select(i => (float)(0.4 * Math.Sin(2 * Math.PI * 440 * (i / channels) / rate))).ToArray();
        if (kind == "opus")
        {
            using var stream = File.Create(file);
            var ogg = new OpusOggWriteStream(OpusCodecFactory.CreateEncoder(rate, channels), stream);
            ogg.WriteSamples(sound, 0, sound.Length);
            ogg.Finish();
            return file;
        }

        var format = kind switch
        {
            "mp3" => SoundFileMajorFormat.Mp3, "ogg" => SoundFileMajorFormat.OggVorbis,
            "flac" => SoundFileMajorFormat.Flac, _ => SoundFileMajorFormat.Wav
        };
        using var writer = new SoundFileWriter(file, WaveFormat.CreateIeeeFloatWaveFormat(rate, channels), format,
            new SoundFileWriterOptions());
        writer.WriteSamples(sound);
        return file;
    }
}
