using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Tools;

/// <summary>
///     Two measurements that together are the way from mouth to ear: from speakers through a virtual cable to a microphone,
///     and from one client's microphone through a server to another client's mixer.
/// </summary>
public static class Program
{
    private const int MicrophoneRate = 16000;

    public static async Task<int> Main(string[] args)
    {
        switch (args.FirstOrDefault())
        {
            case "devices" when OperatingSystem.IsWindows() && args.Length >= 3:
                var buffers = args.Skip(4).Select(int.Parse).DefaultIfEmpty(40);
                var time = TimeSpan.FromSeconds(int.Parse(args.ElementAtOrDefault(3) ?? "15"));
                IAudioBackend[] backends = [new WasapiBackend(), new MiniAudioBackend()];
                return backends.Max(backend => MeasureDevices(backend, args[1], args[2], time, buffers.ToArray()));
            case "voice":
                await MeasureVoiceAsync(TimeSpan.FromSeconds(int.Parse(args.ElementAtOrDefault(1) ?? "15")));
                return 0;
            default:
                Console.WriteLine("devices <part of output name> <part of input name> [seconds] [buffer ms ...]");
                Console.WriteLine("        The two must be the ends of a virtual cable. A tone is played on it.");
                Console.WriteLine("voice   [seconds]");
                Console.WriteLine("        Two clients and a server in this program, without sound devices.");
                return 1;
        }
    }

    private static int MeasureDevices(IAudioBackend backend, string outputName, string inputName, TimeSpan time,
        int[] buffers)
    {
        var output = backend.Outputs().FirstOrDefault(d => d.Name.Contains(outputName));
        var input = backend.Inputs().FirstOrDefault(d => d.Name.Contains(inputName));
        if (output == null || input == null)
        {
            Console.WriteLine("No such devices");
            return 2;
        }

        Console.WriteLine($"{backend.GetType().Name}: {output.Name} -> {input.Name}");
        foreach (var buffer in buffers)
        {
            var tone = new MarkedTone(48000);
            var finder = new MarkFinder(MicrophoneRate);
            var callbacks = new List<long>();
            using (var microphone = backend.OpenInput(input.Id, MicrophoneRate, samples =>
                   {
                       var now = Stopwatch.GetTimestamp();
                       callbacks.Add(now);
                       foreach (var sample in samples) finder.Add(sample / 32768f, now);
                   }))
            using (var speakers = backend.OpenOutput(output.Id, tone, TimeSpan.FromMilliseconds(buffer)))
            {
                speakers.Start();
                Thread.Sleep(200);
                microphone.Start();
                Thread.Sleep(time);
                microphone.Dispose(); // or it hears the speakers stop
            }

            var pauses = callbacks.Zip(callbacks.Skip(1), (a, b) => Stopwatch.GetElapsedTime(a, b).TotalMilliseconds)
                .Order().ToArray();
            Console.WriteLine($"buffer {buffer,3} ms: {finder.Report(tone)}   microphone every " +
                              $"{pauses[pauses.Length / 2]:0.0} ms, at most {pauses[^1]:0.0}");
        }

        return 0;
    }

    private static async Task MeasureVoiceAsync(TimeSpan time)
    {
        var folder = Path.Combine(Path.GetTempPath(), "srs-latency-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var serverSettings = new ServerSettingsStore(Path.Combine(folder, "server.cfg"));
            using (var free = new TcpListener(IPAddress.Loopback, 0))
            {
                free.Start();
                var port = ((IPEndPoint)free.LocalEndpoint).Port;
                serverSettings.Update(s => s with { Port = port, UpnpEnabled = false });
            }

            using var server = new SRSServer(serverSettings, folder);
            server.Start();
            var address = new IPEndPoint(IPAddress.Loopback, serverSettings.Current.Port);

            using var speakerSettings = Settings(folder, "speaker");
            using var listenerSettings = Settings(folder, "listener");
            await using var speaker = Client(speakerSettings);
            await using var listener = Client(listenerSettings);
            await listener.ConnectAsync(address);
            await speaker.ConnectAsync(address);
            while (!speaker.Voice.Ready || !listener.Voice.Ready) await Task.Delay(50);
            await Task.Delay(1000);

            var tone = new MarkedTone(MicrophoneRate);
            var finder = new MarkFinder(48000);
            // the periods of real devices, each with its own clock
            var talking = Every(TimeSpan.FromMilliseconds(10), time, Talk());
            var listening = Every(TimeSpan.FromMilliseconds(10), time, Listen());
            talking.Join();
            listening.Join();
            Console.WriteLine($"Microphone to mixer: {finder.Report(tone)}");
            return;

            Action Talk()
            {
                var sound = new float[MicrophoneRate / 100];
                var samples = new short[sound.Length];
                return () =>
                {
                    tone.Read(sound, 0, sound.Length);
                    for (var i = 0; i < sound.Length; i++) samples[i] = (short)(sound[i] * 32767);
                    speaker.Voice.PushToTalk.Update([InputBinding.Ptt]);
                    speaker.Voice.Microphone.Add(samples);
                };
            }

            Action Listen()
            {
                var sound = new float[480 * 2];
                var heard = false;
                return () =>
                {
                    listener.Voice.Mixer.Output.Read(sound, 0, sound.Length);
                    var now = Stopwatch.GetTimestamp();
                    heard |= sound.Any(sample => sample != 0);
                    if (!heard) return;
                    for (var i = 0; i < sound.Length; i += 2)
                        finder.Add(Math.Max(Math.Abs(sound[i]), Math.Abs(sound[i + 1])), now);
                };
            }
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static Thread Every(TimeSpan period, TimeSpan time, Action action)
    {
        var thread = new Thread(() =>
        {
            var clock = Stopwatch.StartNew();
            for (var next = period; clock.Elapsed < time; next += period)
            {
                action();
                // Sleep alone can be 15 ms late
                while (next - clock.Elapsed is var left && left > TimeSpan.Zero)
                    if (left > TimeSpan.FromMilliseconds(2)) Thread.Sleep(1);
                    else Thread.SpinWait(100);
            }
        }) { Priority = ThreadPriority.AboveNormal };
        thread.Start();
        return thread;
    }

    /// <summary>Without what would change the tone.</summary>
    private static ClientSettingsStore Settings(string folder, string name)
    {
        var path = Path.Combine(folder, name) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(path);
        var settings = new ClientSettingsStore(path);
        settings.Update(s => s with
        {
            Denoise = false, IncomingAudioAgc = false, IncomingAudioDenoise = false
        });
        settings.Profiles.Update(s => s with
        {
            RadioRxStartEffect = false, RadioTxStartEffect = false, RadioEffectsRatio = 0, PerRadioModelEffects = false,
            NatoTone = false, RadioBackgroundNoise = false, AmbientCockpitNoise = false
        });
        return settings;
    }

    private static SRSClient Client(ClientSettingsStore settings)
    {
        return new SRSClient(new ClientSession(settings) { Name = "Latency" },
            session => new OwnRadios(session, OwnRadios.Tunable(251e6)) { Coalition = 2 });
    }
}