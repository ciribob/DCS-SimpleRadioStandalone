---
title: Auto connect
parent: The server
nav_order: 4
---

# Auto connect
{: .no_toc }

With one file on your **DCS server**, everybody who joins it with SRS running is connected to your SRS server. Players don't need this file.

1. TOC
{:toc}

## Set it up

1. Copy `Scripts\DCS-SRS-AutoConnectGameGUI.lua` from the SRS download to `Saved Games\<your DCS server>\Scripts\Hooks`.
2. Open it and set your address:

```lua
SRSAuto.SERVER_SRS_HOST_AUTO = false
SRSAuto.SERVER_SRS_PORT = "5002"
SRSAuto.SERVER_SRS_HOST = "203.0.113.5" -- or srs.example.com
```

3. Restart the DCS server.

If the SRS server runs on the same computer as DCS, `SERVER_SRS_HOST_AUTO = true` saves you the address: only the port is sent, and players use the address of the DCS server.

The address must be the public one. With `127.0.0.1` each player would look for the server on their own PC.

## What players see

A message in the chat with the address. Their client then connects, or asks first if they turned that on. If SRS isn't running, DCS can start it, see [Options in DCS](../dcs/overlay.md#options-in-dcs).

## Frequencies in the chat

```lua
SRSAuto.CHAT_COMMANDS_ENABLED = true

SRSAuto.SRS_FREQUENCIES = {
    ["red"]= "ATC = 124, GCI = 126, Helicopters = 30FM",
    ["blue"]= "ATC = 251, GCI = 264, Helicopters = 30FM",
    ["neutral"]= ""
}
```

Players then type `-freq`, `-freqs` or `-frequencies` in the chat **to all** and get the list of their side.

## Remind players of SRS

```lua
SRSAuto.SRS_NUDGE_ENABLED = true
SRSAuto.SRS_NUDGE_TIME = 600  -- seconds between messages
SRSAuto.SRS_MESSAGE_TIME = 30 -- seconds it stays
SRSAuto.SRS_NUDGE_PATH = "C:\\SRS\\Server\\clients-list.json"
```

Players who aren't on SRS get a message from time to time. For this, the SRS server has to write its [list of clients](settings.md#export-and-logs), and the DCS server has to be able to read that file. You can change the text in `SRS_NUDGE_MESSAGE`, but don't use quotation marks in it.
