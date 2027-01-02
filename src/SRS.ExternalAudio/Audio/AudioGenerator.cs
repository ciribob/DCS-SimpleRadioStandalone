using System;
using System.Globalization;
using System.IO;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.TextToSpeech.V1;
using Microsoft.CognitiveServices.Speech;
using NAudio.SoundFile;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLog;
using SRS.Audio.Codecs;
using SRS.ExternalAudio.Client;
using SRS.Protocol;

namespace SRS.ExternalAudio.Audio;

/// <summary>Turns a file or a text into voice packets, while they are sent.</summary>
public class AudioGenerator
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly WaveFormat VoiceFormat = new(Constants.MIC_SAMPLE_RATE, 16, 1);

    private readonly Program.Options _opts;

    public AudioGenerator(Program.Options opts)
    {
        _opts = opts;

        if (opts.Gender.Trim().ToLower() == "male")
        {
            this.SpeakerGender = VoiceGender.Male;
        }
        else if (opts.Gender.Trim().ToLower() == "neutral")
        {
            this.SpeakerGender = VoiceGender.Neutral;
        }
        else
        {
            this.SpeakerGender = VoiceGender.Female;
        }

    }

    public VoiceGender SpeakerGender { get; set; }

    private IWaveProvider GoogleTTS(string msg)
    {
        try
        {
            TextToSpeechClientBuilder builder = new TextToSpeechClientBuilder
            {
                GoogleCredential = CredentialFactory.FromFile<ServiceAccountCredential>(_opts.GoogleCredentials)
                    .ToGoogleCredential()
            };

            TextToSpeechClient client = builder.Build();

            SynthesisInput input;

            if (_opts.SSML)
            {
                input = new SynthesisInput
                {
                    Ssml = msg,
                };
            }
            else
            {
                input = new SynthesisInput
                {
                    Text = msg,
                };
            }

            VoiceSelectionParams voice = null;

            if (!string.IsNullOrEmpty(_opts.Voice))
            {
                voice = new VoiceSelectionParams()
                {
                    Name = _opts.Voice,
                    LanguageCode = _opts.Voice.Substring(0,5),
                };
            }
            else
            {
                voice = new VoiceSelectionParams
                {
                    LanguageCode = _opts.Culture,
                };

                switch (_opts.Gender.ToLowerInvariant().Trim())
                {
                    case "male":
                        voice.SsmlGender = SsmlVoiceGender.Male;
                        break;
                    case "neutral":
                        voice.SsmlGender = SsmlVoiceGender.Neutral;
                        break;
                    case "female":
                        voice.SsmlGender = SsmlVoiceGender.Female;
                        break;
                    default:
                        voice.SsmlGender = SsmlVoiceGender.Male;
                        break;
                }
            }

            Google.Cloud.TextToSpeech.V1.AudioConfig config = new Google.Cloud.TextToSpeech.V1.AudioConfig
            {
                AudioEncoding = AudioEncoding.Pcm,
                SampleRateHertz = Constants.MIC_SAMPLE_RATE,
                // the voices of Windows go from -10 to 10, those of Google from a quarter to double
                SpeakingRate = Math.Clamp(_opts.speed, 0.25, 2)
            };

            var response = client.SynthesizeSpeech(new SynthesizeSpeechRequest
            {
                Input = input,
                Voice = voice,
                AudioConfig = config
            });

            var bytes = response.AudioContent.ToByteArray();
            Logger.Info($"Success with Google TTS - read {bytes.Length} bytes");
            return new RawSourceWaveStream(bytes, 0, bytes.Length, VoiceFormat);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Error with Google Text to Speech: {ex.Message}");
        }
        return null;
    }

    private async Task<IWaveProvider> AzureTTSAsync(string msg)
    {
        try
        {
            string[] connstring = _opts.AzureCredentials.Split(';');
            string speechKey = connstring[0];
            string speechRegion = connstring[1];

            var speechConfig = SpeechConfig.FromSubscription(speechKey, speechRegion);
            // Set either the `SpeechSynthesisVoiceName` or `SpeechSynthesisLanguage`.
            //speechConfig.SpeechSynthesisLanguage = "en-US";
            speechConfig.SpeechSynthesisLanguage = _opts.Voice.Substring(0, 5);
            //speechConfig.SpeechSynthesisVoiceName = "en-US-AvaMultilingualNeural";
            speechConfig.SpeechSynthesisVoiceName = _opts.Voice;

            speechConfig.SetSpeechSynthesisOutputFormat(SpeechSynthesisOutputFormat.Raw16Khz16BitMonoPcm);

            using var speechSynthesizer = new Microsoft.CognitiveServices.Speech.SpeechSynthesizer(speechConfig, null);
            using var result = await speechSynthesizer.SpeakTextAsync(msg);
            if (result.Reason != ResultReason.SynthesizingAudioCompleted)
                throw new InvalidOperationException(SpeechSynthesisCancellationDetails.FromResult(result).ErrorDetails);

            Logger.Info($"Success with Azure TTS - read {result.AudioData.Length} bytes");
            return new RawSourceWaveStream(result.AudioData, 0, result.AudioData.Length, VoiceFormat);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Error with Azure Text to Speech: {ex.Message}");
        }
        return null;
    }


    private IWaveProvider LocalTTS(string msg)
    {
        try
        {
            using (var synth = new System.Speech.Synthesis.SpeechSynthesizer())
            using (var stream = new MemoryStream())
            {
                if (_opts.Voice == null || _opts.Voice.Length == 0)
                {
                    if (_opts.Culture == null)
                    {
                        synth.SelectVoiceByHints(this.SpeakerGender, VoiceAge.Adult);
                    }
                    else
                    {
                        synth.SelectVoiceByHints(this.SpeakerGender, VoiceAge.Adult, 0, new CultureInfo(_opts.Culture, false));
                    }
                }
                else
                {
                    synth.SelectVoice(_opts.Voice);
                }
                
                synth.Rate = _opts.speed;
        
                var intVol = (int)(_opts.Volume * 100.0);
        
                if (intVol > 100)
                {
                    intVol = 100;
                }
        
                synth.Volume = intVol;
                
                synth.SetOutputToAudioStream(stream,
                    new SpeechAudioFormatInfo(Constants.MIC_SAMPLE_RATE, AudioBitsPerSample.Sixteen, AudioChannel.Mono));

                synth.Speak(msg);
        
                var bytes = stream.ToArray();
                return new RawSourceWaveStream(bytes, 0, bytes.Length, VoiceFormat);
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Error with Microsoft Text to Speech: {ex.Message}");
        }

        return null;
    }

    /// <summary>
    ///     Starts to read or speak. Only as much is prepared as the cache holds, so it can be read as soon as this returns,
    ///     however long the whole is.
    /// </summary>
    /// <exception cref="InvalidOperationException">There is nothing to send.</exception>
    public async Task<ChannelReader<byte[]>> StartEncodingAsync(CancellationToken stop)
    {
        var sound = _opts.File != null ? ReadFile(_opts.File) : await SpeakAsync();
        if (sound == null) throw new InvalidOperationException("There is no sound to send");

        var samples = ToVoice(sound);
        // speech is made at the right volume already, as far as that is possible
        if (_opts.File != null) samples = new VolumeSampleProvider(samples) { Volume = _opts.Volume };

        var cache = Math.Max(1, (int)(_opts.Caching * 1000 / Constants.MIC_INPUT_AUDIO_LENGTH_MS));
        Logger.Info($"Encode as Opus. Caching {_opts.Caching} s");
        var frames = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(cache)
            { SingleReader = true, SingleWriter = true });
        _ = Task.Run(() => EncodeAsync(samples, sound as IDisposable, frames.Writer, stop), stop);
        return frames.Reader;
    }

    private async Task<IWaveProvider> SpeakAsync()
    {
        Logger.Info("Doing Text To Speech as there is no file");
        var msg = _opts.Text;
        if (_opts.TextFile != null)
        {
            Logger.Info($"Reading text in file from path: {_opts.TextFile}");
            msg = await File.ReadAllTextAsync(_opts.TextFile);
        }

        if (!string.IsNullOrEmpty(_opts.GoogleCredentials)) return GoogleTTS(msg);
        if (!string.IsNullOrEmpty(_opts.AzureCredentials)) return await AzureTTSAsync(msg);
        return LocalTTS(msg);
    }

    private static async Task EncodeAsync(ISampleProvider samples, IDisposable source, ChannelWriter<byte[]> frames,
        CancellationToken stop)
    {
        Exception error = null;
        try
        {
            using var encoder = new VoiceEncoder();
            var frame = new float[Constants.MIC_SEGMENT_FRAMES];
            int read;
            while ((read = ReadFully(samples, frame)) > 0)
            {
                // the last one is filled up with silence
                frame.AsSpan(read).Clear();
                if (encoder.Encode(frame) is { } opus) await frames.WriteAsync(opus, stop);
                if (read < frame.Length) break;
            }

            Logger.Info("Finished encoding as Opus");
        }
        catch (Exception ex)
        {
            error = ex;
        }
        finally
        {
            source?.Dispose();
            frames.Complete(error);
        }
    }

    /// <summary>Decoders and resamplers can give less than what is asked for, long before the end.</summary>
    private static int ReadFully(ISampleProvider samples, Span<float> frame)
    {
        var filled = 0;
        while (filled < frame.Length && samples.Read(frame[filled..]) is > 0 and var read) filled += read;
        return filled;
    }

    private static ISampleProvider ToVoice(IWaveProvider sound)
    {
        var mono = sound.ToSampleProvider().ToMono();
        if (sound.WaveFormat.SampleRate == Constants.MIC_SAMPLE_RATE) return mono;

        try
        {
            return new MediaFoundationResampler(mono.ToWaveProvider(), Constants.MIC_SAMPLE_RATE).ToSampleProvider();
        }
        catch (Exception)
        {
            Logger.Warn("MediaFoundationResampler not available. Using WDL.");
            return new WdlResamplingSampleProvider(mono, Constants.MIC_SAMPLE_RATE);
        }
    }

    private static IWaveProvider ReadFile(string file)
    {
        Logger.Info($"Reading @ {file}");
        if (!File.Exists(file)) throw new FileNotFoundException("The file doesn't exist", file);

        var reader = Open(file);
        Logger.Info($"Read file - {reader.WaveFormat}");
        if (reader.WaveFormat.SampleRate >= Constants.MIC_SAMPLE_RATE) return reader;

        var rate = reader.WaveFormat.SampleRate;
        (reader as IDisposable)?.Dispose();
        throw new NotSupportedException(
            $"Sample rate must be at least 16000 but is {rate} - Use Audacity or another tool to resample as 16000 or Higher");
    }

    private static IWaveProvider Open(string file)
    {
        // Windows first: it knows most formats
        try
        {
            var reader = new MediaFoundationReader(file);
            Logger.Info("Decoding with MediaFoundation.");
            return reader;
        }
        catch (Exception)
        {
        }

        if (file.EndsWith(".opus", StringComparison.OrdinalIgnoreCase))
            try
            {
                var reader = new OpusWaveProvider(file);
                Logger.Info("Decoding with Opus.");
                return reader;
            }
            catch (Exception)
            {
                // another kind of sound with that name
            }

        Logger.Info("Decoding with sndfile.");
        return new SoundFileReader(file);
    }
}
