using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using NAudio.CoreAudioApi;
using NAudio.Dmo;
using NAudio.Wave;
using NLog;

namespace SRS.Audio.Devices.Wasapi;

/// <summary>Microphones and speakers of Windows, shared with other programs.</summary>
[SupportedOSPlatform("windows")]
public sealed class WasapiBackend : IAudioBackend
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    internal static readonly Lazy<bool> NeedsManagedResampler = new(LacksWindowsResampler);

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
        return new WasapiInput(Input(deviceId), sampleRate, captured, NeedsManagedResampler.Value);
    }

    public IAudioStream OpenOutput(string? deviceId, ISampleProvider source, TimeSpan buffer)
    {
        var device = deviceId == null ? SRSWasapiOut.GetDefaultAudioEndpoint() : Find(deviceId);
        return new WasapiOutput(device, source, buffer, NeedsManagedResampler.Value);
    }

    private static MMDevice Input(string? id)
    {
        return id == null ? WasapiCapture.GetDefaultCaptureDevice() : Find(id);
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
                using var client = device.AudioClient;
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

    // Version of Windows without bundled multimedia stuff as part of European anti-trust settlement
    // https://support.microsoft.com/en-us/help/11529/what-is-a-windows-7-n-edition
    private static bool LacksWindowsResampler()
    {
        if (WineDetector.IsRunningUnderWine())
        {
            Logger.Warn("WINE / Linux Detected - using inbuilt resampler");
            return true;
        }

        try
        {
            new DmoResampler().Dispose();
            return false;
        }
        catch (Exception)
        {
            Logger.Warn("Windows N Detected - using inbuilt resampler");
            return true;
        }
    }
}