# Stations

A station is where somebody talks from: a cockpit, a vehicle or a control room. It decides which microphone the voice goes
through, and how much of the noise around it gets in. Listeners can switch this off with "Enable Microphone and Mask Effects".

## `stations.json`

```json
{
  "fa18": { "microphone": "mask-modern" },
  "JTAC-Operator": { "microphone": "handset", "sound": "control-room", "volume": 0.05 }
}
```

The name is the unit (`UH-1H`) or slot (`JTAC-Operator`, `Tactical-Commander`, `Game-Master`, `Observer`, `EAM`), or else
the `abType` of the cockpit sound. The unit comes first. Without a station, the voice stays as it is.

| Field | Meaning |
|---|---|
| `microphone` | The name of a file in `Microphones` |
| `sound` | Optional: a sound from `AudioEffects/Ambient`, instead of the one the sender names |
| `volume` | The loudness of that sound compared with the voice |

## `Microphones/*.json`

Several stations can share one. It has two parts, with the same effects as the radio models (see `RadioModels/HOWTO.md`):

- **`voice`**: what the microphone does to the voice.
- **`background`**: how much of the noise around the person gets in, and which part of it.

## Where the numbers come from

`MICROPHONES.md` has what was found on each microphone and mask, which aircraft used them, and the sources. Many values are
estimates, and "guess" in `stations.json` means that no source was found. Corrections are welcome.
