---
title: First steps
nav_order: 3
---

# First steps
{: .no_toc }

Ten minutes, once. After that SRS connects by itself.

## 1. Choose microphone and speakers

Start `SR-ClientRadio.exe` and open the **General** tab.

1. Pick your **microphone** and **speakers**.
2. Press **Audio Preview** and speak. You hear yourself as others will, with the radio effect.
3. Set the **speaker boost** until voices are easy to hear over the engine.
4. Press **Stop Preview**.

## 2. Bind push-to-talk

Open the **Controls** tab.

1. Next to **Push To Talk - PTT**, press **Set** and then the key or button.
2. Next to **Radio 1**, **Radio 2** and so on, set the keys that select a radio. One tab further, **Radio Switch works as Push To Talk** makes each of them select *and* talk. [Three ways to set it up](dcs/keys.md#three-ways-to-set-it-up) helps you choose.
3. **Overlay Toggle** shows the [radio overlay](client/overlays.md) over DCS.

{: .warning }
If DCS runs as administrator, SRS has to as well, or it can't see your keys while DCS is in front. Turn on **Require Admin** in the settings.

## 3. Fly

1. Join a multiplayer server that has SRS. The client connects by itself.
2. At the bottom of the **General** tab, **Server**, **VOIP** and **Game** turn green.
3. Set the frequency in your cockpit, select that radio, hold push-to-talk and speak.

If your aircraft has no real radios, as in Flaming Cliffs, set the frequency in the overlay.

## 4. Try it without other players

Most servers have test frequencies, usually **247.2 AM** and **120.3 AM**. Talk on one and you hear yourself.

## If nobody hears you

Look at the overlay while you talk. The light of a radio changes when it sends. If it doesn't, the key isn't bound or the wrong radio is selected. If it does, compare frequency, **AM or FM**, and encryption with the others. More in [Troubleshooting](troubleshooting.md).
