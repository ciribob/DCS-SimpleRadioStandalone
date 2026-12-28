using System;
using System.Collections.Generic;
using NAudio.Wave;

namespace SRS.Audio.Devices;

/// <param name="Id">Identifies the device on this computer, also after a restart. Settings keep it.</param>
/// <param name="Name">What the player knows it as.</param>
public sealed record AudioDevice(string Id, string Name);

/// <summary>Gets a stretch of recorded sound. It is only valid during the call.</summary>
public delegate void AudioCaptured(ReadOnlySpan<float> samples);

/// <summary>One way to reach the microphones and speakers of a computer.</summary>
public interface IAudioBackend
{
    IReadOnlyList<AudioDevice> Inputs();
    IReadOnlyList<AudioDevice> Outputs();

    /// <summary>Whether a microphone or speakers with this id could be opened now. Cheap enough to ask all the time.</summary>
    bool IsAvailable(string deviceId);

    /// <summary>The id of the microphone the system uses by default now. Null if there is none, or the system doesn't say.</summary>
    string? DefaultInput()
    {
        return null;
    }

    /// <summary>
    ///     Turns on a microphone that is muted in the system, because the user is about to use it. Not when it is opened again
    ///     later: then the user may have muted it on purpose.
    /// </summary>
    /// <param name="deviceId">Null for the one the system uses by default.</param>
    void Unmute(string? deviceId)
    {
    }

    /// <summary>Opens a microphone. Nothing is recorded before <see cref="IAudioStream.Start" />.</summary>
    /// <param name="deviceId">Null for the one the system uses by default.</param>
    /// <param name="sampleRate">What <paramref name="captured" /> gets, always mono.</param>
    /// <param name="captured">Called on a thread of the device, always the same one. It must not block.</param>
    IAudioStream OpenInput(string? deviceId, int sampleRate, AudioCaptured captured);

    /// <summary>Opens speakers. Nothing is played before <see cref="IAudioStream.Start" />.</summary>
    /// <param name="deviceId">Null for the one the system uses by default.</param>
    /// <param name="source">Mono or stereo at any rate. Read on a thread of the device, so it must not block.</param>
    /// <param name="buffer">How much sound is ready ahead of time. Less means less delay, but gaps on a busy computer.</param>
    IAudioStream OpenOutput(string? deviceId, ISampleProvider source, TimeSpan buffer);
}

/// <summary>An open microphone or speaker. Disposing it stops it, and its thread is done afterwards.</summary>
public interface IAudioStream : IDisposable
{
    void Start();

    /// <summary>
    ///     The device stopped by itself, for example because it was unplugged. It doesn't come back: <see cref="SteadyAudioStream" /> does that. Not raised after
    ///     <see cref="IDisposable.Dispose" />.
    /// </summary>
    event Action<Exception> Failed;
}