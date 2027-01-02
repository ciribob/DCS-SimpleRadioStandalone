---
title: Web interface for scripts
parent: The server
nav_order: 6
---

# Web interface for scripts

Scripts and bots can list, kick and ban players over HTTP. Turn this on with `HTTP_SERVER_ENABLED=true`, or `--httpServerEnabled=true` on the command line.

By default, the server listens on `http://localhost:8080`. To reach it from other computers, set `HTTP_SERVER_ADDRESS=0.0.0.0`. On Windows, the server then has to run as administrator. Every request needs an `X-API-KEY` header with the value of `HTTP_SERVER_API_KEY` from `server.cfg`.

| Request | What it does |
|---|---|
| `GET /clients` | Lists all connected clients as JSON |
| `POST /client/kick/guid/<GUID>` | Kicks the client with that GUID |
| `POST /client/kick/name/<name>` | Kicks the first client with that name. Upper or lower case makes no difference |
| `POST /client/ban/guid/<GUID>` | Bans the client with that GUID |
| `POST /client/ban/name/<name>` | Bans the first client with that name |

The response is `200` if it worked, `401` if the key is wrong, or `404` if there's no such client. Clients that a [gateway](gateways.md) added can't be kicked or banned one by one: the response is `200`, but nothing happens.

```
curl -H "X-API-KEY: your-key" http://localhost:8080/clients
curl -X POST -H "X-API-KEY: your-key" http://localhost:8080/client/kick/name/Goose
```

{: .warning }
The connection isn't encrypted. Keep it on `localhost`, or put it behind a web server that uses HTTPS.
