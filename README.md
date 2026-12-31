# VzMud

VzMud is a **server-authoritative** strategy exploration RPG. The first playable milestone is a **telnet text MUD**. Movement, parties, combat, and loot are decided on the server. Clients only send commands and display results. A later Unity Android client will connect to the same server and draw a **minimap** from the structured protocol. First-person 3D remains a future concept.

Design rules:

- Clients cannot cheat by rewriting coordinates, HP, or loot.
- The game is fully playable without an API key (manual or local auto).
- BYOK AI is an optional decision provider and falls back to local auto on failure.
- Player-facing text defaults to English. Commands and target ids are English only. `lang zh-TW` switches display language.

Public source: [https://github.com/congnarldria/VzMud](https://github.com/congnarldria/VzMud)

## Platform policy / 平台政策

**Apple platforms (iOS, iPadOS, macOS) are deliberately and permanently NOT supported.**

- There will be **no Apple app** (no iOS, iPadOS, or macOS build).
- **Apple-specific bug reports and pull requests will not be accepted** (including Safari-only issues).
- The official mobile target is **Android only** (and desktop servers/clients target **Windows** and **Linux**).

**本專案刻意且永久不支援任何 Apple 平台（iOS、iPadOS、macOS）。**

- 不會提供任何 Apple 平台應用程式（無 iOS、iPadOS、macOS 版本）。
- **不接受針對 Apple 平台或 Safari 的錯誤回報與 Pull Request。**
- 官方行動裝置目標平台**僅限 Android**（伺服器與桌面端支援 **Windows** 與 **Linux**）。

## Requirements

- Windows 10 or Linux
- **.NET 8 SDK** or newer. Install the SDK, not only the runtime: [https://dotnet.microsoft.com/download/dotnet/8.0](https://dotnet.microsoft.com/download/dotnet/8.0)
- A telnet client: the Windows Telnet Client, PuTTY, or Mudlet

On Windows 10, open **Command Prompt** or **PowerShell** and check the SDK:

```bat
dotnet --version
```

The first number must be `8` or higher, for example `8.0.428`. If the command is not found, install the .NET 8 SDK, then open a new terminal.

## Start the server on Windows 10

1. Clone or download this repository.
2. Open Command Prompt or PowerShell.
3. Change to the project directory, the folder that contains `MudRpg.sln`.
4. Build and run:

```bat
dotnet build
dotnet run --project src\Game.Server
```

Leave that window open. The server is ready when it prints the telnet port.

Defaults:

- telnet text port: `4000`
- JSON Lines port: `4001`
- character saves: `data\players\` next to the built executable

The same command with explicit ports:

```bat
dotnet run --project src\Game.Server -- --telnet-port 4000 --json-port 4001
```

Combat heartbeat defaults to 1800 ms. Override it with `--combat-ms 1800` or the environment variable `VZMUD_COMBAT_MS`.

Monster aggression is off by default. Walking into a room with monsters does not start a fight. Turn automatic aggression on later with `--aggro` or `VZMUD_AGGRO=1`. Each monster also has an `Aggressive` flag; both the global switch and that flag must be on before a monster attacks on sight.

Stop the server with `Ctrl+C`.

## Live content and the VzGame bridge

World content lives in `content/` and can change while the server is running:

- `content/monsters.json` NPC and monster templates, including respawn timing
- `content/placements.json` placements (`mapId`, `x`, `y`)
- `content/items.json` item templates
- `content/rooms.json` room and tile description overrides
- `content/colors.json` ANSI colour scheme
- `content/world.json` corpse decay, default respawn timing, chest refill timing, and the hidden chest loot table
- `content/shop.json` shop lists
- `content/help.json` help text

The server watches that folder, waits briefly for writes to finish, and also rechecks every few seconds. A valid change is applied to the running world. A bad file is rejected: the last good content stays in place, the error is logged, and online admins are told. Placement edits spawn or despawn NPCs immediately.

Admins are the character names in `VZMUD_ADMINS` or `--admins` (case-insensitive). They can use `here`, `npc add <templateId> [name]`, `npc remove <id>`, `npc list`, `desc here <text>`, and `reload`. Those builder commands write the content files.

These changes apply live, with no restart:

- any file under `content/`
- builder commands that rewrite `content/placements.json` or `content/rooms.json`
- `bridge/webhook.secret`, `bridge/outbox.jsonl`, and `bridge/inbox.jsonl`

These still need a server restart:

- C# code changes (rebuild, then restart)
- admin names, bot-player names, trusted-local names, webhook URL, content path, and bridge path
- ports, combat interval, and the aggro switch

`ask <text>` is allowed only for names in `VZMUD_BOT_PLAYERS` or `--bot-players`, at most once every 5 seconds. The server appends the ask to `bridge/outbox.jsonl` and POSTs it to the webhook. Replies are read from `bridge/inbox.jsonl` and shown as `[VzGame] ...`. Offline replies wait until the next login.

The owner character is `cc`. `config/server.sample.json` already uses that name for admins, bot players, and trusted local login. Copy it to `config/server.json` if you want a private copy. The tray launcher reads the same file. Command-line flags override environment variables, which override `config/server.json`.

| Setting | Config key | Environment | Flag |
| --- | --- | --- | --- |
| Admin characters | `admins` | `VZMUD_ADMINS` | `--admins` |
| Ask characters | `botPlayers` | `VZMUD_BOT_PLAYERS` | `--bot-players` |
| Trusted local characters | `localTrusted` | `VZMUD_LOCAL_TRUSTED` | `--local-trusted` |
| Webhook URL | `botWebhook` | `VZMUD_BOT_WEBHOOK` | `--bot-webhook` |
| Content folder | `contentDir` | `VZMUD_CONTENT` | `--content` |
| Bridge folder | `bridgeDir` | `VZMUD_BRIDGE_DIR` | `--bridge-dir` |

## Local passwordless login

If a telnet or JSON connection comes from loopback (`127.0.0.1` or `::1`) and the character name is in `localTrusted`, the server logs in without asking for a password. It creates the character when the name is new. If exactly one trusted-local name is configured, a loopback client can press Enter at the name prompt to log in as that character. These logins are written to the server log.

Any connection that is not loopback still asks for the password, including a LAN or internet login as `cc`.

This is a local convenience, not a network login. Anyone who can open a TCP connection to the server on this same machine can enter as a trusted name. That includes another local user, a local program, and a tunnel that makes a remote client look like loopback, such as SSH port forwarding. Do not treat trusted-local login as protection on a shared computer, and do not forward the game port through a loopback tunnel unless you accept that risk. Keep a real password on the character if you also play from another machine.

## Last position

On logout, disconnect, tray Exit, server stop, and during periodic saves, the server stores each character's map id, `x,y`, and facing. The next login puts the character back on that same town, arena, or dungeon tile. If the saved map or tile is missing or not walkable, the character returns to the town square.

The webhook secret is the trimmed contents of `bridge/webhook.secret`. That file is not committed. Without it, `ask` still writes the outbox and tells the player the bridge is not configured.

## Windows tray launcher

On Windows you can run the same server with no console window. A tray icon stays in the notification area.

```bat
dotnet run --project src\Game.Tray
```

The tray tooltip looks like `VzMud server - port 4000, N players online`. Right-click the icon for:

- **Connect** — starts PuTTY session `VzMud` if `putty.exe` is in `tools\` next to the exe, in a parent folder such as the repository root, or on `PATH`; otherwise starts `telnet`. The client connects to `127.0.0.1`.
- **Open log** — opens `logs\server.log`
- **Open data folder** — opens the character save folder
- **Exit** — saves players, stops the server, and removes the icon

Only one tray instance can run at a time. Server output is written to `logs\server.log` next to the executable.

Publish a single Windows exe:

```bat
dotnet publish src\Game.Tray -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The exe is under `src\Game.Tray\bin\Release\net8.0-windows\win-x64\publish\`. To start it at login, press `Win+R`, type `shell:startup`, and put a shortcut to that exe in the Startup folder.

The console server (`dotnet run --project src\Game.Server`) is unchanged and still works on Windows, Linux, and macOS.

## Connect with telnet on the same PC

Use **UTF-8**. The game text is English by default, and Chinese aliases still work.

### Option A: Windows Telnet Client

If `telnet` is not recognized, enable the client. Open **Command Prompt as Administrator** and run:

```bat
dism /online /Enable-Feature /FeatureName:TelnetClient
```

Then, in a normal Command Prompt:

```bat
chcp 65001
telnet localhost 4000
```

`chcp 65001` switches that window to UTF-8. PuTTY is more reliable if Chinese text looks wrong.

### Option B: PuTTY

1. Install PuTTY from [https://www.chiark.greenend.org.uk/~sgtatham/putty/](https://www.chiark.greenend.org.uk/~sgtatham/putty/).
2. Set **Connection type** to **Telnet**.
3. Set **Host Name** to `localhost` and **Port** to `4000`.
4. Open **Window → Translation** and set **Remote character set** to **UTF-8**.
5. Click **Open**.

Mudlet also works: host `localhost`, port `4000`, encoding UTF-8.

After connecting:

1. Enter a character name. A new name creates a character. Names are case-insensitive.
2. Enter a password of at least 4 characters. Only a hash is stored.
3. Type `help`.

## Let a second player on the LAN connect

The server listens on all network interfaces, so another computer on the same LAN can connect. Both computers must be on the same local network. This is for LAN play, not for opening the server to the public internet.

1. On the PC that runs the server, find its LAN IPv4 address:

```bat
ipconfig
```

Use the **IPv4 Address** of the active Wi-Fi or Ethernet adapter, for example `192.168.1.20`. Do not use `127.0.0.1` on the second computer.

2. Allow the port through Windows Firewall on the server PC.

If Windows Firewall asks when the server starts, allow access on **Private** networks.

To add the rule yourself, open **Command Prompt as Administrator**:

```bat
netsh advfirewall firewall add rule name="VzMud telnet 4000" dir=in action=allow protocol=TCP localport=4000
```

Port `4000` is the telnet game port. Add port `4001` only if a JSON client needs it.

3. Keep the server window open.
4. On the second PC, connect with PuTTY or telnet to the server's LAN address, port `4000`. Example: host `192.168.1.20`, port `4000`, UTF-8.

The second player logs in with a different character name. Then one player can type `party invite <name>` and the other can type `party join`.

If the second PC cannot connect:

- Confirm both PCs are on the same LAN, and the server window is still running.
- Confirm the client uses the server's LAN IPv4 address and port `4000`.
- Confirm the firewall rule exists and the network is marked Private, not Public.
- Guest Wi-Fi or client isolation on the router can block PC-to-PC connections.

## First session

1. Both players log in on the town square.
2. Leader: `party invite <name>`; the other player: `party join`
3. Leader: `enter` or walk east to the gate and type `d`
4. `e`, then `e` again to meet the goblin. The room lists the monster. No fight starts yet.
5. Type `kill g` or `hit goblin` to start real-time combat. The goblin then fights back. Attacks resolve on their own every couple of seconds. You can still `use potion`, `wield`, `look`, or `say` while fighting. Type `flee` to try to escape. Type `auto` if you want the local helper to drink potions at low HP.
6. After victory, `get all`
7. `map` shows the ASCII minimap of the current area: town, dungeon, or arena. It only draws tiles that character has explored. A Unity client will later read the JSON snapshot

`u` at the dungeon entrance returns to town. The tavern has `rest`, `list`, and `buy potion`. The arena accepts `challenge <name>` and uses the same real-time combat engine.

## Target matching

Every command that names a target uses one shared resolver:

- The target may be **any prefix** of the id, from the first letter through the full id.
- Matching is **case-insensitive**: `kill g`, `kill GOB`, and `kill Goblin` all work.
- If several things match, the **first** one in room or list order wins.
- An optional number picks the Nth match. Index 1 is the first: `kill g 2`, `get potion 1`.
- An index past the last match returns a clear error.
- The same rules apply to battle units, items, shop goods, and player names (`tell a hi`, `party invite b`).

Commands, aliases, target ids, and player names (including login) are all case-insensitive.

## Command list

Input follows classic MUD-style commands: English verbs, short abbreviations, and English ids. Shown creature and item names include the English id in parentheses, for example `Goblin (goblin)`.

| Group | Commands |
| --- | --- |
| Help | `help [topic]`, `?` |
| Look | `l`, `look [id]`, `examine [id]` |
| Move | `n s e w ne nw se sw u d`, `go <dir>`, `forward`/`back`/`left`/`right` |
| Map | `map` (explored tiles of the current map: town, dungeon, arena) |
| Dungeon | `enter`, `leave`, `u` at the entrance |
| Loot | `get <id\|all>`, `get <id\|all> from chest`, `open <id>`, `drop <id>`, `give <id\|amount> to <player>` |
| Character | `sc`/`score`, `hp`, `i`/`inventory`, `wield <id>`, `unwield`, `wear <id>`, `remove <id\|all>`, `use <id>` |
| Shop | `list`, `buy <id>`, `rest` |
| Party | `party`, `party invite <id>`, `party join`, `party leave`, `party disband`, `party follow`, `follow <id>` |
| Combat | `kill <id>`, `hit <id>`, `flee` / `escape`; combat is real-time |
| Arena | `challenge <name>` |
| Mode | `auto`, `manual`, `ai` |
| Talk | `say <msg>`, `'msg`, `tell <player> <msg>`, `reply <msg>`, `chat <msg>`, `emote <text>`, `who` |
| Other | `alias`, `alias <name> <command $*>`, `alias -d <name>`, `h`, `lang en`, `lang zh-TW`, `color on\|off`, `quit` |

Aliases are saved on the character. `alias -d <name>` deletes one alias; the name is case-insensitive. Setting an alias that expands to itself, or that would loop with other aliases, is rejected.

Telnet output uses ANSI colours by default: monsters red, NPCs yellow, items green, players bright white, exits blue, room titles bold, system cyan, errors bright red, and `[VzGame]` bridge lines magenta. `color off` disables colours for that character. JSON logs stay colour-free and include entity type fields.

Killing a monster leaves a corpse. Loot is rolled on the server into that corpse. Corpses decay after the time in `content/world.json` (default 180 seconds). A killed monster returns at its original placement after its `respawnSeconds` (default 60 seconds; tougher monsters wait longer), and only if that placement is not already present.

Chests are room objects. `look` lists them with the English id, for example `Dusty Chest (chest)`. `look chest`, `examine chest`, and `open chest` use the same prefix and index rules as other targets. Contents stay in the chest until you `get` them, including `get all from chest`. `get chest` is refused because the chest is fixed in place. An opened chest stays listed until it refills after `chestRespawnSeconds` in `content/world.json` (default 600 seconds). The map still marks an unopened chest with `C`.

## Architecture

```
src/Game.Contracts  netstandard2.1 library (Unity can reference it)
  host-owned state, models, dungeon grid, snapshots, colour markup
src/Game.Rules      .NET 8 plugin loaded by a collectible AssemblyLoadContext
  command handlers, combat, movement, items, shop, party, rendering
src/Game.Server     .NET 8 console
  telnet, JSON Lines, sessions, persistence, heartbeat, content watch, bridge, plugin loader
src/Game.Tray       Windows tray launcher (builds on Linux with EnableWindowsTargeting)
tests/Game.Tests    core unit tests + live TCP tests
```

### Code hot-swap

Edit rules code, then:

```bat
dotnet build src\Game.Rules
```

The running server shadow-copies the new `Game.Rules` DLL and swaps it between heartbeats. Telnet sessions and world state stay up. Admins can also type `reload code`. If the new plugin fails to load or its self-check fails, the previous plugin stays active and admins see the error in game and in the log.

A real server restart is still required after changes to `Game.Server`, `Game.Contracts`, `Game.Tray`, the telnet/JSON protocol, or save formats.

### Server authority

- Clients cannot set their own coordinates, damage, loot, or gear stats.
- `GameWorld.Execute` is the only write path.
- Gear stats are clamped by dungeon depth (`LootGenerator.ClampToDepth`).
- Passwords are stored with PBKDF2-SHA256.

### Shared decisions

`Manual`, `LocalAuto`, and `AI_BYOK` all produce the same `ActionCommand`, then `GameWorld` executes it.

- `auto`: local rules, no API. Drink a potion below 35% HP, pick up loot, focus the weakest foe.
- `ai`: OpenAI-compatible `/v1/chat/completions`. The key is read only from `MUD_AI_API_KEY` (optional `MUD_AI_BASE_URL`, `MUD_AI_MODEL`). Missing key, timeout, or error falls back to local auto. **Do not hardcode a real key or commit one.**

### Exploration and party

- The dungeon is a grid with facing (`forward` / `back` / `left` / `right`) and compass moves.
- A party has at most 4 real players. A tile holds at most 4 characters. The party moves together.
- The leader controls exploration movement.

### Combat

- Real-time room combat. There are no turns and no "my phase / enemy phase".
- Walking into a monster room only shows the monsters. Combat starts when a player uses `kill <id>` or `hit <id>`.
- After combat starts, a server heartbeat (default about 1.8 s) resolves attack rounds for every engaged fighter, and the attacked monster fights back.
- Aggression is configurable: global `--aggro` / `VZMUD_AGGRO` (default off) plus a per-monster `Aggressive` flag.
- Players can type other commands during combat. Potions, gear changes, and `flee` use server-side cooldowns. `flee` has a success chance.
- Party members in the same place auto-assist. `auto` still lets LocalAuto drink a potion at low HP and will `kill` a monster in the room.
- Arena PK uses the same engine.
- Telnet prints a combatant list with HP and current targets.

## JSON Lines protocol (for a future Unity minimap)

Connect to `localhost:4001`. Each line is one UTF-8 JSON object.

Client → server:

```json
{"op":"login","name":"Ming","password":"secret"}
{"op":"cmd","text":"n"}
{"op":"state"}
```

Server → client:

```json
{"type":"hello","protocol":1,"encoding":"utf-8"}
{"type":"log","text":"Welcome back, Ming. Type help for commands."}
{"type":"state","state":{ "...minimap, party, battle..." }}
```

Main `state` fields:

- `mapId` (`town`, `dungeon:1`, `arena`, or a later area id)
- `width` / `height` / `x` / `y` / `facing`
- `tiles[]`: `kind`, `explored`, `visible`, `hasMonster`, `hasChest`, `occupantCount`, `depth`, `entityType`
- `entities[]`: `name`, `id`, `entityType`, `x`, `y`
- `party[]`, `occupants[]` (`entityType` is `player`)
- `battle`: combatants and HP (`null` when not fighting); units include `entityType` and `targetId`

Unexplored tiles use `kind` `unknown` so a client cannot peek. The server computes the minimap for the player's current map. Explored tiles are saved per map id, for example `town|1,3` and `dungeon:1|1,1`. Older saves that stored bare `x,y` keys are treated as dungeon floor 1.

## Tests

```bat
dotnet test
```

Coverage includes:

- Command parsing (English verbs, rejection of Chinese command input, case-insensitive verbs)
- ANSI colour markup, `color on|off`, and hot-reload of `colors.json`
- Target ids shown in parentheses, random corpse loot, respawn, corpse decay, and chest objects
- Code hot-swap that keeps telnet sessions and player position
- Target prefixes, first-match ties, index 1/2/3, and out-of-range index errors
- Case-insensitive login, aliases, ids, and player names
- Alias set, delete, persistence, and rejection of self-aliases and loops
- `map` in town, dungeon, and arena, showing only explored tiles of the current map
- Explored-tile persistence per map id, and migration of old bare `x,y` keys to `dungeon:1`
- Movement and walls
- Party movement and the 4-per-tile cap
- Walking into a monster room does not start combat; `kill` does
- Real-time combat heartbeat, flee, arena PK, and a full victory with loot
- Live TCP: two players login, party, explore, fight, and loot
- Tray helper logic: launch options, PuTTY lookup, single-instance guard, log file
- Hot reload of valid and invalid content files
- Builder commands writing content files
- Bridge HMAC signatures, inbox delivery, offline queue, and partial lines
- Loopback trusted login versus LAN password login
- Last map tile restore across logout and server restart, with town fallback

## Not in this milestone

- Unity Android client and a graphical minimap
- First-person 3D view
- Offline auto-play rewards
- Developer tavern easter egg
- Full BYOK story generation and a player key UI
- More floors and procedural dungeons

## License

This project is licensed under the **GNU General Public License v3.0 only** (`GPL-3.0-only`). The full text is in [`LICENSE`](LICENSE). The following is a plain-language note; the `LICENSE` file controls.

- Anyone may use, study, modify, and redistribute the program.
- If you distribute a modified program or binary, you must release the corresponding source under GPL-3.0 and keep the license and copyright notices.
- If you only run a modified server for players over the network and do not give them a copy of the program, GPL-3.0 does **not** require you to publish source for that network use. The source obligation applies when you distribute copies.

Forks and pull requests are welcome. See [`CONTRIBUTING.md`](CONTRIBUTING.md).

## 繁體中文摘要

VzMud 是伺服器權威的策略探險 RPG。第一階段用 telnet 文字 MUD 遊玩。Windows 10 請先安裝 .NET 8 SDK，在專案目錄執行 `dotnet run --project src\Game.Server`。本機用 `telnet localhost 4000` 或 PuTTY（Telnet、連接埠 4000、UTF-8）。若沒有 telnet，以系統管理員執行 `dism /online /Enable-Feature /FeatureName:TelnetClient`。同一區網的第二位玩家連到伺服器電腦的區網 IPv4 與連接埠 4000；伺服器端防火牆需允許私人網路的 TCP 4000。指令採經典 MUD 風格：英文動詞、短別名、英文 id，並可用前綴與序號指定目標（例如 `kill g 2`）。戰鬥是即時進行，沒有回合。指令、別名、id、角色名稱（含登入）都不分大小寫。`alias -d <名稱>` 可刪除別名；指向自己或循環的別名會被拒絕。`map` 會顯示目前地圖（城鎮、地城、競技場）上已探索的格子。內容檔在 `content/`，修改後不必重開伺服器。擁有者角色是 `cc`。`config/server.sample.json` 已把管理員、ask 角色與本機信任登入設成 `cc`。從本機 `127.0.0.1` 或 `::1` 連線時，信任名單內的角色不必輸入密碼；區網或外網連線仍要密碼。任何人只要能在這台電腦連到伺服器，就能用信任名稱登入，SSH 轉發這類看起來像本機的通道也一樣。登出、斷線、系統匣結束與重開伺服器後，角色會回到上次的地圖座標；若該格已無效，則回到城鎮廣場。管理員名單也可用 `VZMUD_ADMINS` 或 `--admins`。`ask` 僅限 `VZMUD_BOT_PLAYERS` 或 `--bot-players`。Webhook 密鑰放在 `bridge/webhook.secret`。指令與目標 id 只用英文。顯示語言預設英文，可用 `lang zh-TW` 切換。`color on|off` 開關顏色。修改 `src\Game.Rules` 後執行 `dotnet build src\Game.Rules` 即可熱重載程式，不必重開伺服器；主機、合約或協定變更仍需重開。Windows 可用 `dotnet run --project src\Game.Tray` 以系統匣啟動伺服器。完整授權以根目錄 `LICENSE` 為準。


## Phone web client (Android)

The server hosts a zero-build, tap-playable web client on port **8080** by default (`--web-port 8080`, `--web-bind 0.0.0.0`):

- **On the same Wi-Fi (LAN):** open `http://<server-lan-ip>:8080` in Chrome on Android. On Windows, allow inbound TCP 8080 in Windows Defender Firewall for your network profile.
- **Outside the office / home (recommended):** install **Tailscale** on both the server PC and your Android phone (signed into the same account), then open `http://<tailscale-ip>:8080`. No router port forwarding is needed and only your devices can reach the server.
- **Passwords:** web sessions **never** skip passwords, even from localhost. Set a password (at least 8 characters) with `password <new-password>` in game. Tick **Remember me** to store an expiring hashed token on your phone, and use `logout all` to revoke all tokens and drop other sessions.
- **Scripting:** see [`docs/PROTOCOL.md`](docs/PROTOCOL.md) or type `help script` in game.

## Exposing to the internet

Prefer **Tailscale** over opening public ports. If you do expose the web port directly:

1. Use HTTPS: pass `--web-cert <path.pfx>` and `--web-cert-password <pw>` (or env `VZMUD_WEB_CERT_PASSWORD`), or place **Caddy** / Nginx in front for automatic TLS.
2. Bind telnet/JSON to localhost (`--telnet-bind 127.0.0.1 --json-bind 127.0.0.1`) unless you intentionally expose them, and set `--trust-loopback false` if untrusted local processes share the host.
3. Built-in protections: per-IP and per-account login rate limiting (`LoginGuard`), per-IP connection cap (`ConnectionGate`), 8-character minimum passwords, message size limit (64 KB), and idle disconnect (15 min).

## Private Content Overlay (Secret Game Data)

The public `content/` directory ships with sample values so the server builds, runs, and passes all tests out of the box. Production secret tables live in a separate owner-only private repository overlaid at runtime from `content-private/` (configured via `privateContentDir`, default `content-private`, with hot reload).

```bash
git clone https://github.com/congnarldria/VzMud-secrets.git content-private
```
