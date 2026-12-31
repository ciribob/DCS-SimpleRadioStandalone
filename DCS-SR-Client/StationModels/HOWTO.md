# Station Profiles

Station profiles describe the platform/operator audio input rather than the radio archetype.

Each JSON file in this folder is keyed by the normalized `ambient.abType` (lowercase, alphanumeric plus `-` and `_`).
Unknown types fall back to a hardcoded modern-jet profile.

```json
{
    "version": 1,
    "ambient": "f16",
    "ambientReferenceDb": -16.5,
    "voicePreMic": {
        "$type": "chain",
        "effects": [
            {
                "$type": "filters",
                "filters": [
                    { "$type": "highpass", "frequency": 1700, "q": 0.53 },
                    { "$type": "peak", "frequency": 2801, "q": 0.5, "gain": 5 },
                    { "$type": "lowpass", "frequency": 5538, "q": 0.707 }
                ]
            }
        ]
    },
    "ambientPreMic": {
        "$type": "chain",
        "effects": [
            {
                "$type": "equalizer",
                "bands": [
                    { "type": "highpass", "frequency": 40, "q": 0.707 },
                    { "type": "peaking", "frequency": 1200, "q": 0.7, "gainDb": -9 },
                    { "type": "lowpass", "frequency": 2500, "q": 0.707 }
                ]
            },
            { "$type": "gain", "gain": -6 }
        ]
    },
    "seats": {
        "0": {
            "ambient": "f16",
            "ambientReferenceDb": -16.5,
            "voicePreMic": { "$type": "chain", "effects": [] },
            "ambientPreMic": { "$type": "chain", "effects": [] }
        }
    }
}
```

- `ambient` is the ambient loop/track name.
- `ambientReferenceDb` is the calibrated full-reference ambient level relative to speech, measured after `ambientPreMic`. It defaults to `-16.5` dB.
- Per-frame `ambient.gainOffsetdB` is an offset from the station reference; the final ambient level is capped at `0` dB relative to speech. Legacy `ambient.vol` is supported as a fallback (`0.15` maps to the station reference).
- `voicePreMic` is applied to decoded voice before mixing with ambient.
- `ambientPreMic` is applied to the ambient track before mixing with voice and before final level normalization.
- `seats` entries override the station defaults for the matching client `Seat` index.
- Empty effect lists (`effects: []` or `filters: []`) represent disabled processing.
- DCS `Res = 0` is represented as a second-order Butterworth filter with `q: 0.707`; omit `q` only for genuinely first-order filters.
