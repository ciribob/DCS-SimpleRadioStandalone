---
title: Controls tab
parent: The client
nav_order: 2
---

# Controls tab

![The Controls tab](../images/client-controls.png)

Each function can have a **button** and a **modifier**. With a modifier, both have to be held. Keyboard, mouse buttons and joysticks work, and you can mix them.

- **Set:** press it, then the key or button. **Clear** removes it.
- The bindings belong to the selected [profile](profiles.md).
- **Rescan Controller Input Devices:** finds joysticks you have plugged in since SRS started.
- **Allow More Controller Input Devices:** for devices that don't show up. If others then stop working, turn it off again.
- **Allow XInput Controller:** for Xbox controllers.

{: .note }
Keys only work if the aircraft leaves the radios to SRS. Where the cockpit controls them, SRS ignores its own keys for radio switches and frequencies, so that both always agree. **ALWAYS allow SRS Hotkeys** changes that for the radio switch. See [SRS keys and cockpit controls](../dcs/keys.md).

## Talking

| Function | What it does |
|---|---|
| Push To Talk - PTT | Talks on the selected radio |
| Special Intercom Select & PTT | Talks on the intercom without changing the selected radio |

## Selecting a radio

| Function | What it does |
|---|---|
| Intercom Select | Selects the intercom |
| Radio 1 to Radio 10 | Selects that radio |
| Select Next Radio, Select Previous Radio | The next one that works |

With **Radio Switch works as Push To Talk (PTT)** in the settings, these keys also talk while you hold them.

## Tuning

These work on the selected radio, if it can be tuned in the overlay.

| Function | What it does |
|---|---|
| Up / Down 100, 10, 1, 0.1, 0.01, 0.001 MHz | Changes the frequency |
| Radio Channel Up, Radio Channel Down | The next [preset](presets.md) |
| Radio Volume Up, Radio Volume Down | The volume |
| Toggle Guard | Also listens on the guard frequency |
| Toggle Encryption | Turns [encryption](../dcs/encryption.md) on and off |
| Encryption Key Up, Encryption Key Down | Changes the key |

## Overlays and transponder

| Function | What it does |
|---|---|
| Overlay Toggle | Shows or hides the radio overlay |
| Awacs Toggle | Shows or hides the AWACS overlay |
| Transponder Power Toggle | On and off |
| Transponder IDENT Toggle | IDENT |

The overlay **inside** DCS has its own keys, see [Overlay inside DCS](../dcs/overlay.md).
