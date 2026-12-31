# VzMud Scripting & JSON Protocol

Scripting and automated clients (TinTin++, Mudlet, Python, etc.) are explicitly **welcome** on VzMud.

## 1. Telnet Scripting (Default Port 4000)

- Turn off ANSI codes for cleaner trigger matching: `color off`
- Configure a machine-friendly status prompt:
  `prompt <HP %h/%H MP %m/%M EXP %x G %g Lv %l [%r] T:%t>`
  Tokens: `%h` HP, `%H` MaxHP, `%m` MP, `%M` MaxMP, `%x` EXP, `%g` Gold, `%l` Level, `%r` Room, `%t` Target HP% (or `-`).
  Use `prompt off` to disable, `prompt default` to reset.
- Commands are **English only**; interactable entities display their English id in parentheses.

## 2. JSON Lines Port (Default Port 4001)

Connect over raw TCP to `<host>:4001`. Each message is one UTF-8 JSON object terminated by `\n`.
Authentication is **always required** (even from localhost). The server only exposes information the logged-in player can see—never hidden loot tables or other players' private data.

### Authentication

Option A — Name & Password:
```json
{"op":"login","name":"Hero","password":"your-password-8+"}
```

Option B — Per-Character API Token (issue in-game with `api token`, revoke with `api revoke`):
```json
{"op":"token","token":"<64-hex-token>"}
```

### Client -> Server Messages

| `op` | Fields | Description |
|---|---|---|
| `login` | `name`, `password` | Authenticate with password |
| `token` | `token` | Authenticate with per-character API token |
| `cmd` | `text` | Execute any English game command (e.g. `look`, `n`, `kill g`, `get all`) |
| `state` | — | Request an immediate `state` + `play` snapshot |

### Server -> Client Messages

| `type` | Fields | Description |
|---|---|---|
| `hello` | `protocol`, `encoding` | Sent immediately on connect |
| `log` | `text` | Plain-text game output (ANSI stripped) |
| `state` | `state` (minimap snapshot), `play` (structured entities/exits/inventory/shop/trainers/buttons) | Pushed on login and after state changes |
| `error` | `text` | Protocol or auth error |

### Tiny Python Example

```python
import json, socket

s = socket.create_connection(("127.0.0.1", 4001))
f = s.makefile("rwb", buffering=0)
print(f.readline().decode())  # hello

def send(obj):
    f.write((json.dumps(obj) + "\n").encode())

send({"op": "token", "token": "YOUR_API_TOKEN"})
send({"op": "cmd", "text": "look"})

for _ in range(5):
    line = f.readline().decode().strip()
    if not line:
        break
    msg = json.loads(line)
    if msg["type"] == "log":
        print(msg["text"])
    elif msg["type"] == "state":
        print("Room:", msg["play"]["room"], "HP:", msg["play"]["hp"])
```

## 3. WebSocket Endpoint (Default Port 8080, `/ws`)

Used by the built-in Android phone web client. Same JSON messages as above, plus:
- `{"op":"login","name":"...","password":"...","remember":true}` returns `{"type":"auth","ok":true,"name":"...","token":"..."}`
- `{"op":"resume","token":"..."}` resumes a remembered session
- Server sends `{"type":"text","text":"<ANSI-coloured string>"}` and `{"type":"state","state":...,"play":...}`

- Web clients can include the `replay: true` field in `login`, `resume`, or `trusted`. Successful authentication then includes a session id, and game text includes an increasing `seq`.
- To replay missed output, reconnect with the previous `session` and `lastSeq`. The server retains a bounded buffer for each web session.
- Authenticated web reconnection takes over the existing character and closes the previous connection. The previous web client receives a `replaced` message.
- Send `ping` with `heartbeat: true` to receive `pong`.
- A dropped web connection keeps the character in place for `webLinkDeadSeconds` (default 600) in `config/server.json`. Explicit `quit` or `exit` logs the character out immediately.

中文：網頁重新連線時會傳送上次收到的訊息序號，伺服器會補送錯過的訊息。網頁連線中斷後，角色預設會在原地保留 600 秒，可用 `config/server.json` 的 `webLinkDeadSeconds` 調整。
