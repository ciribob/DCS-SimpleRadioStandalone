# Cockpit sounds

Everybody who hears a transmission also hears a bit of the cockpit it comes from. The aircraft's Lua script names the
sound and how loud it is, for example `_data.ambient = {vol = 0.3, abType = 'fa18', open = true}`.

| File | What it is |
|---|---|
| `fa18.wav` | A recording that repeats. 48 kHz, 16 bit, mono |
| `fa18.json` | A model, from which SRS generates the sound. Optional |

The model is used if there is one and the sender says how fast the engine turns. In all other cases the recording is
played: for senders with an older version, on an older server, and for aircraft without a model. So **every sound needs
a recording**, and a model is an improvement that can come later.

## What the scripts send

| Field | Meaning | Who sets it |
|---|---|---|
| `abType` | The name of the files | The script of the aircraft |
| `vol` | The loudness compared with the voice, at cruise power. 0 with the engine off | The script of the aircraft |
| `open` | `true` if the canopy or door is open | The script of the aircraft |
| `rpm` | Engine speed in percent, in steps of 10 | `DCS-SimpleRadioStandalone.lua`, for every aircraft |
| `speed` | Indicated airspeed in knots, in steps of 50 | `DCS-SimpleRadioStandalone.lua`, for every aircraft |

Every change is sent to everybody on the server, so the steps are coarse. Clients glide from one to the next.

## The model

Levels are in dB. **0 dB is as loud as the recording**: the cockpit at cruise, with the canopy closed. `vol` applies on top.

```json
{
  "version": 1,
  "engine": [
    { "rpm": 65, "pitch": 0.745, "tones": 4.2, "noise": [-44.1, -39.9, "... 29 numbers"] },
    { "rpm": 100, "noise": [-21.5, -13.5, "... 29 numbers"] }
  ],
  "air": { "speed": 372, "noise": [-21.6, -19.5, "... 29 numbers"] },
  "open": [-0.5, 0.3, "... 29 numbers"],
  "tones": [
    { "frequency": 2315.2, "level": -27.8 },
    { "frequency": 4914.9, "level": -28.3, "followsEngine": true }
  ],
  "rotor": { "rate": 10.8, "loudness": [["24 numbers"], [], [], []] }
}
```

- **`engine`**: the noise at different engine speeds, slowest first. In between, SRS blends them. Below the slowest, it
  fades away. The 29 numbers are the level in bands of a third of an octave: 25, 31, 39, 50, 63 Hz and so on, up to 16 kHz.
- **`air`** (optional): the noise of the air at one indicated airspeed. Half the speed is 6 dB less.
- **`open`** (optional): how much each band changes with the canopy or door open. The scripts already raise `vol` then, so
  this is what comes on top of that.
- **`tones`** (optional): whistles, in Hz.
  - With `followsEngine` it is the whine of the engine: `frequency` is the one at the last engine speed in the list,
    and `pitch` and `tones` of each engine speed say how much lower and louder it is there. Without it, it is a pump, a
    fan or electronics, and always the same.
  - `openLevel` is the level with the canopy open. `width` (Hz) makes it waver.
- **`rotor`** (helicopters): `rate` is how many blades pass in a second at the last engine speed in the list.
  `loudness` is how the noise swells while one passes, for four ranges: below 150, 600 and 2500 Hz, and above.

To try a model, change the file and restart SRS. An error in it is written to `clientlog.txt`, and the recording is played.
