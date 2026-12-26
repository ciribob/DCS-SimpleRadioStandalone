---
title: Build your own windows
parent: For developers
nav_order: 3
---

# Build your own SRS windows

For a desktop client in Avalonia, WPF or another toolkit. What the windows show and do is in **SRS.Client.ViewModels**, which knows no toolkit. You write the views, and a few small classes for what differs between desktops. Read [Build your own SRS client](build-your-own-client.md) first if you only need voice.

The examples to compare with are the WPF client, in `src/SRS.Client.WPF`, and the smaller, unfinished Avalonia one, in `src/SRS.Client.Avalonia` on the branch [`modernisation/avalonia-client`](https://github.com/ciribob/DCS-SimpleRadioStandalone/tree/modernisation/avalonia-client).

## What there is

| Window or page | View model | Refresh it every |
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

A server has the same in **SRS.Server.ViewModels**: `ServerViewModel`, refreshed every 200 ms. That is also what saves the text the user types.

**Refresh** means calling `Refresh()` from a timer. Radios, levels and who is talking change all the time, so there is no event for them. Properties only report real changes, so a refresh costs next to nothing.

## What you write

| Interface | For | Good to know |
|---|---|---|
| `IClientAudio` | Microphone, speakers, connection sounds | `VoiceDevices` and `VoicePreview` do the work for any `IAudioBackend`, see below |
| `IClientDialogs` | Every question and message, with your words | `AskAsync` is no unless the user says yes. `AskFolderAsync` and `AskProfileNameAsync` return null when the user gives up |
| `IClientWindows` | Opening and closing the other windows | Each `Toggle…` closes a window that is open. One overlay at a time |
| `IKeys` | Names of keys and actions, waiting for a press | `InputDevices` does the work for any `IInputBackend` |
| `OverlayWords` | The few words in the overlays | English if you leave it out |

`IAudioBackend` and `IInputBackend` are what differs between systems. For Windows there are `WasapiBackend` and `DirectInputBackend`, for Linux `MiniAudioBackend` and `LinuxInputBackend`, on the same branch. `NullAudioBackend` has no devices and is handy for tests.

## Threads

- Make `MainViewModel` on the thread of the user interface, after the toolkit has set `SynchronizationContext.Current`. It switches to that thread by itself when the connection changes.
- Call every `Refresh()` on that thread too.
- `KeyListener.Controls.Pressed` comes from the thread that reads the devices, and `InputDevices.Failed` as well. Switch before you touch a window.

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
            s => new VAICOMAdapter(s), s => new UDPCommandListener(s));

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

Another game than DCS: leave out the DCS lines and pass your own `IGameAdapter`. Without any, External AWACS mode still works.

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

`VoiceDevices` also deals with a headset that is unplugged and comes back.

## Keys

Make an `InputDevices` with your `IInputBackend`, and a `KeyListener` with the session and those devices. `KeyListener.Start(voice)` when connected, `Stop()` when not. It does push-to-talk and everything about radios. Two keys are left to you, because they open windows: `OverlayToggle` and `AwacsOverlayToggle`, from `Controls.Pressed`. That comes again and again while a key is held, so ignore it for half a second.

`IKeys.WaitForPressAsync` and `Rescan` go to the same `InputDevices`. Don't open the devices before they are needed.

## The views

- **Lights:** `RadioLight` and `ReceiveLight` say what a light means. The colours are yours.
- **Text the user edits:** call `BeginEdit()` when a frequency or transponder code gets the focus and `EndEdit()` when it loses it. In between, refreshing leaves the text alone.
- **Volume:** bind the slider both ways. It changes while the user drags.
- **Small overlay:** `RadioCount` says how many of its five radios to show, never fewer than three.
- **AWACS overlay:** call `Close()` when the window closes, or a radio in instructor mode stays an intercom.
- **Places of windows:** `AppSettings.In(settings)` keeps them in `global.cfg`, with what the user chose about the tray and the theme.

## Files

- **What comes with SRS** (`AudioEffects`, `RadioModels`, `awacs-radios.json`) has to be beside the program. The packages put it there. In this repository, import `src/ProgramFiles.props` in the project, and reference `src/SharedAudio/SharedAudio.csproj` for the native libraries, as `tools/SRS.Sample.Headless` does. Without them the connection ends right away, and the log says which one is missing.
- **What belongs to the user** (settings, profiles, favourites, presets) is in the current folder, as in every version of SRS.

## What isn't in the libraries

In this repository, `SRS.Client.Desktop` has what a desktop client needs besides its windows and isn't a package: sound and keys as above, which window is open, allowing only one instance, running as administrator, the arguments, the log file, bringing DCS to the front, checking that windows are on a screen, and WebRTC voice detection (`SRSClient.VoiceDetector`). Copy what you need. The tray icon is each program's own.
