---
title: Controls tab
parent: The client
nav_order: 2
---

# Controls tab

![The Controls tab](../images/client-controls.png)

You can bind each function to a **button** and an optional **modifier**. If you set a modifier, you have to hold both. Keyboard keys, joystick buttons and mouse buttons (except the left one) all work, and you can combine them.

Your keys only work while SRS is connected to a server.

- Press **Set**, then the key or button you want. **Clear** removes a binding.
- Bindings belong to the selected [profile](profiles.md).
- **Rescan Controller Input Devices** finds joysticks that you plugged in after starting SRS.
- **Allow More Controller Input Devices** (on the Settings tab) helps if a device isn't detected. Restart SRS after changing it. If other devices stop working, turn it off again.
- **Allow XInput Controller** (on the Settings tab) is for Xbox controllers. Restart SRS after changing it.

{: .note }
In some aircraft, the cockpit controls the radios. SRS then ignores its own keys for selecting and tuning them, so that it always matches the cockpit. **ALWAYS allow SRS Hotkeys** lets your SRS keys select radios anyway. See [SRS keys and cockpit controls](../dcs/keys.md).

## Talking

| Function | What it does |
|---|---|
| Push To Talk - PTT | Transmits on the selected radio |
| Special Intercom Select & PTT | Transmits on the intercom, without changing the selected radio |

## Selecting a radio

| Function | What it does |
|---|---|
| Intercom Select | Selects the intercom |
| Radio 1 to Radio 10 | Selects that radio |
| Select Next Radio, Select Previous Radio | Steps through the available radios |

If **Radio Switch works as Push To Talk (PTT)** is on, the keys for the intercom and for Radio 1 to 10 also transmit while you hold them.

## Tuning

These functions change the selected radio, if you can tune it in the overlay.

| Function | What it does |
|---|---|
| Up / Down 100, 10, 1, 0.1, 0.01, 0.001 MHz | Changes the frequency |
| Radio Channel Up, Radio Channel Down | Selects the next or previous [preset channel](presets.md). Doesn't work if the cockpit selects the radio |
| Radio Volume Up, Radio Volume Down | Changes the volume |
| Toggle Guard | Turns the guard receiver on or off |
| Toggle Encryption | Turns [encryption](../dcs/encryption.md) on or off |
| Encryption Key Up, Encryption Key Down | Changes the encryption key |

## Overlays and transponder

| Function | What it does |
|---|---|
| Overlay Toggle | Shows or hides the radio overlay |
| Awacs Toggle | Shows or hides the AWACS overlay |
| Transponder Power Toggle | Turns the transponder on or off |
| Transponder IDENT Toggle | Turns IDENT on or off |

The overlay **inside** DCS has its own key bindings, see [Overlay inside DCS](../dcs/overlay.md).
