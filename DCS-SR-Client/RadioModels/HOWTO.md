# Radio presets.


Each json file in the list maps to a radio model.
The name of the file is the preset name, mapped through the `model` entry in the lua.
A blank or missing `model` entry is treated as the default ARC-210 radio; explicit `intercom` (or intercom-like modulation) uses the intercom model.

Radio model files use schema version `2`:

```json
{
    "version": 2
}
```

Version 2 `txEffect` contains the radio's own effects only. Microphone processing belongs to the station's `voicePreMic` profile and must not be duplicated at the start of `txEffect`.

Version 1 custom files are migrated in memory when loaded; the file on disk is not rewritten:
- A leading legacy microphone filter stage (`highpass`, `peak`, `lowpass`) is removed from `txEffect` so it is not applied twice.
- Missing `rxSensitivityDbm`/`rxNoiseFloorDbm` come from the same-name bundled model when available; otherwise they are derived from legacy `noiseGain` using `rxNoiseFloorDbm = noiseGain - 72.7` and `rxSensitivityDbm = rxNoiseFloorDbm + 10`.
- A warning naming the migrated file is logged.

Files with a version newer than `2` are skipped with an error.

## Receiver specification

Each radio model defines its receiver sensitivity and input-referred noise floor in dBm:

```json
{
    "rxSensitivityDbm": -95.7,
    "rxNoiseFloorDbm": -105.7
}
```

Both values are RF input-referred dBm values. `rxNoiseFloorDbm` drives receiver self-noise; `rxSensitivityDbm` is the minimum signal threshold for reception. The noise floor must be below the sensitivity.

The bundled values are derived from DCS radio presets. DCS `InnerNoise` is the RMS noise voltage into the 50 ohm input (`InputSD`), so:

```text
noiseFloorDbm = 10 * log10(InnerNoise² / 50 / 0.001)
sensitivityDbm = noiseFloorDbm + 10
```

The `noiseGain` field is legacy in version 2 files and ignored by receiver noise calculations. Version 1 files use it only as the migration fallback described above.

## Available effects
### Gain

Express a gain, in dB, on the source.
Positive for amplification, negative for attenuation.

```json
{
    "$type": "gain",
    "gain": 32
}
```

### CVSD

Applies a CVSD encoding effect on the source.
```json
{
    "$type": "cvsd"
}
```

### Filters

Applies a set of DSP filters on the source.

Available DSP filters are lowpass, highpass, and peak (think narrow bandpass).
If no q factor are specified, it's a first order pass.

Higher order are available by passing an order field, with the desired order - gives sharper cutoff.

```json
{
    "$type": "filters",
    "filters": [
        {
            "$type": "lowpass",
            "frequency": 1234,
            "q": 0.2
        },
        {
            "$type": "highpass",
            "frequency": 4321,
            "order" 12
        }
    ]
}
```

### Compressor
```json
{
    "$type": "compressor",
    "attack": 0.01,
    "makeUp": 6,
    "release": 0.2,
    "threshold": -33,
    "ratio": 1.176
}
```

gain and threshold expressed in dB.
Translating from DCS' presets, ratio = 1 / slope. Values in (0, 1] are treated as DCS slopes and converted automatically.
attack and release time are expressed in seconds.

### Sidechain Compressor
```json
{
    "$type": "sidechainCompressor",
    "attack": 0.01,
    "makeUp": 6,
    "release": 0.2,
    "threshold": -33,
    "ratio": 1.18,
    "sidechainEffect": {
      "$type": "filters",
      "filters": [
        {
          "$type": "highpass",
          "frequency": 709
        }
      ]
    }
}
```

gain and threshold expressed in dB.
Translating from DCS' presets, ratio = 1 / slope. Values in (0, 1] are treated as DCS slopes and converted automatically.
attack and release time are expressed in seconds.

sidechain is an effects chain applied on the same input signal that will go through the compressor.
That signal is only used to drive the compressor logic.

### Saturation
```json
{
    "$type": "saturation",
    "gain": 11,
    "threshold": -30
}
```

gain and threshold expressed in dB.
`gain` is used as the saturator drive.
`threshold` is negative dBFS and sets the saturation knee; it is folded into the effective drive as `gain - threshold`.
`outputGain` is an optional output trim in dB; it defaults to `-effectiveDrive` to keep the stage level roughly neutral.

### Post gain
DCS' `SoundFilters.Mic.postGain` setting is represented as a final `gain` effect at the end of the `txEffect` chain.
It defaults to `0` when not needed.

### Equalizer

Applies a set of parametric equalizer bands.

Available band types are `peaking`, `lowshelf`, `highshelf`, `lowpass`, `highpass`, `notch`, `bandpass`, and `allpass`.
`q` defaults to 0.707 when omitted.

```json
{
    "$type": "equalizer",
    "bands": [
        { "type": "highpass", "frequency": 40, "q": 0.707 },
        { "type": "peaking", "frequency": 1200, "q": 0.7, "gainDb": -9 },
        { "type": "lowpass", "frequency": 2500, "q": 0.707 }
    ]
}
```

### Chain

Applies a chain of effects, in the order they appear in the json, from top to bottom.
It enables complex effects to be built.

```json
{
    "$type": "chain",
    "effects": [
        {
            "$type": "saturation",
            "gain": 11,
            "threshold": -30
        },
        {
            "$type": "gain",
            "gain": -3
        },
        {
            "$type": "filters",
            "filters": [
                {
                    "$type": "lowpass",
                    "frequency": 1234
                },
                {
                    "$type": "highpass",
                    "frequency": 64,
                    "q": 0.1
                }
            ]
        }
    ]
}
```

Would apply a saturation, then an attenuation, then run a pass of filters with a first order lowpass then a highpass with a Q factor of 0.1.
