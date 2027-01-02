---
title: Aircraft integration
parent: For developers
nav_order: 1
---

# Aircraft integration
{: .no_toc }

SRS gets information about an aircraft's radios from a small Lua script. It runs in DCS five times a second, reads the cockpit and fills in a table. This page explains how to write such a script, and the two ways to distribute it.

1. TOC
{:toc}

## Two ways to distribute it

| | **In your mod** | **In SRS** |
|---|---|---|
| Needs an SRS release | **No** | Yes |
| Who maintains it | You, together with the mod | You send changes to the SRS project |
| Works with | Mods in `Saved Games\DCS\Mods\Aircraft` or `Mods\Tech` | All aircraft, including modules by Eagle Dynamics and its partners |
| Players get it | With your mod | With the next SRS update |
| Custom cockpit sounds and radio models | Players copy them by hand. An SRS update removes sounds from `AudioEffects\Ambient`, but keeps radio models in `RadioModelsCustom` | Included with SRS |
| Where | `Mods\Aircraft\MyMod\SRS\autoload.lua` | `Scripts\DCS-SRS\Scripts\DCS-SRS-Modules\MyAircraft.lua` |
| Best for | Community mods | Official modules, and mods that many people fly |

The script itself is the same in both cases. You can start with your mod and contribute the script to SRS later. If both exist, SRS uses the one in the mod.

## Five levels of integration

How much you can support depends on what information the cockpit provides:

| Level | How the script reads the radios | What works | Examples | Effort |
|---|---|---|---|---|
| **0. Nothing** | No script | Four general radios in the overlay | Any unknown aircraft | None |
| **1. Overlay only** | Not at all: names, ranges and first frequencies are fixed | Everything by hand in the overlay | F-15C, Su-27, A-10A | An hour |
| **2. Standard devices** | `is_on()` and `get_frequency()` of the radio devices, and the positions of knobs and switches | Frequency, volume, guard, radio switch, push-to-talk, transponder | **UH-1H**, P-51D, Mi-8, F-86F | A day |
| **3. Displays and parameters** | Also the text on displays, or parameters of the cockpit | Information that only a display shows, such as channels, guard or encryption keys | F/A-18C, AH-64D, AV-8B, JF-17 | Days. Breaks when a display changes |
| **4. Made for it** | The module has functions for SRS on its own devices | Everything, exactly as in the aircraft, including multicrew | **F-14**, F-4E, MB-339 | Little for SRS, but the maker of the module has to add the functions |

If you're **developing** the aircraft, aim for level 4: it's the least work overall, and the most reliable. Otherwise, use level 2, and level 3 for anything that's missing.

## Include the script in your mod

1. Copy `Scripts\DCS-SRS\Scripts\DCS-Plugin-Example\SRS` from the SRS download to `Saved Games\DCS\Mods\Aircraft\MyMod\`, so that you have `MyMod\SRS\autoload.lua`.
2. Edit it:

```lua
local function exportMyAircraft(_data, SR)
    _data.capabilities = { dcsPtt = false, dcsIFF = false, dcsRadioSwitch = false, intercomHotMic = false, desc = "" }

    _data.radios[2].name = "AN/ARC-164 UHF"
    _data.radios[2].freq = SR.getRadioFrequency(24)
    _data.radios[2].modulation = 0
    _data.radios[2].volume = SR.getRadioVolume(0, 116, { 0.0, 1.0 }, false)
    _data.radios[2].model = SR.RadioModels.AN_ARC164

    _data.control = 0
    _data.selected = 1
    return _data
end

return {
    register = function(SR)
        SR.exporters["My-Aircraft"] = exportMyAircraft
    end,
}
```

3. The name in `SR.exporters["..."]` must be exactly what DCS calls the unit. You can see it as **Unit** at the bottom of the client's General tab. If your mod has several versions, add a line for each.
4. Restart the mission. SRS loads the scripts at the start of every mission, so you don't need to restart DCS.
5. Watch the overlay, and look for `SRS` in `Saved Games\DCS\Logs\dcs.log`. If your script fails while it runs, the error is logged there once per mission, and SRS sends whatever the script had filled in up to that point. If the file can't be loaded, only its path is logged.

Players get the script with your mod. Apart from SRS itself, they don't need anything else.

{: .warning }
All mods share the same global variables. Make your functions and variables `local`.

## Contribute the script to SRS

1. Add `Scripts\DCS-SRS\Scripts\DCS-SRS-Modules\MyAircraft.lua`. It looks the same as above.
2. If needed, add
   - a **cockpit sound**: a WAV file with a lower-case name, 48 kHz, 16 bit, mono, in `src\SRS.Audio\Files\AudioEffects\Ambient`
   - a **radio model** in `src\SRS.Audio\Files\RadioModels`, and its name in `SR.RadioModels`
   - a **station model** in `src\SRS.Audio\Files\StationModels`, if its cockpit or microphone should sound different from that of a modern jet
3. Format it with [StyLua](https://github.com/JohnnyMorganz/StyLua) 2.1.0: `stylua .`
4. Open a pull request on [GitHub](https://github.com/ciribob/DCS-SimpleRadioStandalone/pulls). Say what you tested in DCS: each radio, guard, push-to-talk and radio switch, and each seat.

To try it before that, copy the file to `Saved Games\DCS\Mods\Services\DCS-SRS\Scripts\DCS-SRS-Modules`. An SRS update replaces that folder.

## Example of level 2: UH-1H

This needs no help from the module's developers. The Huey has standard radio devices, and every knob has an animation number:

```lua
-- the FM radio is device 23, its volume is argument 37 and its power switch argument 23
_data.radios[2].name = "AN/ARC-131"
_data.radios[2].freq = SR.getRadioFrequency(23)
_data.radios[2].modulation = 1
_data.radios[2].volume = SR.getRadioVolume(0, 37, { 0.3, 1.0 }, true)
if SR.getButtonPosition(23) < 0.5 then
    _data.radios[2].freq = 1 -- off
end

-- the knob on the intercom panel chooses the radio
local switch = Export.GetDevice(0):get_argument_value(30)
if SR.nearlyEqual(switch, 0.3, 0.03) then
    _data.selected = 2
end

-- the trigger on the stick is push-to-talk
if SR.getButtonPosition(194) >= 0.1 then
    _data.ptt = true
end

_data.control = 1 -- the cockpit is in charge
```

You can find these numbers in the module's `devices.lua` and `clickabledata.lua`, and in the Model Viewer.

There are limits: SRS can only read the pilot's radio selector. For other seats, the script sets `control = 0`, so they use their SRS keys.

## Example of level 4: F-14

The F-14 has custom radio devices, and its developers added functions that directly provide the information SRS needs:

```lua
local ICS_device = Export.GetDevice(2)
local ARC159_device = Export.GetDevice(3)

_data.radios[2].name = "AN/ARC-159(V)"
_data.radios[2].freq = ARC159_device:is_on() and SR.round(ARC159_device:get_frequency(), 5000) or 1
_data.radios[2].modulation = ARC159_device:get_modulation()
_data.radios[2].volume = ARC159_device:get_volume()
_data.radios[2].secFreq = ARC159_device:is_guard_enabled() and 243.0 * 1000000 or 0
_data.radios[2].enc = ICS_device:is_arc159_encrypted()
_data.radios[2].encKey = ICS_device:get_ky28_key()
_data.radios[2].encMode = 2 -- all in the cockpit

if ARC159_device:is_ptt_pressed() then
    _data.selected = 1
    _data.ptt = true
end
```

There's no need to interpret knob positions. The functions keep working if the cockpit changes, and both crew members get the correct state even if the controls are only in one seat.

### Functions to add to your own module

Add functions like these to your radio devices, in Lua or C++:

| Function | Returns |
|---|---|
| `is_on()` | true if it has power and is switched on |
| `get_frequency()` | the frequency in Hz |
| `get_modulation()` | 0 for AM, 1 for FM |
| `get_volume()` | 0.0 to 1.0 |
| `is_guard_enabled()`, `get_guard_freq()` | whether guard is on, and its frequency |
| `is_ptt_pressed()` | true while someone transmits on it |
| `is_encrypted()`, `get_encryption_key()` | true or false, and the number of the key |

You can choose other names, since you also write the script. For yes-or-no values, return `true` or `false`. If you return 0 or 1, SRS ignores the whole message.

The MB-339 goes one step further: `get_srs_device_id(n)` tells the script the numbers of its devices, so its developers can change them without breaking the script.

## What to fill in

Your script receives `_data`, already filled with sensible defaults, and returns it.

| Field | What it is |
|---|---|
| `radios[1]` | The intercom. `modulation = 2` turns it on |
| `radios[2]` to `radios[11]` | The radios. SRS shows `radios[2]` as Radio 1. Only the first six entries exist already, so create any others yourself, such as `_data.radios[7] = {}` |
| `selected` | The radio selected in the cockpit: 0 for the intercom, 1 for `radios[2]`, and so on. -1 for none. With `control = 0`, it only applies when the player enters the aircraft |
| `ptt` | true while the push-to-talk in the cockpit is pressed |
| `control` | 1 if the cockpit selects the radio, 0 if the player's SRS keys do |
| `intercomHotMic` | true while the hot mic is on |
| `capabilities` | What [**?** in the overlay shows](#what--shows) |
| `iff` | The transponder, see below |
| `ambient` | `{ gainOffsetdB = 0, abType = "f15" }`: the cockpit sound that others hear. `gainOffsetdB` is how much louder than usual it is, in dB, such as 7 with the canopy open. Leave it out while the engine is off. Scripts with the older `vol = 0.15` still work. `abType` is the name of the sound file. It can contain letters, digits, `-` and `_` |

### What ? shows

Players press **?** in the overlay to see [what the cockpit controls](../dcs/keys.md#look-it-up-for-your-aircraft). SRS can't work this out by itself, so it shows what your script says.

```lua
_data.capabilities = { dcsPtt = true, dcsIFF = true, dcsRadioSwitch = true, intercomHotMic = true, desc = "Hot mic on INT switch" }
```

| Field | Set it to true if your script | Line in the window |
|---|---|---|
| `dcsPtt` | sets `ptt` from the cockpit | DCS PTT Controls |
| `dcsRadioSwitch` | sets `selected` from the cockpit, and `control = 1` | DCS Radio Switch Controls |
| `dcsIFF` | fills in `iff` from the cockpit | DCS IFF |
| `intercomHotMic` | can set `intercomHotMic` | Intercom Hot Mic |
| `desc` | A hint for players, such as a switch it needs. `""` for none | The text below |

This is **only a description**. It doesn't turn anything on or off, so make sure that it matches what the script does. If seats differ, set it for each seat. If you leave it out, every line says that the feature isn't available.

### The fields of a radio

| Field | What it is |
|---|---|
| `name` | Shown to players, and the name of its [presets](../client/presets.md) |
| `freq` | In Hz. **1 means off** |
| `modulation` | 0 AM, 1 FM, 2 intercom, 3 disabled, 4 HAVEQUICK, 5 SATCOM, 6 MIDS, 7 SINCGARS |
| `secFreq` | Guard in Hz, or 0 |
| `volume` | 0.0 to 1.0 |
| `channel` | The channel number to show, or -1 for none |
| `freqMin`, `freqMax` | The tuning range in the overlay |
| `freqMode`, `volMode` | 0 if it's set in the cockpit, 1 if it's set in the overlay |
| `enc`, `encKey` | Whether encryption is on, and the key |
| `encMode` | 0 no encryption. 1 controlled in the overlay. 2 fully controlled in the cockpit. 3 turned on in the cockpit, with the key set in the overlay |
| `rtMode`, `retransmit` | Retransmit: 0 cockpit, 1 overlay, 2 none. With 0, `retransmit` is true while it's on |
| `rxOnly` | true if it can only receive |
| `guardFreqMode` | 0 if guard is set in the cockpit, 1 if it's set in the overlay |
| `simul` | true if it transmits together with the selected radio |
| `expansion` | true for a radio that players only get if the server has [Radio Expansion](../server/settings.md#player-features) on |
| `model` | The radio model, which determines how it sounds, such as `SR.RadioModels.AN_ARC164` |

### The transponder

`_data.iff = { status = 1, mode1 = 12, mode2 = -1, mode3 = 1200, mode4 = false, control = 0, mic = -1, expansion = false }`

- `status`: 0 off, 1 on, 2 IDENT
- `mode1`, `mode2`, `mode3`: the code, or -1 for off
- `control`: 0 the cockpit, 1 the overlay, 2 there is none
- `mic`: the number of the radio that also triggers IDENT when it transmits, or -1

## Helpers

| Function | What it does |
|---|---|
| `SR.getRadioFrequency(device, step, ignoreOff)` | The frequency of a standard device in Hz, rounded to `step` (5000). 1 if it is off |
| `SR.getRadioModulation(device)` | 0 or 1 |
| `SR.getRadioVolume(device, argument, { min, max }, inverted)` | A volume knob, as 0.0 to 1.0 |
| `SR.getSelectorPosition(argument, step)` | The position of a rotary switch: 0, 1, 2 and so on |
| `SR.getButtonPosition(argument)` | The raw value of a switch or button |
| `SR.getKnobPosition(device, argument, { min, max }, { from, to })` | The position of a knob, converted to a scale you choose |
| `SR.nearlyEqual(a, b, difference)` | Compares two values. Animation values are never exact |
| `SR.round(number, step)` | Rounds to a multiple of `step` |
| `SR.getParam("NAME")` | A parameter of the cockpit, like `get_param_handle("NAME"):get()` |
| `SR.getListIndicatorValue(id)` | The texts of a display as a table, or `nil` if the display is off |
| `SR.getAmbientVolumeEngine()` | The speed of the engine in percent, for the cockpit sound |
| `SR.lastKnownSeat` | 0 for the pilot, 1 and up for the others |

The script doesn't run in the same environment as `Export.lua`. Put `Export.` in front of DCS functions, such as `Export.GetDevice(0)` and `Export.LoGetModelTime()`, and use `SR.getParam` and `SR.getListIndicatorValue` instead of `get_param_handle` and `list_indication`.

It runs five times a second on the main thread of DCS. Only read what you need, because slow scripts reduce the frame rate.
