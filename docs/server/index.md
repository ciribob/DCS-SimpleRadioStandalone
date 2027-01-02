---
title: The server
nav_order: 8
---

# The server
{: .no_toc }

Everyone who wants to talk to each other connects to the same SRS server. It doesn't need DCS, and it doesn't have to run on the same computer as the DCS server.

1. TOC
{:toc}

## Choose a server

| | Server with a window | Command line server |
|---|---|---|
| Program | `SRS-Server.exe` | `SRS-Server-Commandline` |
| Runs on | Windows 11 | Windows and Linux (x64) |
| Best for | Your own PC | Rented servers, scripts, several servers at once |
| Details | [Server window](window.md) | [Command line server](command-line.md) |

They have the same features and use the same [`server.cfg`](settings.md).

## Start a server

1. Extract the release, or [install it](../install.md#without-dcs-or-for-a-server). In the installer, **untick the box for the DCS client scripts**. A server doesn't need them, and on a PC without DCS the installation fails if you leave it ticked.
2. Start `Server\SRS-Server.exe`. If Windows asks, allow it to use the network.
3. To test it, start the client on the same PC and connect to `127.0.0.1`.

## Let others connect

Players connect to port **5002** using **both TCP and UDP**. TCP carries the lists of players and radios, and UDP carries voice.

- **Windows Firewall:** allow the server on private and public networks.
- **Router:** forward port 5002, TCP and UDP, to the server's computer. SRS tries to do this automatically with UPnP. To prevent that, set `UPNP_ENABLED=false`.
- **Rented server:** open both in your provider's control panel.

Players don't need to open any ports.

If players can connect but can't hear anyone, UDP is being blocked.

## Connect your DCS players automatically

With one extra file on your DCS server, everyone who joins it is connected to your SRS server. See [Auto connect](auto-connect.md).

## Files

`server.cfg` is in the folder the server was started from, or wherever `-cfg=` points. The `Presets` folder goes next to it. The other files are next to the program:

| File | Contents |
|---|---|
| `server.cfg` | The [settings](settings.md) |
| `Presets\` | [Channels and radios for everyone](settings.md#presets-for-everyone) |
| `banned.txt` | Banned IP addresses, one per line |
| `clients-list.json` | Who is connected, if [turned on](settings.md#export-and-logs) |
| `serverlog.txt` | The log. Attach it when you ask for help |
| `yyyy-mm-dd-transmissionlog.csv` | Who talked and when, if [turned on](settings.md#export-and-logs) |
