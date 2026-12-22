using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Sample;

/// <summary>
///     An SRS client without a window, a game or a sound card: it joins a server with one radio, says who it hears, and can
///     send a tone. A real program would connect a microphone and speakers where this one makes and measures sound.
/// </summary>
public static class Program
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(40);

    public static async Task<int> Main(string[] args)
    {
        if (args.Length < 2 || !IPEndPoint.TryParse(args[0], out var server) ||
            !double.TryParse(args[1], CultureInfo.InvariantCulture, out var megahertz))
        {
            Console.WriteLine(
                "SRS.Sample.Headless <server ip:port> <MHz> [name] [seconds to send a tone] [seconds to stay]");
            return 1;
        }

        var name = args.ElementAtOrDefault(2) ?? "Headless";
        var sendFor =
            TimeSpan.FromSeconds(double.Parse(args.ElementAtOrDefault(3) ?? "0", CultureInfo.InvariantCulture));
        var stayFor = args.Length > 4
            ? TimeSpan.FromSeconds(double.Parse(args[4], CultureInfo.InvariantCulture))
            : Timeout.InfiniteTimeSpan;

        using var stop = new CancellationTokenSource(stayFor);
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };

        // settings are files in a folder, the same as those of the SRS client
        var folder = Path.Combine(AppContext.BaseDirectory, "settings", name) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(folder);
        using var settings = new ClientSettingsStore(folder);

        await using var client = new SRSClient(new ClientSession(settings) { Name = name },
            session => new OwnRadios(session, OwnRadios.Tunable(megahertz * 1e6)) { Coalition = 2 });
        client.ClientChanged += (other, there) =>
        {
            if (!there) Console.WriteLine($"{other.Name} left");
            return Task.CompletedTask;
        };
        client.Disconnected += why =>
        {
            Console.WriteLine($"Disconnected: {why.Reason}");
            stop.Cancel();
            return Task.CompletedTask;
        };

        try
        {
            await client.ConnectAsync(server, stop.Token);
            Console.WriteLine($"Connected to a server with version {client.Session.Server.ServerVersion}");
            await TalkAndListenAsync(client, sendFor, stop.Token);
        }
        catch (SRSConnectionException ex)
        {
            Console.WriteLine(ex.Message);
            return 2;
        }
        catch (OperationCanceledException)
        {
        }

        return 0;
    }

    private static async Task TalkAndListenAsync(ISRSClient client, TimeSpan sendFor, CancellationToken stop)
    {
        var voice = client.Voice;
        while (!voice.Ready) await Task.Delay(Step, stop);
        Console.WriteLine("Voice works");

        var heard = new float[(int)(48000 * 2 * Step.TotalSeconds)]; // 48 kHz stereo
        var spoken = new short[(int)(16000 * Step.TotalSeconds)]; // 16 kHz mono
        var position = 0;
        var receiving = false;
        var frames = sendFor / Step;

        using var clock = new PeriodicTimer(Step);
        for (var frame = 0; await clock.WaitForNextTickAsync(stop); frame++)
        {
            if (frame < frames)
                for (var i = 0; i < spoken.Length; i++, position++)
                    spoken[i] = (short)(8000 * Math.Sin(position * 2 * Math.PI * 440 / 16000));
            else Array.Clear(spoken);
            voice.PushToTalk.Update(frame < frames ? [InputBinding.Ptt] : []);
            voice.Microphone.Add(spoken);

            voice.Mixer.Output.Read(heard, 0, heard.Length);
            var state = client.Session.Player.Receiving[1];
            var now = state is { IsReceiving: true };
            if (now != receiving)
                Console.WriteLine(now ? $"Receiving {state.SentBy}".TrimEnd() : "End of transmission");
            receiving = now;
        }
    }
}