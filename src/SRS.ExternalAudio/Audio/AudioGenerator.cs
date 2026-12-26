using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Threading.Tasks;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Services;
using Google.Cloud.TextToSpeech.V1;
using Grpc.Core;
using Microsoft.CognitiveServices.Speech;
using Microsoft.CognitiveServices.Speech.Audio;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLog;
using NVorbis;
using SRS.Audio.Codecs;
using SRS.Audio.Devices.Wasapi;
using SRS.ExternalAudio.Client;


namespace SRS.ExternalAudio.Audio;

public class AudioGenerator
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public static readonly int INPUT_SAMPLE_RATE = 16000;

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

    private byte[] GoogleTTS(string msg)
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
                AudioEncoding = AudioEncoding.Linear16,
                SampleRateHertz = INPUT_SAMPLE_RATE
            };

            var response = client.SynthesizeSpeech(new SynthesizeSpeechRequest
            {
                Input = input,
                Voice = voice,
                AudioConfig = config
            });

            var tempFile = Path.GetTempFileName();

            using (var stream = File.Create(tempFile))
            {
                response.AudioContent.WriteTo(stream);
            }

            byte[] bytes = null;
            using (var reader = new WaveFileReader(tempFile))
            {
                bytes = new byte[reader.Length];
                var read = reader.Read(bytes, 0, bytes.Length);
                Logger.Info($"Success with Google TTS - read {read} bytes");
            }

            //cleanup
            File.Delete(tempFile);

            return bytes;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Error with Google Text to Speech: {ex.Message}");
        }
        return new byte[0];
    }

    private async Task<byte[]> AzureTTS(string msg)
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

            var speechSynthesizer = new Microsoft.CognitiveServices.Speech.SpeechSynthesizer(speechConfig, null);

            var result = await speechSynthesizer.SpeakTextAsync(msg);
            var stream = AudioDataStream.FromResult(result);

            var tempFile = Path.GetTempFileName();
            await stream.SaveToWaveFileAsync(tempFile);

            byte[] bytes = null;
            using (var reader = new WaveFileReader(tempFile))
            {
                bytes = new byte[reader.Length];
                var read = reader.Read(bytes, 0, bytes.Length);
                Logger.Info($"Success with Azure TTS - read {read} bytes");
            }

            //cleanup
            File.Delete(tempFile);

            return bytes;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Error with Azure Text to Speech: {ex.Message}");
        }
        return new byte[0];
    }


    private byte[] LocalTTS(string msg)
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
                    new SpeechAudioFormatInfo(INPUT_SAMPLE_RATE, AudioBitsPerSample.Sixteen, AudioChannel.Mono));

                synth.Speak(msg);
        
                return stream.ToArray();
               
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Error with Microsoft Text to Speech: {ex.Message}");
        }

        return new byte[0];
    }

    public List<byte[]> GetOpusBytes()
    {
        List<byte[]> opusBytes = new List<byte[]>();

        byte[] resampledBytes;

        if (_opts.File != null && _opts.File.ToLowerInvariant().EndsWith(".mp3"))
        {
            Logger.Info($"Reading MP3 it looks like a file");
            resampledBytes = ReadFile(new Mp3FileReader(_opts.File), "MP3");
        }
        else if (_opts.File != null && _opts.File.ToLowerInvariant().EndsWith(".ogg"))
        {
            Logger.Info($"Reading OGG it looks like a file");
            resampledBytes = ReadFile(new VorbisWaveReader(_opts.File), "Ogg");
        }
        else
        {
            Logger.Info($"Doing Text To Speech as its not an MP3/Ogg path");

            var msg = _opts.Text;
            if (_opts.TextFile != null)
            {
                Logger.Info($"Reading text in file from path: {_opts.TextFile}");
                msg = File.ReadAllText(_opts.TextFile);
            }

            if (!string.IsNullOrEmpty(_opts.GoogleCredentials))
            {
                resampledBytes = GoogleTTS(msg);
            }
            else if (!string.IsNullOrEmpty(_opts.AzureCredentials))
            {
                resampledBytes = AzureTTS(msg).GetAwaiter().GetResult();
            }
            else
            {
                resampledBytes = LocalTTS(msg);
            }
        }

        Logger.Info($"Encode as Opus");
        using (var encoder = new VoiceEncoder())
        {
            encoder.Add(MemoryMarshal.Cast<byte, short>(resampledBytes), opusBytes);
            encoder.Finish(opusBytes);
        }

        Logger.Info($"Finished encoding as Opus");

        return opusBytes;
    }

    /// <summary>The whole file as 16 kHz mono, at the chosen volume.</summary>
    private byte[] ReadFile(WaveStream reader, string kind)
    {
        using (reader)
        {
            Logger.Info($"Reading {kind} @ {_opts.File} - {reader.WaveFormat}");
            if (reader.WaveFormat.SampleRate < INPUT_SAMPLE_RATE)
            {
                Logger.Error($"{kind} Sample rate must be at least 16000 but is {reader.WaveFormat.SampleRate} - Quitting. Use Audacity or another tool to resample as 16000 or Higher");
                Environment.Exit(1);
            }

            // in one go: the Ogg decoder gives slightly different sound when it is read in pieces
            var file = new byte[reader.Length];
            var length = reader.Read(file, 0, file.Length);
            var all = new RawSourceWaveStream(file, 0, length, reader.WaveFormat);
            var mono = new VolumeSampleProvider(all.ToSampleProvider()) { Volume = _opts.Volume }.ToMono().ToWaveProvider16();
            using var resampler = new EventDrivenResampler(WasapiBackend.NeedsManagedResampler.Value,
                mono.WaveFormat, new WaveFormat(INPUT_SAMPLE_RATE, 1));

            var resampled = new List<byte>();
            var second = new byte[mono.WaveFormat.AverageBytesPerSecond];
            int read;
            while ((read = mono.Read(second, 0, second.Length)) > 0)
                resampled.AddRange(MemoryMarshal.AsBytes(resampler.Resample(second, read)));

            Logger.Info($"Converted to Mono 16bit PCM 16000KHz from {mono.WaveFormat}");
            return resampled.ToArray();
        }
    }
}
