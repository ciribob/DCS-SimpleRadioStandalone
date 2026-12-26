---
title: Unattended updates
parent: The server
nav_order: 5
---

# Unattended updates

A scheduled task can keep a Windows server up to date:

```
SRS-AutoUpdater.exe -server -restart -path="C:\srs"
```

| Option | What it does |
|---|---|
| `-server` | Asks nothing, and installs no scripts for DCS |
| `-path=` | The folder of SRS, the one with `Server` in it |
| `-restart` | Starts the server afterwards, also if it wasn't running |
| `-wait` | Ends only when the installation is done |
| `-beta` | Also takes beta versions |

If the newest version is already there, nothing happens.

{: .new }
Only servers in that folder are closed, once the download is ready, and they are started again as they were. Up to 2.5.0.0, the updater closed every SRS server on the computer straight away, even if there was nothing to update, and with `-restart` started it without its `server.cfg`.
