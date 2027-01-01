using System;
using System.Collections.ObjectModel;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow;
using NAudio.CoreAudioApi;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

internal static class AudioDeviceList
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    /// <summary>
    ///     Adds devices that were plugged in or switched on since, such as a VR headset, and takes out those that are gone.
    ///     The selected one always stays, or the window would choose another.
    /// </summary>
    public static void Update(ObservableCollection<AudioDeviceListItem> list, DataFlow flow, AudioDeviceListItem selected)
    {
        var present = new MMDeviceEnumerator().EnumerateAudioEndPoints(flow, DeviceState.Active).ToList();
        var known = list.Where(item => item.Value is MMDevice).ToDictionary(item => ((MMDevice)item.Value).ID);

        foreach (var (id, item) in known)
            if (item != selected && present.All(device => device.ID != id))
                list.Remove(item);

        foreach (var device in present.Where(device => !known.ContainsKey(device.ID)))
            try
            {
                list.Add(new AudioDeviceListItem { Text = device.FriendlyName, Value = device });
                Logger.Info($"Found another audio device: {device.FriendlyName}");
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Unable to read an audio device");
            }
    }
}
