using System.Collections.Generic;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;

/// <summary>Puts together a radio's presets from the user's files and the server's.</summary>
public static class PresetList
{
    private const int LastMidsChannel = 126;

    public static List<PresetChannel> Build(string radioName, Modulation modulation, double min, double max,
        ServerPresetConfiguration use, FilePresetChannelsStore files, IEnumerable<ServerPresetChannel> serverPresets)
    {
        var mids = modulation == Modulation.MIDS;
        var own = files.LoadFromStore(radioName, mids).Where(c => mids || InRange((double)c.Value)).ToList();
        var server = serverPresets.Select(c => mids ? Mids(c) : Channel(c)).Where(c => c != null).ToList();

        var channels = use switch
        {
            ServerPresetConfiguration.USE_CLIENT_ONLY => own,
            ServerPresetConfiguration.USE_SERVER_ONLY_IF_SET => server.Count > 0 ? server : own,
            _ => own.Concat(server).ToList()
        };

        for (var i = 0; i < channels.Count; i++)
        {
            var channel = channels[i];
            channel.Channel = i + 1;
            channel.Text = channel.MidsChannel > 0
                ? $"{channel.Text} | {channel.MidsChannel}"
                : $"{channel.Channel}: {channel.Text}";
        }

        // without presets, a MIDS radio offers every channel
        if (mids && channels.Count == 0)
            for (var i = 1; i <= LastMidsChannel; i++)
                channels.Add(new PresetChannel
                {
                    MidsChannel = i, Channel = i, Text = "MIDS " + i,
                    Value = RadioCalculator.Link16.ChannelToFrequency(i)
                });

        return channels;

        bool InRange(double frequency)
        {
            return frequency <= max && frequency >= min;
        }

        PresetChannel Channel(ServerPresetChannel preset)
        {
            var frequency = preset.Frequency * RadioCalculator.MHz;
            return InRange(frequency) ? new PresetChannel { Value = frequency, Text = preset.Name } : null;
        }

        PresetChannel Mids(ServerPresetChannel preset)
        {
            var channel = (int)preset.Frequency;
            return channel is > 0 and <= LastMidsChannel
                ? new PresetChannel
                {
                    Value = RadioCalculator.Link16.ChannelToFrequency(channel), Text = preset.Name,
                    MidsChannel = channel
                }
                : null;
        }
    }
}