---
title: Aircraft integration
parent: For developers
nav_order: 1
---

# Aircraft integration
{: .no_toc }

SRS learns about the radios of an aircraft from a small Lua script. It runs in DCS five times a second, reads the cockpit and fills in a table. This page shows how to write one, and the two ways to give it to players.

1. TOC
{:toc}

## Two ways to deliver it

| | **In your mod** | **In SRS** |
|---|---|---|
| Needs an SRS release | **No** | Yes |
| Who maintains it | You, together with the mod | You send changes to the SRS project |
| Works for | Mods in `Saved Games\DCS\Mods\Aircraft` or `Mods\Tech` | Everything, also the modules of Eagle Dynamics and their partners |
| Players get it | With your mod | With the next SRS update |
| Own cockpit sound and radio models | Players copy them by hand | Come with SRS |
| Where | `Mods\Aircraft\MyMod\SRS\autoload.lua` | `Scripts\DCS-SRS\Scripts\DCS-SRS-Modules\MyAircraft.lua` |
| Best for | Community mods | Official modules, and mods that many people fly |

The script itself is the same. Start with the first, and offer it to SRS later if you like. If both exist, the one in the mod wins.

## Five levels of integration

How good it gets depends on what the cockpit gives you:

| Level | How the script reads the radios | What works | Examples | Effort |
|---|---|---|---|---|
| **0. Nothing** | No script | Four general radios in the overlay | Any unknown aircraft | None |
| **1. Overlay only** | Not at all: names, ranges and first frequencies are fixed | Everything by hand in the overlay | F-15C, Su-27, A-10A | An hour |
| **2. Standard devices** | `is_on()` and `get_frequency()` of the radio devices, and the positions of knobs and switches | Frequency, volume, guard, radio switch, push-to-talk, transponder | **UH-1H**, P-51D, Mi-8, F-86F | A day |
| **3. Displays and parameters** | Also the text on displays, or parameters of the cockpit | What only a display shows, such as channels, guard or encryption keys | F/A-18C, AH-64D, AV-8B, AH-6J | Days. Breaks when a display changes |
| **4. Made for it** | The module has functions for SRS on its own devices | Everything, exactly as the aircraft does it, also with several crew members | **F-14**, F-4E, MB-339, JF-17 | Little for SRS, but the maker of the module has to add the functions |

If you **make** the aircraft, aim for level 4: it is the least work in total, and it keeps working. If you don't, use 2, and 3 for what is missing.

## The way that needs no SRS release

1. Copy `Scripts\DCS-SRS\Scripts\DCS-Plugin-Example\SRS` from the SRS download to `Saved Games\DCS\Mods\Aircraft\MyMod\`, so that there is `MyMod\SRS\autoload.lua`.
2. Change it:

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

3. The name in `SR.exporters["..."]` must be exactly what DCS calls the unit. Without a script, SRS shows it as **Unit** at the bottom of the client. If your mod has several versions, add a line for each.
4. Start a mission again. SRS reads the scripts at the start of every mission, so you don't have to restart DCS.
5. Watch the overlay, and look for `SRS` in `Saved Games\DCS\Logs\dcs.log`. If your script has an error, it is there, and SRS goes on without it.

Players get it with your mod, and need nothing else than SRS itself.

{: .warning }
Mods share the same global names. Make your functions and variables `local`.

## The way with an SRS release

1. Add `Scripts\DCS-SRS\Scripts\DCS-SRS-Modules\MyAircraft.lua`. It looks the same as above.
2. If you need them, add
   - a **cockpit sound**: a WAV file, 48 kHz, 16 bit, mono, in `src\SRS.Audio\Files\AudioEffects\Ambient`
   - a **radio model** in `src\SRS.Audio\Files\RadioModels`, and its name in `SR.RadioModels`
3. Format it with [StyLua](https://github.com/JohnnyMorganz/StyLua) 2.1.0: `stylua .`
4. Open a pull request on [GitHub](https://github.com/ciribob/DCS-SimpleRadioStandalone/pulls). Say what you tested in DCS: each radio, guard, push-to-talk and radio switch, and each seat.

To try it before that, copy the file to `Saved Games\DCS\Mods\Services\DCS-SRS\Scripts\DCS-SRS-Modules`. An SRS update replaces that folder.

## Example of level 2: UH-1H

No help from the module is needed. The Huey has standard radio devices, and every knob has an animation number:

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

The numbers are in the files of the module, `devices.lua` and `clickabledata.lua`, and in the Model Viewer.

It has limits: only the pilot has a radio switch in SRS, so for other seats the script sets `control = 0`, and they use their SRS keys.

## Example of level 4: F-14

The F-14 has radio devices of its own, and its makers gave them functions that say directly what SRS wants to know:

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

No positions of knobs, no guessing: if the makers change the cockpit, the functions still answer. Both crew members get the right state, although the controls are only in one seat.

### Functions to add to your own module

Give these to the devices of your radios, in Lua or C++:

| Function | Returns |
|---|---|
| `is_on()` | true if it has power and is switched on |
| `get_frequency()` | the frequency in Hz |
| `get_modulation()` | 0 for AM, 1 for FM |
| `get_volume()` | 0.0 to 1.0 |
| `is_guard_enabled()`, `get_guard_freq()` | whether it listens to guard, and where |
| `is_ptt_pressed()` | true while somebody talks on it |
| `is_encrypted()`, `get_encryption_key()` | true or false, and the number of the key |

The names are yours to choose, since you also write the script. Return `true` and `false` where the answer is yes or no: with 0 and 1, SRS ignores the whole message.

The MB-339 goes a step further: `get_srs_device_id(n)` tells the script the numbers of its devices, so they can change without breaking anything.

## What to fill in

The script gets `_data` with everything set to sensible values, and returns it.

| Field | What it is |
|---|---|
| `radios[1]` | The intercom. `modulation = 2` turns it on |
| `radios[2]` to `radios[11]` | The radios. SRS shows `radios[2]` as Radio 1 |
| `selected` | The radio the cockpit chose: 0 for the intercom, 1 for `radios[2]`, and so on. -1 for none |
| `ptt` | true while the push-to-talk in the cockpit is pressed |
| `control` | 1 if the cockpit chooses the radio, 0 if the player's keys in SRS do |
| `intercomHotMic` | true while the intercom is open |
| `capabilities` | What [**?** in the overlay shows](#what--shows) |
| `iff` | The transponder, see below |
| `ambient` | `{ vol = 0.2, abType = "f15" }`: the cockpit sound that others hear. `abType` is the name of the file, with letters, digits, `-` and `_` |

### What ? shows

Players press **?** in the overlay to see [what the cockpit controls](../dcs/keys.md#look-it-up-for-your-aircraft). SRS can't find that out by itself: it shows what your script says.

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

It is **only a description**: `capabilities` turns nothing on or off, so check that it says the same as the rest of the script. Fill it in for each seat, if seats differ. Without it, every line says that it isn't available.

### The fields of a radio

| Field | What it is |
|---|---|
| `name` | Shown to players, and the name of its [presets](../client/presets.md) |
| `freq` | In Hz. **1 means off** |
| `modulation` | 0 AM, 1 FM, 2 intercom, 3 disabled, 4 HAVEQUICK, 5 SATCOM, 6 MIDS, 7 SINCGARS |
| `secFreq` | Guard in Hz, or 0 |
| `volume` | 0.0 to 1.0 |
| `channel` | The number to show, or -1 |
| `freqMin`, `freqMax` | The range, for tuning in the overlay |
| `freqMode`, `volMode` | 0: the cockpit sets it. 1: the overlay does |
| `enc`, `encKey` | Encrypted or not, and the key |
| `encMode` | 0 none. 1 all in the overlay. 2 all in the cockpit. 3 switched in the cockpit, key in the overlay |
| `rtMode` | Retransmit: 0 cockpit, 1 overlay, 2 none |
| `simul` | true if it talks along with the selected one |
| `expansion` | true for a radio that players only get if the server has [Radio Expansion](../server/settings.md#what-players-can-do-and-see) on |
| `model` | How it sounds, such as `SR.RadioModels.AN_ARC164` |

### The transponder

`_data.iff = { status = 1, mode1 = 12, mode2 = -1, mode3 = 1200, mode4 = false, control = 0, mic = -1, expansion = false }`

- `status`: 0 off, 1 on, 2 IDENT
- `mode1`, `mode2`, `mode3`: the code, or -1 for off
- `control`: 0 the cockpit, 1 the overlay, 2 there is none
- `mic`: the number of the radio whose push-to-talk also sends IDENT, or -1

## Helpers

| Function | What it does |
|---|---|
| `SR.getRadioFrequency(device, step, ignoreOff)` | The frequency of a standard device in Hz, rounded to `step` (5000). 1 if it is off |
| `SR.getRadioModulation(device)` | 0 or 1 |
| `SR.getRadioVolume(device, argument, { min, max }, inverted)` | A volume knob, as 0.0 to 1.0 |
| `SR.getSelectorPosition(argument, step)` | The position of a rotary switch: 0, 1, 2 and so on |
| `SR.getButtonPosition(argument)` | The value of a switch as it is |
| `SR.getKnobPosition(device, argument, { min, max }, { from, to })` | A knob, on a scale of your own |
| `SR.nearlyEqual(a, b, difference)` | Animations are never exact |
| `SR.round(number, step)` | |
| `SR.getParam("NAME")` | A parameter of the cockpit, like `get_param_handle("NAME"):get()` |
| `SR.getListIndicatorValue(id)` | The texts of a display as a table |
| `SR.getAmbientVolumeEngine()` | The speed of the engine in percent, for the cockpit sound |
| `SR.lastKnownSeat` | 0 for the pilot, 1 and up for the others |

The script doesn't run in the environment of `Export.lua`. Put `Export.` in front of functions of DCS, such as `Export.GetDevice(0)` and `Export.LoGetModelTime()`, and use `SR.getParam` and `SR.getListIndicatorValue` instead of `get_param_handle` and `list_indication`.

It runs five times a second in the main thread of DCS. Read what you need and nothing more, because slow scripts cost frames.
