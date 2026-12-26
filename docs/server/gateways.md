---
title: Gateways
parent: The server
nav_order: 7
---

# Gateways
{: .no_toc }

A gateway connects SRS to **another voice system**, so that people there and people on SRS talk on the same frequencies. Examples are the DIS Gateway for simulators, and the experimental [DCS voice gateway](../dcs-voice-gateway.md) for the voice chat built into DCS.

1. TOC
{:toc}

## How it works

```
Other voice system  <->  Gateway  <->  SRS server  <->  SRS clients
```

- The gateway is **one** connection to the SRS server.
- For each person on the other side it adds a **client of its own**, with name, side, aircraft and radios. They show up in the client list like anybody else.
- It gets **everything** that is said on the server, on every frequency and both sides, because it has to decide who on the other side hears it.
- When it disconnects, all the people it added disappear.

## Which gateways may connect

Because a gateway hears both sides, the server decides which it trusts:

| The gateway runs | Allowed |
|---|---|
| on the same computer as the SRS server | Always |
| at an address in `GATEWAY_ALLOWED_IPS` | Yes |
| anywhere else | Only with `ALLOW_GATEWAYS=true` |

`GATEWAY_ALLOWED_IPS` takes addresses, ranges and networks, separated by commas:

```ini
GATEWAY_ALLOWED_IPS=203.0.113.7, 192.168.1.0/24, 10.0.0.10-10.0.0.20
```

or `--gatewayAllowedIPs=203.0.113.7` on the command line. Write each address in full, without names. Restart the gateway after a change.

If a gateway isn't allowed, the server ignores the people it speaks for, and `serverlog.txt` says so with its address.

{: .new }
Up to 2.5.0.0, every gateway could connect from anywhere. **If yours runs on another computer, add its address before you update the server.**

{: .warning }
`ALLOW_GATEWAYS=true` lets anybody who writes such a program listen to both sides.

## Write one

In .NET, the class `GatewayClient` of the SRS libraries does the connecting. See [Speak for others](../build-your-own-client.md#speak-for-others). In any other language, use the [protocol](https://github.com/ciribob/DCS-SimpleRadioStandalone/blob/master/PROTOCOL.md): section 4.11 describes gateways.

If you only want to **play** something on a frequency, you don't need a gateway. [External Audio](../external-audio.md) does that.
