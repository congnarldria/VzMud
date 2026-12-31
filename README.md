# VzMud

VzMud is a **server-authoritative** strategy exploration RPG. The first playable milestone is a **telnet text MUD**. Movement, parties, combat, and loot are decided on the server. Clients only send commands and display results. A later Unity Android client will connect to the same server and draw a **minimap** from the structured protocol. First-person 3D remains a future concept.

Design rules:

- Clients cannot cheat by rewriting coordinates, HP, or loot.
- The game is fully playable without an API key (manual or local auto).
- BYOK AI is an optional decision provider and falls back to local auto on failure.
- Player-facing text defaults to English. Traditional Chinese command aliases still work. `lang zh-TW` switches display language.

Public source: [https://github.com/congnarldria/VzMud](https://github.com/congnarldria/VzMud)

## Requirements

- Windows 10 (or Linux / macOS)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) or newer
- Any telnet client: Windows `telnet`, PuTTY, or Mudlet

Check the SDK:

```bat
dotnet --version
```

## Start the server on Windows 10

1. Open Command Prompt or PowerShell and enter this project directory.
2. Build and run:

```bat
dotnet build
dotnet run --project src\Game.Server
```

Defaults:

- telnet text port: `4000`
- JSON Lines port: `4001`
- character saves: `data\players\` next to the executable

Custom ports:

```bat
dotnet run --project src\Game.Server -- --telnet-port 4000 --json-port 4001
```

If Windows Firewall prompts, allow private networks. Local testing does not need a public port.

## Connect with telnet

If the Windows 10 telnet client is missing:

```bat
dism /online /Enable-Feature /FeatureName:TelnetClient
```

Use **UTF-8**. PuTTY or Mudlet is more reliable for mixed scripts:

- PuTTY: Telnet, host `localhost`, port `4000`. Window → Translation → UTF-8.
- Mudlet: host `localhost`, port `4000`, encoding UTF-8.

Built-in telnet:

```bat
chcp 65001
telnet localhost 4000
```

After connecting:

1. Enter a character name (a new name creates a character). Names are case-insensitive.
2. Enter a password (at least 4 characters; only a hash is stored).
3. Type `help`.

Two players can open two telnet windows, party up, and enter the dungeon together.

## First session

1. Both players log in on the town square.
2. Leader: `party invite <name>`; the other player: `party join`
3. Leader: `enter` or walk east to the gate and type `d`
4. `e`, then `e` again to meet the goblin and open the 8×6 tactics board
5. `move 2 1`, then `kill g` or `hit goblin`, or type `auto`
6. After victory, `get all`
7. `map` shows the ASCII minimap; a Unity client will later read the JSON snapshot

`u` at the dungeon entrance returns to town. The tavern has `rest`, `list`, and `buy potion`. The arena accepts `challenge <name>` and uses the same tactics engine.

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

Input follows classic classic MUD style: English verbs, short abbreviations, and English ids. Traditional Chinese aliases remain accepted.

| Group | Commands |
| --- | --- |
| Help | `help [topic]`, `?`, `說明` |
| Look | `l`, `look [id]`, `看` |
| Move | `n s e w ne nw se sw u d`, `go <dir>`, `forward`/`back`/`left`/`right`, `北南東西` |
| Map | `map`, `地圖` |
| Dungeon | `enter`, `leave`, `u` at the entrance, `進入地城`, `回城` |
| Loot | `get <id\|all>`, `drop <id>`, `give <id\|amount> to <player>`, `撿起` |
| Character | `sc`/`score`, `hp`, `i`/`inventory`, `wield <id>`, `unwield`, `wear <id>`, `remove <id\|all>`, `use <id>` |
| Shop | `list`, `buy <id>`, `rest` |
| Party | `party`, `party invite <id>`, `party join`, `party leave`, `party disband`, `party follow`, `follow <id>` |
| Combat | `kill <id>`, `hit <id>`, `wait`; battle grid also uses `move x y` |
| Arena | `challenge <name>`, `挑戰` |
| Mode | `auto`, `manual`, `ai` |
| Talk | `say <msg>`, `'msg`, `tell <player> <msg>`, `reply <msg>`, `chat <msg>`, `emote <text>`, `who` |
| Other | `alias`, `alias <name> <command $*>`, `h`, `lang en`, `lang zh-TW`, `quit` |

Chinese verbs may be glued to their object, for example `攻擊哥布林`.

## Architecture

```
src/Game.Core     netstandard2.1 library (Unity can reference it)
  models, dungeon grid, party, tactics, command parser, target resolver, LocalAuto, minimap snapshot
src/Game.Server   .NET 8 console
  telnet, JSON Lines, password hashing, JSON saves, AI_BYOK HTTP stub
tests/Game.Tests  core unit tests + live TCP tests
```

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

- FEH-style board (default 8×6): move, then attack.
- Telnet draws the board in ASCII.
- Monster fights and arena PvP share `BattleEngine`.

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

- `width` / `height` / `x` / `y` / `facing`
- `tiles[]`: `kind`, `explored`, `visible`, `hasMonster`, `hasChest`, `occupantCount`, `depth`
- `party[]`, `occupants[]`
- `battle`: board size, unit positions, and HP (`null` when not fighting)

Unexplored tiles use `kind` `unknown` so a client cannot peek. The server computes the minimap.

## Tests

```bat
dotnet test
```

Coverage includes:

- Command parsing (English, Chinese, glued Chinese verbs, case-insensitive verbs)
- Target prefixes, first-match ties, index 1/2/3, and out-of-range index errors
- Case-insensitive login, aliases, ids, and player names
- Movement and walls
- Party movement and the 4-per-tile cap
- Tactics range checks and a full victory with loot
- Live TCP: two players login, party, explore, fight, and loot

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

VzMud 是伺服器權威的策略探險 RPG。第一階段用 telnet 文字 MUD 遊玩。指令採經典 MUD風格：英文動詞、短別名、英文 id，並可用前綴與序號指定目標（例如 `kill g 2`）。指令、別名、id、角色名稱（含登入）都不分大小寫。繁中別名仍可用，例如 `北`、`攻擊哥布林`。顯示語言預設英文，可用 `lang zh-TW` 切換。完整授權以根目錄 `LICENSE` 為準。
