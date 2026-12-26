---
title: Auto connect
parent: The server
nav_order: 4
---

# Auto connect
{: .no_toc }

A script on your **DCS server** tells players which SRS server to use, so that their client connects by itself when they join. Players don't need this file.

1. TOC
{:toc}

## Set it up

1. Copy `Scripts\DCS-SRS-AutoConnectGameGUI.lua` from the SRS download to `Saved Games\<your DCS server>\Scripts\Hooks`.
2. Open the file and enter the address of your SRS server:

   ```lua
   SRSAuto.SERVER_SRS_HOST_AUTO = false
   SRSAuto.SERVER_SRS_PORT = "5002"
   SRSAuto.SERVER_SRS_HOST = "203.0.113.5" -- or srs.example.com
   ```

3. Restart the DCS server.

Use the public address of the SRS server. If you enter `127.0.0.1`, each player's client looks for the server on their own PC.

If the SRS server runs on the same computer as DCS, you can set `SERVER_SRS_HOST_AUTO = true` instead of entering an address. The script then only sends the port, and players use the address of the DCS server.

## What players see

Players get a chat message with the address. Their client then connects, or asks first if they've turned on that setting. If SRS isn't running, DCS can start it, see [Options in DCS](../dcs/overlay.md#options-in-dcs).

## Show frequencies in the chat

```lua
SRSAuto.SRS_FREQUENCIES = {
    ["red"]= "ATC = 124, GCI = 126, Helicopters = 30FM",
    ["blue"]= "ATC = 251, GCI = 264, Helicopters = 30FM",
    ["neutral"]= ""
}
```

When a player types `-freq`, `-freqs` or `-frequencies` in the **all** chat, they get the list for their side. This always works: `CHAT_COMMANDS_ENABLED` in the file has no effect at the moment.

## Remind players to use SRS

```lua
SRSAuto.SRS_NUDGE_ENABLED = true
SRSAuto.SRS_NUDGE_TIME = 600  -- seconds between messages
SRSAuto.SRS_MESSAGE_TIME = 30 -- how many seconds a message stays
SRSAuto.SRS_NUDGE_PATH = "C:\\SRS\\Server\\clients-list.json"
```

This sends a regular message to players who aren't connected to SRS. For it to work, the SRS server must [export its list of clients](settings.md#export-and-logs), and the DCS server must be able to read that file. You can change the message in `SRS_NUDGE_MESSAGE`, but don't use quotation marks or apostrophes in it.
