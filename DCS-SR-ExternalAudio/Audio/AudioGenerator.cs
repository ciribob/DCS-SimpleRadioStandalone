using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.ExternalAudioClient.Client;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Services;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLog;
using NVorbis;

using Google.Cloud.TextToSpeech.V1;
using Grpc.Core;

using Microsoft.CognitiveServices.Speech;
using Microsoft.CognitiveServices.Speech.Audio;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using System.Runtime.InteropServices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using NAudio.SoundFile;
using System.Threading.Channels;


namespace Ciribob.DCS.SimpleRadio.Standalone.ExternalAudioClient.Audio
{
    public class AudioGenerator
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public const int INPUT_SAMPLE_RATE = Constants.MIC_SAMPLE_RATE;
        public const int INPUT_AUDIO_LENGTH_MS = Constants.MIC_INPUT_AUDIO_LENGTH_MS;

        public const int SEGMENT_FRAMES = Constants.MIC_SEGMENT_FRAMES; //640 is 40ms as INPUT_SAMPLE_RATE / 1000 *40 = 640

        private Program.Options opts;

        public AudioGenerator(Program.Options opts)
        {
            this.opts = opts;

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

        private async Task<IWaveProvider> GoogleTTSAsync(string msg)
        {
            try
            {
                TextToSpeechClientBuilder builder = new TextToSpeechClientBuilder
                {
                    CredentialsPath = opts.GoogleCredentials
                };

                TextToSpeechClient client = await builder.BuildAsync().ConfigureAwait(false);

                SynthesisInput input;

                if (opts.SSML)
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

                if (!string.IsNullOrEmpty(opts.Voice))
                {
                    voice = new VoiceSelectionParams()
                    {
                        Name = opts.Voice,
                        LanguageCode = opts.Voice.Substring(0,5),
                    };
                }
                else
                {
                    voice = new VoiceSelectionParams
                    {
                        LanguageCode = opts.Culture,
                    };

                    switch (opts.Gender.ToLowerInvariant().Trim())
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
                    SampleRateHertz = INPUT_SAMPLE_RATE,
                    SpeakingRate = opts.speed

                    // TODO: Use VolumeGainDb.
                };

                var response = await client.SynthesizeSpeechAsync(new SynthesizeSpeechRequest
                {
                    Input = input,
                    Voice = voice,
                    AudioConfig = config
                }).ConfigureAwait(false);

                Logger.Info($"Success with Google TTS - read {response.AudioContent.Length} bytes");

                var stream = new MemoryStream();
                response.AudioContent.WriteTo(stream);

                var provider = new RawSourceWaveStream(stream, new WaveFormat(INPUT_SAMPLE_RATE, 1));
                return provider;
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
                string[] connstring = opts.AzureCredentials.Split(';');
                string speechKey = connstring[0];
                string speechRegion = connstring[1];

                var speechConfig = SpeechConfig.FromSubscription(speechKey, speechRegion);
                // Set either the `SpeechSynthesisVoiceName` or `SpeechSynthesisLanguage`.
                //speechConfig.SpeechSynthesisLanguage = "en-US";
                speechConfig.SpeechSynthesisLanguage = opts.Voice.Substring(0, 5);
                //speechConfig.SpeechSynthesisVoiceName = "en-US-AvaMultilingualNeural";
                speechConfig.SpeechSynthesisVoiceName = opts.Voice;

                using var speechSynthesizer = new Microsoft.CognitiveServices.Speech.SpeechSynthesizer(speechConfig, null);

                // See: https://learn.microsoft.com/en-us/dotnet/api/microsoft.cognitiveservices.speech.speechsynthesisoutputformat?view=azure-dotnet
                speechSynthesizer.Properties.SetProperty(PropertyId.SpeechServiceConnection_SynthOutputFormat, "raw-16khz-16bit-mono-pcm");

                using var result = await speechSynthesizer.SpeakTextAsync(msg).ConfigureAwait(false);

                var provider = new RawSourceWaveStream(result.AudioData, 0, result.AudioData.Length, new WaveFormat(16000, 1));
                Logger.Info($"Success with Azure TTS - read {provider.Length} bytes");

                return provider;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Error with Azure Text to Speech: {ex.Message}");
            }
            return null;
        }


        private async Task<IWaveProvider> LocalTTSAsync(string msg)
        {
            try
            {
                using var speechSynthesizer = new System.Speech.Synthesis.SpeechSynthesizer()
                {
                    Rate = opts.speed,
                    Volume = Math.Min((int)(opts.Volume * 100.0), 100)
                };

                using var stream = new MemoryStream();
                if (opts.Voice == null || opts.Voice.Length == 0)
                {
                    if (opts.Culture == null)
                    {
                        speechSynthesizer.SelectVoiceByHints(this.SpeakerGender, VoiceAge.Adult);
                    }
                    else
                    {
                        speechSynthesizer.SelectVoiceByHints(this.SpeakerGender, VoiceAge.Adult, 0, new CultureInfo(opts.Culture, false));
                    }
                }
                else
                {
                    speechSynthesizer.SelectVoice(opts.Voice);
                }
                
                    
                speechSynthesizer.SetOutputToAudioStream(stream,
                    new SpeechAudioFormatInfo(INPUT_SAMPLE_RATE, AudioBitsPerSample.Sixteen, AudioChannel.Mono));

                var completionSource = new TaskCompletionSource();
                speechSynthesizer.SpeakCompleted += (_, _) => completionSource.SetResult();
                var prompt = speechSynthesizer.SpeakAsync(msg);

                await completionSource.Task.ConfigureAwait(false);

                if (!prompt.IsCompleted)
                {
                    return null;
                }

                var waveSource = new RawSourceWaveStream(stream, new WaveFormat(INPUT_SAMPLE_RATE, 1));

                return waveSource;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Error with Microsoft Text to Speech: {ex.Message}");
            }

            return null;
        }

        private IWaveProvider GetMP3Provider()
        {
            Logger.Info($"Reading MP3 @ {opts.File}");
            IWaveProvider fileSource;
            try
            {
                // First, try with MediaFoundation.
                fileSource = new MediaFoundationReader(opts.File);
            }
            catch (Exception)
            {
                // Fallback to Mp3FileReader.
                fileSource = new Mp3FileReader(opts.File);
            }

            Logger.Info($"Read MP3 @ {fileSource.WaveFormat.SampleRate}");
            if (fileSource.WaveFormat.SampleRate < INPUT_SAMPLE_RATE)
            {
                Logger.Error($"MP3 Sample rate must be at least 16000 but is {fileSource.WaveFormat.SampleRate} - Quitting. Use Audacity or another tool to resample as 16000 or Higher");
                throw new NotSupportedException("Sample rate too low.");
            }

            return fileSource;
        }

        

        public async Task<ChannelReader<byte[]>> StartEncodingAsync()
        {
            IWaveProvider provider = null;

            if (opts.File != null && opts.File.ToLowerInvariant().EndsWith(".mp3"))
            {
                Logger.Info($"Reading MP3 it looks like a file");
                provider = GetMP3Provider();
            }
            else if (opts.File != null && opts.File.ToLowerInvariant().EndsWith(".ogg"))
            {
                Logger.Info($"Reading OGG it looks like a file");
                provider = GetOggProvider();
            }
            else
            {
                Logger.Info($"Doing Text To Speech as its not an MP3/Ogg path");
                var msg = opts.Text;
                if (opts.TextFile != null)
                {
                    Logger.Info($"Reading text in file from path: {opts.TextFile}");
                    msg = await File.ReadAllTextAsync(opts.TextFile).ConfigureAwait(false);
                }

                if (!string.IsNullOrEmpty(opts.GoogleCredentials))
                {
                    provider = await GoogleTTSAsync(msg).ConfigureAwait(false);
                }
                else if (!string.IsNullOrEmpty(opts.AzureCredentials))
                {
                    provider = await AzureTTSAsync(msg).ConfigureAwait(false);
                }
                else
                {
                    provider = await LocalTTSAsync(msg).ConfigureAwait(false);
                }
            }

            if (provider == null)
            {
                Logger.Error("Failed to get source to generate audio.");
                throw new NotSupportedException();
            }

            ISampleProvider sampleProvider = provider.ToSampleProvider().ToMono();

            if (provider.WaveFormat.SampleRate != INPUT_SAMPLE_RATE)
            {
                Logger.Warn($"Source has sample rate {provider.WaveFormat.SampleRate} Hz - expected {INPUT_SAMPLE_RATE} Hz. Resampling.");
                try
                {
                    if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                    {
                        throw new NotSupportedException();
                    }

                    sampleProvider = new MediaFoundationResampler(provider, INPUT_SAMPLE_RATE).ToSampleProvider().ToMono();
                }
                catch (Exception)
                {
                    sampleProvider = new Common.Audio.Shims.Wave.SampleProviders.WdlResamplingSampleProvider(sampleProvider, INPUT_SAMPLE_RATE);
                }
            }

            Logger.Info($"Encode as Opus");

            // Ensure continuous read.
            var channel = System.Threading.Channels.Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions()
            {
                SingleReader = true,
                SingleWriter = true,
            });

            // Encoding task.
            _ = Task.Run(async () =>
            {
                using var encoder = OpusEncoder.Create(INPUT_SAMPLE_RATE, 1, Common.Audio.Opus.Application.Voip);
                var opusFrame = new byte[encoder.MaxDataBytes];
                var samples = new float[SEGMENT_FRAMES];
                var writer = channel.Writer;
                for (var read = sampleProvider.Read(samples); read > 0; read = sampleProvider.Read(samples))
                {
                    // We always want to have one full segment frame.
                    // The last run may under read - make sure we zero out any samples in there.
                    samples.AsSpan(read).Clear();
                    var encodedLength = encoder.Encode(samples, opusFrame);
                    if (encodedLength > 0)
                    {
                        await writer.WriteAsync(opusFrame.AsSpan(0, encodedLength).ToArray());
                    }
                }
                Logger.Info($"Finished encoding as Opus");
                writer.Complete();
            });

            return channel.Reader;
        }

        private IWaveProvider GetOggProvider()
        {
            Logger.Info($"Reading Ogg @ {opts.File}");

            var oggReader = new SoundFileReader(opts.File);
            Logger.Info($"Read Ogg - Sample Rate {oggReader.WaveFormat.SampleRate}");

            if (oggReader.WaveFormat.SampleRate < INPUT_SAMPLE_RATE)
            {
                Logger.Error($"Ogg Sample rate must be at least 16000 but is {oggReader.WaveFormat.SampleRate} - Quitting. Use Audacity or another tool to resample as 16000 or Higher");
                throw new NotSupportedException("Sample rate too low.");
            }

            return oggReader;
        }
    }
}
