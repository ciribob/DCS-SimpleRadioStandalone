---
title: Web interface for scripts
parent: The server
nav_order: 6
---

# Web interface for scripts

A small HTTP interface to list, kick and ban players, for example from a bot. Turn it on with `HTTP_SERVER_ENABLED=true` or `--httpServerEnabled=true`.

It listens on `http://localhost:8080`. Every request needs the header `X-API-KEY` with the key in `server.cfg`, `HTTP_SERVER_API_KEY`.

| Request | What it does |
|---|---|
| `GET /clients` | Everybody who is connected, as JSON |
| `POST /client/kick/guid/<GUID>` | Kicks that client |
| `POST /client/kick/name/<name>` | Kicks the first client with that name |
| `POST /client/ban/guid/<GUID>` | Bans that client |
| `POST /client/ban/name/<name>` | Bans the first client with that name |

The answer is `200`, `401` with a wrong key, or `404` if there is no such client.

```
curl -H "X-API-KEY: your-key" http://localhost:8080/clients
curl -X POST -H "X-API-KEY: your-key" http://localhost:8080/client/kick/name/Goose
```

{: .warning }
There is no encryption. Leave it on `localhost`, or put it behind a web server with HTTPS.
