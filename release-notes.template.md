## Important Links
**Donations** - **Patreon**: https://www.patreon.com/ciribob or Paypal: https://tinyurl.com/srs-donate 

**Support** - Discord - https://discord.gg/vqxAw7H

## Installation and Update Instructions

**Download and run SRS-AutoUpdater.exe**

OR

Extract ALL the files from the "DCS-SimpleRadioStandalone.zip" (link below) zip into a temporary folder and just run the installer which'll replace any previous version installed automatically. 

## Changelog


## DCS / VR Compatible Overlay

The overlay has 5 states, full, small, small+volume, transmit/receive only & hidden, that you can cycle through by pressing **Control + Shift + Escape by default.**

The Full state has a title bar that you can click and drag the window around with. The window position will be saved for when DCS is next opened.

To change the overlay keys, or bind them to a joystick, go to **Options > Controls** in DCS and pick the **DCS-SRS** page. Besides cycling, it has bindings to show / hide the overlay and to jump straight to each state. The old hotkey setting in `Config\SRSConfig.lua` is no longer used.

## Troubleshooting / Support

Please ask on Discord https://discord.gg/baw7g3t

**Donation Link** - Patreon: https://www.patreon.com/ciribob or Paypal: https://tinyurl.com/srs-donate 

## Server Hosting
For the server you need to open TCP AND UDP PORTS 5002 unless you've changed the server port using the server config file. Ports must be opened manually using Port Forwarding or similar techniques.

Banned IPs are added to a file created where ever the server is run called banned.txt. To unban, just delete the IP from the file and restart the server.

The server will always open ONE PORT in two Protocols TCP and UDP - you can control this with the Config file. If you cant press PTT but everything else looks fine - this is why and indicated with the VoIP Green Plug 👍

### Contributors

Thanks to everyone who contributed to this release!

**Full Changelog**: https://github.com/ciribob/DCS-SimpleRadioStandalone/compare/...