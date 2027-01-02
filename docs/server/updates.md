---
title: Unattended updates
parent: The server
nav_order: 5
---

# Unattended updates

You can keep a Windows server up to date with a scheduled task that runs the auto updater:

```
SRS-AutoUpdater.exe -server -restart -path="C:\srs"
```

| Option | What it does |
|---|---|
| `-server` | Runs without any questions, and doesn't install the DCS scripts |
| `-path=` | The SRS folder, which contains the `Server` folder. Required |
| `-restart` | Starts the server with a window afterwards, even if no server was running before |
| `-wait` | Doesn't exit until the installation has finished |
| `-beta` | Includes beta versions and release candidates, such as `2.6.0-rc.1` |

The task needs administrator rights. If you already have the latest version, nothing happens. The exit code is 0 if there was nothing to do or the update worked, and 1 if the download or, with `-wait`, the installation failed.

{: .new }
The updater only stops the servers in that folder. It does so after the download has finished, and then restarts them with the same options. In 2.5.0.0, it immediately stopped every SRS server on the computer, even if there was no update, and `-restart` started the server without its `server.cfg`. The first update from 2.5.0.0 or 2.5.0.1 still works that way, so check afterwards that your servers are running.
