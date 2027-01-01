using System;
using System.Net;
using System.Net.Sockets;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;

/// <summary>
///     Answers the SRS panel inside DCS, also while SRS isn't connected to a server. Unlike the command port it only listens
///     on this computer, as it can connect SRS to any server.
/// </summary>
public sealed class DCSControlPanelHandler
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    // The socket library in DCS takes 8192 bytes at most
    private const int MaximumAnswer = 8000;

    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly CancellationTokenSource _stop = new();
    private readonly Func<ControlPanelRequest, ControlPanelState> _handle;

    /// <param name="handle">Called on the UI thread.</param>
    public DCSControlPanelHandler(Func<ControlPanelRequest, ControlPanelState> handle)
    {
        _handle = handle;
        Task.Run(ListenAsync);
    }

    public void Stop()
    {
        _stop.Cancel();
    }

    private async Task ListenAsync()
    {
        try
        {
            using var socket = await BindAsync();
            while (true)
                try
                {
                    var received = await socket.ReceiveAsync(_stop.Token);
                    var request = JsonSerializer.Deserialize<ControlPanelRequest>(received.Buffer);
                    if (request == null) continue;

                    var state = await Application.Current.Dispatcher.InvokeAsync(() => _handle(request));
                    await socket.SendAsync(Encode(state), received.RemoteEndPoint, _stop.Token);
                }
                catch (SocketException e)
                {
                    // such as the answer to the last request, if DCS is gone
                    Logger.Debug(e, "DCS control panel connection");
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    Logger.Error(e, "Unable to handle a request of the DCS control panel");
                }
        }
        catch (OperationCanceledException)
        {
            // stopped
        }
    }

    private async Task<UdpClient> BindAsync()
    {
        var port = GlobalSettingsStore.Instance.GetNetworkSetting(GlobalSettingsKeys.DCSControlPanelUDP);
        for (var failed = false;; failed = true)
            try
            {
                return new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
            }
            catch (SocketException e)
            {
                // probably another client that is running
                if (!failed) Logger.Warn(e, $"Unable to listen for the DCS control panel on UDP {port}, trying again every few seconds");
                await Task.Delay(TimeSpan.FromSeconds(5), _stop.Token);
            }
    }

    /// <summary>Leaves out the ends of lists that are too long.</summary>
    private static byte[] Encode(ControlPanelState state)
    {
        for (var longest = 40;; longest /= 2)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(state, Options);
            if (bytes.Length <= MaximumAnswer || longest == 0) return bytes;

            state.Servers = state.Servers?.GetRange(0, Math.Min(longest, state.Servers.Count));
            state.MicrophoneList = state.MicrophoneList?.GetRange(0, Math.Min(longest, state.MicrophoneList.Count));
            state.SpeakersList = state.SpeakersList?.GetRange(0, Math.Min(longest, state.SpeakersList.Count));
            state.ProfileList = state.ProfileList?.GetRange(0, Math.Min(longest, state.ProfileList.Count));
        }
    }
}
