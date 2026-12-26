---
title: Profiles
parent: The client
nav_order: 4
---

# Profiles

A profile contains your key bindings and the **profile settings**. The `default` profile always exists, and you can add others, for example one per aircraft.

Use **Create**, **Copy**, **Rename** and **Delete** on the **Settings** tab to manage them. The easiest way to start is to set up `default` first, and then copy it. A new profile isn't selected automatically, so choose it from the list before you change anything. A new profile isn't selected automatically, so choose it from the list before you change anything.

## A profile for each aircraft

Turn on **Auto Select Profile For Aircraft**. When you enter an aircraft, SRS looks for a profile in this order:

1. one for your **seat**: the aircraft's name, followed by `_` and the seat number, such as `F14_2` for the back seat
2. one with exactly the aircraft's name
3. one whose name is the **beginning** of the aircraft's name
4. `default`

Only letters and digits matter, so `F14` matches both `F-14A-135-GR` and `F-14B`, and `FA18` matches `FA-18C_hornet`. If you want separate profiles for two versions, use more of the name: `F14A` and `F14B`. Don't use `_` in a shortened name: `FA18C` works, `FA-18C_h` doesn't. Don't use `_` in a shortened name: `FA18C` works, `FA-18C_h` doesn't.

The General tab shows the name of your aircraft as **Unit**. You can also look it up under [Aircraft](../dcs/aircraft.md).

{: .warning }
Avoid short names that match the same aircraft, such as `F1` and `F16`. SRS might select `F1` for an F-16.

## Files

Each profile is a file next to the client, such as `default.cfg` or `F14.cfg`. To use a profile on another PC, copy the file there and **Create** a profile with the same name. You may have to set the joystick buttons again.

{: .new }
In 2.5.0.0, **Create** starts an empty profile even if there's already a file with that name. You may have to set the joystick buttons again.

{: .new }
In 2.5.0.0, **Create** starts an empty profile even if there's already a file with that name.
