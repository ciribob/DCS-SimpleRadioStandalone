---
title: Gateways
parent: The server
nav_order: 7
---

# Gateways
{: .no_toc }

A gateway links SRS to **another voice system**, so that people on both can talk on the same frequencies. Examples are the DIS Gateway for simulators, and the experimental [DCS voice gateway](../dcs-voice-gateway.md) for the voice chat built into DCS.

1. TOC
{:toc}

## How it works

```
Other voice system  <->  Gateway  <->  SRS server  <->  SRS clients
```

- The gateway makes **a single** connection to the SRS server.
- For each person on the other system, it adds a **separate client** with a name, side, aircraft and radios. They appear in the client list like everyone else.
- It receives **all voice** on the server, from every frequency and both sides, and decides who on the other system should hear it.
- When it disconnects, all the clients it added disappear.

## Which gateways can connect

Because a gateway hears both sides, the server only accepts those it trusts:

| Location of the gateway | Allowed |
|---|---|
| On the same computer as the SRS server | Always |
| At an address in `GATEWAY_ALLOWED_IPS` | Yes |
| Anywhere else | Only if `ALLOW_GATEWAYS=true` |

`GATEWAY_ALLOWED_IPS` accepts addresses, ranges and networks, separated by commas:

```ini
GATEWAY_ALLOWED_IPS=203.0.113.7, 192.168.1.0/24, 10.0.0.10-10.0.0.20
```

On the command line, use `--gatewayAllowedIPs=203.0.113.7`. Only IP addresses work, not host names. Close the server before you edit `server.cfg`, and start it again afterwards.

If a gateway isn't allowed, the server ignores the clients it adds and writes its address to `serverlog.txt`.

{: .new }
In 2.5.0.0 and earlier, gateways could connect from anywhere. **If yours runs on another computer, add its address when you update the server.**

{: .warning }
With `ALLOW_GATEWAYS=true`, anyone who writes a gateway can listen to both sides.

## Write a gateway

In .NET, use the `GatewayClient` class from the SRS libraries, see [Speak for others](../build-your-own-client.md#speak-for-others). In other languages, implement the [protocol](https://github.com/ciribob/DCS-SimpleRadioStandalone/blob/master/PROTOCOL.md). Section 4.11 covers gateways.

If you only want to **play** something on a frequency, you don't need a gateway. Use [External Audio](../external-audio.md) instead.
