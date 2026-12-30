# Station Profiles

Station profiles describe the platform/operator audio input rather than the radio archetype.

Each JSON file in this folder is keyed by the normalized `ambient.abType` (lowercase, alphanumeric plus `-` and `_`).
Unknown types fall back to a hardcoded modern-jet profile.

```json
{
    "version": 1,
    "ambient": "f16",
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
            "voicePreMic": { "$type": "chain", "effects": [] },
            "ambientPreMic": { "$type": "chain", "effects": [] }
        }
    }
}
```

- `ambient` is the ambient loop/track name. The per-frame `ambient.vol` from client metadata controls its level; `vol == 0` disables it.
- `voicePreMic` is applied to decoded voice before mixing with ambient.
- `ambientPreMic` is applied to the ambient track before mixing with voice.
- `seats` entries override the station defaults for the matching client `Seat` index.
- Empty effect lists (`effects: []` or `filters: []`) represent disabled processing.
- DCS `Res = 0` is represented as a second-order Butterworth filter with `q: 0.707`; omit `q` only for genuinely first-order filters.
