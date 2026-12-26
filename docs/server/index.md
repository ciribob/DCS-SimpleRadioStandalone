---
title: The server
nav_order: 8
---

# The server
{: .no_toc }

SRS needs one server that everybody connects to. It doesn't need DCS, and it doesn't have to run on the computer of the DCS server.

1. TOC
{:toc}

## Which one

| | With a window | Without a window |
|---|---|---|
| Program | `SRS-Server.exe` | `SRS-Server-Commandline` |
| Runs on | Windows 11 | Windows and Linux (x64) |
| For | Your own PC | Rented servers, scripts, several servers |
| More | [Server window](window.md) | [Command line server](command-line.md) |

Both do the same and read the same [`server.cfg`](settings.md).

## Start one

1. Unpack the release, or install it with the [auto updater](../install.md#without-dcs-or-for-a-server). In the installer, **untick the box for the DCS client scripts**: a server doesn't need them, and without DCS on the PC nothing is installed otherwise.
2. Start `Server\SRS-Server.exe`. If Windows asks, allow it on the network.
3. Connect with a client on the same PC: address `127.0.0.1`.

## Let others in

Players connect to port **5002**, with **TCP and UDP**. Both are needed: TCP for the list of players and radios, UDP for voice.

- **Windows firewall:** allow the server on private and public networks.
- **Router:** forward 5002 TCP and UDP to the computer of the server. SRS tries this by itself with UPnP. Turn that off with `UPNP_ENABLED=false`.
- **Rented server:** open both in the control panel of the host.

Players don't open any ports.

If they connect but hear nobody, UDP doesn't get through.

## Connect the players of your DCS server

With one more file on the DCS server, everybody who joins it is connected to your SRS server. See [Auto connect](auto-connect.md).

## Files of the server

`server.cfg` is in the folder the server was started in, or where `-cfg=` says. The others are beside the program, except for `Presets`, which belongs beside `server.cfg`:

| File | What it is |
|---|---|
| `server.cfg` | The [settings](settings.md) |
| `banned.txt` | Banned addresses, one on each line |
| `clients-list.json` | Who is connected, if [turned on](settings.md#export-and-logs) |
| `serverlog.txt` | What happened. Useful when you ask for help |
| `yyyy-mm-dd-transmissionlog.csv` | Who talked when, if [turned on](settings.md#export-and-logs) |
| `Presets\` | [Channels and radios for everybody](settings.md#presets-for-everybody) |
