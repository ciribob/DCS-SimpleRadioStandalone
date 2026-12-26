---
title: Build your own windows
parent: For developers
nav_order: 3
---

# Build your own SRS windows

This page explains how to build a desktop client with Avalonia, WPF or another UI toolkit. **SRS.Client.ViewModels** contains the logic behind the windows and doesn't depend on any toolkit. You write the views, plus a few small classes for platform-specific parts. Read [Build your own SRS client](build-your-own-client.md) first if you only need voice.

For reference, see the WPF client, in `src/SRS.Client.WPF`, and the smaller, unfinished Avalonia one, in `src/SRS.Client.Avalonia` on the branch [`modernisation/avalonia-client`](https://github.com/ciribob/DCS-SimpleRadioStandalone/tree/modernisation/avalonia-client).

## Available view models

| Window or page | View model | Refresh interval |
|---|---|---|
| Main window | `MainViewModel`, with the pages below as properties | 100 ms |
| Connecting | `Connection`: `ToggleCommand`, `ServerAddress`, `IsConnected`, `HasFailed` | |
| Devices, volume, level meters, Audio Preview | `Audio` | with the main window |
| External AWACS mode | `ExternalAWACS` | with the main window |
| Lights for the game and LotATC | `Status` | with the main window |
| Favourites, settings, controls | `Favourites`, `Settings`, `Keys` | |
| Small overlay | `RadioOverlayViewModel` | 80 ms |
| AWACS overlay | `AWACSOverlayViewModel` | 80 ms |
| What works from the cockpit | `RadioCapabilitiesViewModel` | 1 s |
| Settings of the server | `ServerSettingsViewModel` | 1 s |
| Everyone on the server | `ClientListViewModel` | 3 s |

For a server, use `ServerViewModel` in **SRS.Server.ViewModels** and refresh it every 200 ms. The refresh also saves any text the user has typed.

**Refresh** means calling `Refresh()` from a timer. Radios, audio levels and active speakers change constantly, so there are no events for them. Properties only raise a change notification when their value really changes, so refreshing is cheap.

## What you need to write

| Interface | Purpose | Notes |
|---|---|---|
| `IClientAudio` | Microphone, speakers, connection sounds | `VoiceDevices` and `VoicePreview` do the work for any `IAudioBackend`, see below |
| `IClientDialogs` | Every question and message, with your words | `AskAsync` returns false unless the user agrees. `AskFolderAsync` and `AskProfileNameAsync` return null if the user cancels |
| `IClientWindows` | Opening and closing the other windows | Each `Toggle…` closes a window that is open. One overlay at a time |
| `IKeys` | Names of keys and actions, waiting for a press | `InputDevices` does the work for any `IInputBackend` |
| `OverlayWords` | The few words in the overlays | English if you leave it out |

`IAudioBackend` and `IInputBackend` contain the platform-specific code. For Windows, use `WasapiBackend` and `DirectInputBackend`, and for Linux `MiniAudioBackend` and `LinuxInputBackend` from the Avalonia branch. `NullAudioBackend` has no devices, which is useful for tests.

## Threads

- Create `MainViewModel` on the UI thread, after the toolkit has set `SynchronizationContext.Current`. It switches to that thread automatically when the connection changes.
- Call every `Refresh()` on that thread too.
- `KeyListener.Controls.Pressed` and `InputDevices.Failed` are raised on the thread that reads the devices. Switch to the UI thread before you access a window.

## Put it together

```csharp
using System;
using SRS.Adapters.DCS;
using SRS.Adapters.DCS.LotATC;
using SRS.Adapters.DCS.VAICOM;
using SRS.Audio.Devices;
using SRS.Client.Core;
using SRS.Client.ViewModels;
using SRS.Settings;
using SRS.Updates;

public sealed class ClientParts : IDisposable
{
    private readonly DCSAutoConnect _autoConnect;
    private readonly ClientSettingsStore _settings = new(""); // the current folder

    // on the thread of the user interface
    public ClientParts(IAudioBackend devices, IClientDialogs dialogs, IKeys keys,
        Func<ClientSession, IClientWindows> windows)
    {
        var session = new ClientSession(_settings);
        var client = new SRSClient(session, s => new DCSAdapter(s), s => new LotATCAdapter(s),
            s => new VAICOMAdapter(s), s => new UDPCommandListener(s),
            s => new WebSocketCommandListener(s, LotATCAdapter.PortFor));
        // without a client.VoiceDetector, voice detection on the intercom's hot mic only looks at the volume

        Main = new MainViewModel(client, new ClientAudio(devices, _settings), dialogs, windows(session),
            new CsvFavouriteServerStore(Environment.CurrentDirectory), keys, new GitHubUpdates());

        // DCS says which server it is on. The settings decide what comes of it
        _autoConnect = new DCSAutoConnect(() => DCSSettings.In(_settings).Current.DCSAutoConnectPort,
            Main.Connection.OfferAsync);
        _autoConnect.Start();
        _ = Main.CheckForUpdateAsync(); // can take seconds
    }

    public MainViewModel Main { get; }

    // when the main window closes. Stop your timers first, and close the other windows
    public void Dispose()
    {
        _autoConnect.Dispose();
        Main.Close();
        _settings.Dispose();
    }
}
```

To support a different game, leave out the DCS lines and pass your own `IGameAdapter`. External AWACS Mode also works without an adapter.

## Sound

This works with any `IAudioBackend`. The WPF client also starts its keys in `Start` and stops them in `Stop`, because push-to-talk belongs to the voice of one connection.

```csharp
using System.Collections.Generic;
using System.Linq;
using SRS.Audio.Devices;
using SRS.Client.Core.Voice;
using SRS.Client.ViewModels;
using SRS.Settings;

public sealed class ClientAudio(IAudioBackend backend, ClientSettingsStore settings) : IClientAudio
{
    private float _boost = 1;
    private VoiceDevices? _devices;
    private VoicePreview? _preview;
    private VoiceClient? _voice;

    // the first choice of each list has no id
    public IReadOnlyList<SoundDevice> Microphones { get; } = backend.Inputs() is { Count: > 0 } found
        ? Choices("Default microphone", found)
        : [];

    public IReadOnlyList<SoundDevice> Speakers { get; } = Choices("Default speakers", backend.Outputs());
    public IReadOnlyList<SoundDevice> OwnVoiceOutputs { get; } = Choices("None", backend.Outputs());

    public bool IsPreviewing => _preview != null;
    public float MicrophoneLevel => _preview?.MicrophoneLevel ?? _voice?.Microphone.Level ?? -100;
    public float SpeakerLevel => _preview?.SpeakerLevel ?? _voice?.Mixer.Level ?? -100;

    public float SpeakerBoost
    {
        set
        {
            _boost = value;
            if (_voice != null) _voice.Mixer.Boost = value;
            if (_preview != null) _preview.SpeakerBoost = value;
        }
    }

    // throw a SoundDeviceException when one can't be used: the connection ends, and ShowAudioProblemAsync tells the user
    public void Start(VoiceClient voice, ChosenDevices chosen)
    {
        _voice = voice;
        voice.Mixer.Boost = _boost;
        _devices = new VoiceDevices(voice, backend);
        _devices.StartSpeakers(chosen.Speakers);
        if (chosen.OwnVoice != null) _devices.StartOwnVoice(chosen.OwnVoice); // without a choice it is off
        if (Microphones.Count > 0) _devices.StartMicrophone(chosen.Microphone);
    }

    // also called without a Start
    public void Stop()
    {
        _voice?.Stop();
        _devices?.Dispose();
        _devices = null;
        _voice = null;
    }

    public void StartPreview(ChosenDevices chosen)
    {
        _preview = new VoicePreview(settings, backend) { SpeakerBoost = _boost };
        _preview.StartSpeakers(chosen.Speakers);
        _preview.StartMicrophone(chosen.Microphone);
    }

    public void StopPreview()
    {
        _preview?.Dispose();
        _preview = null;
    }

    public void PlayConnected() { }
    public void PlayDisconnected() { }

    private static List<SoundDevice> Choices(string none, IEnumerable<AudioDevice> devices)
    {
        return [new SoundDevice(null, none), .. devices.Select(device => new SoundDevice(device.Id, device.Name))];
    }
}
```

`VoiceDevices` also handles headsets that are unplugged and reconnected.

## Keys

Create an `InputDevices` with your `IInputBackend`, and a `KeyListener` with the session and those devices. `KeyListener.Start(voice)` when connected, `Stop()` when not. It handles push-to-talk and all radio functions. You need to handle two keys yourself, because they open windows: `OverlayToggle` and `AwacsOverlayToggle`, from `Controls.Pressed`. This event repeats while a key is held, so ignore repeats for half a second.

`IKeys.WaitForPressAsync` and `Rescan` go to the same `InputDevices`. Don't open the devices before they are needed.

## Views

- **Lights:** `RadioLight` and `ReceiveLight` describe the state of a light. You choose the colours.
- **Text the user edits:** call `BeginEdit()` when a frequency or transponder code gets the focus and `EndEdit()` when it loses it. In between, refreshing doesn't change the text.
- **Volume:** bind the slider both ways. It changes while the user drags.
- **Small overlay:** `RadioCount` says how many of its five radios to show, never fewer than three.
- **AWACS overlay:** call `Close()` when the window closes, or a radio in instructor mode stays an intercom.
- **Window positions:** `AppSettings.In(settings)` stores them in `global.cfg`, along with the tray and theme settings.

## Files

- **What comes with SRS** (`AudioEffects`, `RadioModels`, `awacs-radios.json`) must be next to the program. The packages copy these files for you. In this repository, import `src/ProgramFiles.props` in the project, and reference `src/SharedAudio/SharedAudio.csproj` for the native libraries, as `tools/SRS.Sample.Headless` does. If a library is missing, the connection fails immediately and the log says which one.
- **User files** (settings, profiles, favourites, presets) are stored in the current folder, as in every version of SRS.

## What the libraries don't include

In this repository, `SRS.Client.Desktop` contains the other parts that a desktop client needs. It isn't available as a package: sound and keys as above, which window is open, allowing only one instance, running as administrator, the arguments, the log file, bringing DCS to the front, checking that windows are on a screen, and WebRTC voice detection (`SRSClient.VoiceDetector`). You can copy the parts you need. Each program implements its own tray icon.
