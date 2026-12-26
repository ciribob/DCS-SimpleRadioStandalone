---
title: Profiles
parent: The client
nav_order: 4
---

# Profiles

A profile has your keys and the **Profile settings**. You always have `default`, and can make others, for example one for each aircraft.

On the **Settings** tab, **Create**, **Copy**, **Rename** and **Delete** them. **Copy** is the quickest start: set up `default` first, and copy it.

## A profile for each aircraft

Turn on **Auto Select Profile For Aircraft**. When you enter an aircraft, SRS takes the first of these that exists:

1. a profile for your **seat**: the name, then `_` and the number of the seat, such as `F14_2` for the back seat
2. one with exactly the name of the aircraft
3. one the name of the aircraft **starts with**
4. `default`

Only letters and digits count, so `F14` fits `F-14A-135-GR` and `F-14B`, and `FA18` fits `FA-18C_hornet`. For different settings in two versions, use more of the name: `F14A` and `F14B`.

The name is that in **Unit** on the General tab, also listed under [Aircraft](../dcs/aircraft.md).

{: .warning }
Don't have two short names that both fit, such as `F1` and `F16`. An F-16 can get `F1`.

## Files

Each profile is a file beside the client, such as `default.cfg` or `F14.cfg`. Copy it there on another PC and **Create** a profile with the same name to use it.
