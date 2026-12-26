using System;
using System.Runtime.InteropServices;
using NAudio.Wave;
using SRS.Audio.Devices;
using SRS.Protocol;

namespace SRS.Client.Core.Voice;

/// <summary>
///     Connects a <see cref="VoiceClient" /> to a microphone and speakers. Every device is optional. Start them one by one,
///     to know which one doesn't work.
/// </summary>
public sealed class VoiceDevices(VoiceClient voice, IAudioBackend devices) : IDisposable
{
    /// <summary>How much sound the speakers have ready ahead of time. That much later the player hears everything.</summary>
    public static readonly TimeSpan OutputBuffer = TimeSpan.FromMilliseconds(40);

    private IAudioStream? _microphone;
    private IAudioStream? _ownVoice;
    private byte[] _ownVoiceBytes = [];
    private BufferedWaveProvider? _ownVoiceSound;
    private IAudioStream? _speakers;

    /// <summary>Stops them all. The voice itself goes on.</summary>
    public void Dispose()
    {
        voice.Microphone.Sent -= PlayOwnVoice;

        _microphone?.Dispose();
        _microphone = null;
        _speakers?.Dispose();
        _speakers = null;
        _ownVoice?.Dispose();
        _ownVoice = null;
    }

    /// <summary>
    ///     A device stopped by itself, for example because it was unplugged. The default speakers take over until the chosen
    ///     ones are back. For a chosen microphone nothing takes over: the player is silent until it is back.
    /// </summary>
    public event Action<Exception>? Failed;

    /// <param name="deviceId">Null for the default.</param>
    public void StartSpeakers(string? deviceId = null)
    {
        _speakers = Start(new SteadyAudioStream(devices, deviceId,
            id => devices.OpenOutput(id, voice.Mixer.Output, OutputBuffer)), _speakers);
    }

    /// <param name="deviceId">Null for the default.</param>
    public void StartMicrophone(string? deviceId = null)
    {
        // nobody expects another microphone, such as that of a webcam, to be live: neither instead of the chosen one, nor
        // because the system has another default now
        deviceId ??= devices.DefaultInput();
        devices.Unmute(deviceId);
        var opened = new SteadyAudioStream(devices, deviceId,
            id => devices.OpenInput(id, Constants.MIC_SAMPLE_RATE, voice.Microphone.Add), false);
        opened.Failed += _ => voice.MicrophoneLost();
        _microphone = Start(opened, _microphone);
    }

    /// <summary>Plays the player's own transmissions on another device, usually for recording.</summary>
    /// <param name="deviceId">Null for the default.</param>
    public void StartOwnVoice(string? deviceId = null)
    {
        var sound = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1))
        {
            ReadFully = true,
            DiscardOnBufferOverflow = true
        };
        var current = new CurrentSound(sound.ToSampleProvider(), sound.ClearBuffer);
        // on the default speakers the player would hear themself
        var opened = new SteadyAudioStream(devices, deviceId,
            id => devices.OpenOutput(id, current, OutputBuffer), false);

        voice.Microphone.Sent -= PlayOwnVoice;
        _ownVoice = Start(opened, _ownVoice);
        _ownVoiceSound = sound;
        voice.Microphone.Sent += PlayOwnVoice;
    }

    private IAudioStream Start(IAudioStream opened, IAudioStream? previous)
    {
        previous?.Dispose();
        try
        {
            opened.Failed += ex => Failed?.Invoke(ex);
            opened.Start();
            return opened;
        }
        catch
        {
            opened.Dispose();
            throw;
        }
    }

    private void PlayOwnVoice(float[] samples)
    {
        if (_ownVoiceSound is not { } sound) return;
        var bytes = MemoryMarshal.AsBytes(samples.AsSpan());
        if (_ownVoiceBytes.Length < bytes.Length) _ownVoiceBytes = new byte[bytes.Length];
        bytes.CopyTo(_ownVoiceBytes);
        sound.AddSamples(_ownVoiceBytes, 0, bytes.Length);
    }
}