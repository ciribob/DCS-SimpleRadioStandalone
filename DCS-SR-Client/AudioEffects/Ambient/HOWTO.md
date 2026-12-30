# Cockpit sounds

Behind the voice of a transmission, SRS plays the cockpit it comes from. The aircraft's Lua script names the sound, for
example `_data.ambient = {vol = 0.3, abType = 'fa18', open = true}`.

| File | What it is |
|---|---|
| `fa18.wav` | A recording. 48 kHz, 16 bit, mono |
| `fa18.json` | The model that was made from it. SRS generates the sound from this, so that it never repeats |

Without a model, or if there is a mistake in it (see `clientlog.txt`), SRS repeats the recording.

## Add or change a sound

1. Record 10 to 20 seconds of the cockpit in level flight at cruise power, with the canopy closed and nobody talking.
   Nothing should change during the recording, and there should be no warning sounds.
2. Save it here as a WAV file with the format above, in lower case.
3. Make the model, from the folder of the solution:

   ```pwsh
   dotnet run tools/MakeCockpitSound.cs -- DCS-SR-Client/AudioEffects/Ambient/fa18.wav
   ```

   For a helicopter, add roughly how many rotor blades pass in a second: the number of blades × the turns per minute / 60.
   The Huey has 2 blades and 330 turns per minute, so 11:

   ```pwsh
   dotnet run tools/MakeCockpitSound.cs -- DCS-SR-Client/AudioEffects/Ambient/uh1.wav@11
   ```

4. Use the name of the file as `abType` in the Lua script of the aircraft.

The loudness of the recording doesn't matter: `vol` decides that.

## What the scripts send

| Field | Meaning |
|---|---|
| `abType` | The name of the files |
| `vol` | The loudness compared with the voice: 0 with the engine off, up to 0.2 with the canopy or door closed, 0.3 or more with it open |
| `open` | `true` if the canopy or door is open. SRS then makes the sound brighter |
| `engineOn` | Added to every aircraft by `DCS-SimpleRadioStandalone.lua`, from `vol`. A script can also set it itself |

The microphone that the voice and this sound go through is set in `Stations/HOWTO.md`.

Older versions only know `abType` and `vol`, so `vol` always has to be right. If `open` or `engineOn` is missing, SRS goes
by `vol`.

## The model

```json
{
  "noise": [-20.6, -15.0, "... 29 numbers"],
  "tones": [{ "frequency": 2315.7, "level": -29.4 }],
  "rotor": { "bladesPerSecond": 11.24, "loudness": [0.5, 0.5, "... 24 numbers"] }
}
```

All levels are in dB, where 0 dB is the loudness of the whole sound.

- **`noise`**: the level in bands of a third of an octave: 25, 31, 39, 50, 63 Hz and so on, up to 16 kHz.
- **`tones`**: up to 8 whistles, in Hz.
- **`rotor`**: only for helicopters. `loudness` is how the noise swells while one blade passes.
