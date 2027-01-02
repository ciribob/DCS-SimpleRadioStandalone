using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NLog;

namespace SRS.Audio.Devices.Wasapi;

/// <summary>Microphones and speakers of Windows, shared with other programs.</summary>
[SupportedOSPlatform("windows")]
public sealed class WasapiBackend : IAudioBackend
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public IReadOnlyList<AudioDevice> Inputs()
    {
        return List(DataFlow.Capture, "Audio Input");
    }

    public IReadOnlyList<AudioDevice> Outputs()
    {
        return List(DataFlow.Render, "Audio Output");
    }

    public bool IsAvailable(string deviceId)
    {
        try
        {
            using var device = Find(deviceId);
            return device.State == DeviceState.Active;
        }
        catch (Exception)
        {
            return false; // never been on this computer
        }
    }

    public string? DefaultInput()
    {
        try
        {
            using var device = Input(null);
            return device.ID;
        }
        catch (Exception)
        {
            return null; // there is no microphone
        }
    }

    public void Unmute(string? deviceId)
    {
        if (WineDetector.IsRunningUnderWine()) return;

        try
        {
            using var device = Input(deviceId);
            device.AudioEndpointVolume.Mute = false;
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Failed to forcibly unmute: " + ex.Message);
        }
    }

    public IAudioStream OpenInput(string? deviceId, int sampleRate, AudioCaptured captured)
    {
        return new WasapiInput(Input(deviceId), sampleRate, captured);
    }

    public IAudioStream OpenOutput(string? deviceId, ISampleProvider source, TimeSpan buffer)
    {
        var device = deviceId == null ? Default(DataFlow.Render, Role.Console) : Find(deviceId);
        return new WasapiOutput(device, source, buffer);
    }

    private static MMDevice Input(string? id)
    {
        return id == null ? Default(DataFlow.Capture, Role.Console) : Find(id);
    }

    private static MMDevice Default(DataFlow flow, Role role)
    {
        using var devices = new MMDeviceEnumerator();
        return devices.GetDefaultAudioEndpoint(flow, role);
    }

    private static MMDevice Find(string id)
    {
        using var devices = new MMDeviceEnumerator();
        return devices.GetDevice(id);
    }

    private static List<AudioDevice> List(DataFlow flow, string logName)
    {
        var found = new List<AudioDevice>();
        using var devices = new MMDeviceEnumerator();
        foreach (var device in devices.EnumerateAudioEndPoints(flow, DeviceState.Active))
            try
            {
                // a device that can't tell its format can't be used either
                using var client = device.CreateAudioClient();
                var format = client.MixFormat;
                Logger.Info($"{logName} - {device.DeviceFriendlyName} {device.ID} " +
                            $"CHN:{format.Channels} Rate:{format.SampleRate}");
                found.Add(new AudioDevice(device.ID, device.FriendlyName));
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"{logName} - Error processing device - device skipped");
            }

        return found;
    }
}
