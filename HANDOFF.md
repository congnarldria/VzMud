# Handoff: VzMud combined batch

Branch: `wip/vzg-batch`
Base: `main` at `46b3835`
This snapshot is incomplete and does **not** build. Do not merge to `main` until the solution builds and tests pass.

Restart is required after any host or contracts change. Telnet stays the live play path until the web host is finished.

## Feature status

| Feature | Status | Notes |
| --- | --- | --- |
| Chests as room objects | partial | `GameWorld.Chests.cs`, chest models, look/open/unlock/get-from exist. On-disk `content/world.json` was edited. `ChestTests.cs` still expects old names (`Dusty Chest`) and can fail on locked/trapped rolls. |
| Random modifiers for creatures, items, chests | partial | `ModifierModels.cs`, spawn rolling, display tags. `content/modifiers.json` is **not** written. Built-in fallback only. |
| Enchantments, creature statuses, `cast` | partial | `EnchantmentModels.cs`, `EffectRuntime.cs`, `GameWorld.Magic.cs`, bless/weaken/haste, mana, heartbeat durations. `content/enchantments.json` missing. Many Loc strings missing, so some messages show raw keys. |
| Gem sockets | partial | Socket/unsocket, look socket marks. `content/gems.json` missing. Junk item id `emerald` on disk still collides with the gem id; built-in content uses `cloudy-emerald`. |
| Scrolls, +N, quality, scroll grades | partial | Upgrade/quality catalogs, `read`/`enchant`/`chance`, shop scroll hooks in code. `content/quality.json`, `content/upgrades.json`, and updated `shop.json` / `items.json` are not written. +N has no gameplay cap; technical clamp only. |
| Anomaly, 399 skills, rarity bands | partial | Immediate Anomaly on the 2–3% upgrade freak, rescue restores grade/skills/original class restriction, skills fire only on Anomaly gear, `Anomaly Skill` label in `EffectText`. `content/skills.json` with 399 skills is **not** generated. `tools/` does not exist. Loc key `skill.anomaly` is missing. Warped property remains on `Item` for old saves and is cleared on recompute. |
| Stats, classes, tiers 30/60/90, death reverse-roll, Passerby | partial | Attributes, score, requirements, Passerby start, `maxGainPerLevel`, death reverse-roll using the class recorded for that level, floor at start values. `ClassCatalog.CreateDefault` still has the old 7-class table (includes ranger/bard) and now calls `Normalize()` so Passerby chance is matched. The 4-base specialist/balanced tree is **not** generated. Trainer `ask`/`join` exist; `join <trainer> specialist\|balanced` is not fully wired. `tools/sim_growth` is not written. Death neutrality tests are not written. |
| Class-exclusive gear and affinity | partial | `classes` matching, wield/wear refusal, look restriction and affinity lines, `AffinityModels.cs`, combat multipliers. Exclusive item templates, shop/loot rows, and `content/affinities.json` are not written. `GearType` exists on templates. |
| Phone web client, custom buttons, tap-only UI | partial | `PlayContext` / `BuildPlayContext`, `button add/list/del/export/import`, character button save, JSON state now includes `play`. Host wiring is unfinished: `GameServerHost` calls `StartWebAsync`, `ReadIdleAsync`, and `TryHandlePassword`, and those methods plus the HTML page were **not** written. No HTTP/WebSocket listener is running. Password command, remember-me issue/resume, and `logout all` are not connected. |
| Security hardening for internet exposure | partial | `trustLoopback` (default true), telnet-only passwordless login, JSON no longer skips password, bind addresses, min password length 8 for new/changed passwords, hashed expiring remember-me tokens, `LoginGuard`, `ConnectionGate`, Kestrel framework reference, cert path/password config fields. Missing: `StartWebAsync` (Kestrel, optional PFX HTTPS, WebSocket), idle timeout helper, password/`logout all` handlers, connection limits on the web port, README “Exposing to the internet”, tests for the trust rule and rate limiting. `LoginAndPositionTests` still call the old `CanSkipPassword` signature. Existing tests still register with passwords shorter than 8. |

## Not started

- `content/modifiers.json`, `enchantments.json`, `gems.json`, `quality.json`, `upgrades.json`, `skills.json`, `classes.json`, `affinities.json`
- Updated bilingual `items.json`, `monsters.json`, `shop.json`, `rooms.json`, `placements.json`, `help.json`, `colors.json` for the new catalogs
- `tools/` skill generator and `tools/sim_growth`
- Bilingual content test, 399-skill tests, score-band tests, death/class-swap tests, web/trust/rate-limit tests
- README phone URL, firewall, Tailscale, and internet-exposure section
- Loc strings for class, affinity, death, buttons, password, web, lockout, and `skill.anomaly` (`Loc.T` currently returns the key)

## Files touched

Modified: `README.md`, `content/colors.json`, `content/help.json`, `content/world.json`, contracts (`AreaMap`, `ColorMarkup`, `CommandParser`, `ContentModels`, `DungeonMap`, `Enums`, `IGameWorld`, `Loc`, `Models`), rules (`BattleEngine`, `EntityLabel`, `GameWorld*`, `LootGenerator`, `TargetResolver`, `TextRenderer`), server (`AccountStore`, `ContentFolderStore`, `Game.Server.csproj`, `GameServerHost`, `LocalLogin`, `TraySupport`), `tests/Game.Tests/CommandParserTests.cs`.

New: `AffinityModels.cs`, `CharacterStats.cs`, `ClassModels.cs`, `EnchantmentModels.cs`, `GemModels.cs`, `ModifierModels.cs`, `PlayModels.cs`, `QualityModels.cs`, `SkillModels.cs`, `UpgradeModels.cs`, `EffectRuntime.cs`, `EffectText.cs`, `GameWorld.Buttons.cs`, `GameWorld.Chests.cs`, `GameWorld.Class.cs`, `GameWorld.Magic.cs`, `GameWorld.Play.cs`, `SkillEngine.cs`, `LoginGuard.cs`, `WebSocketLink.cs`, `tests/Game.Tests/ChestTests.cs`, this file.

## Exact next steps

1. Make the tree compile. Add the missing `GameServerHost` methods: `StartWebAsync`, `ReadIdleAsync`, `TryHandlePassword`. Update `LoginAndPositionTests` to the new `CanSkipPassword(remote, name, trusted, trustLoopback, rawTelnet)` signature. Then `dotnet build MudRpg.sln`.
2. Finish the web host on Kestrel: bind `webBind`/`webPort` (default 8080), serve the tap page, WebSocket login that **never** skips the password, remember-me token issue/resume, ANSI text + `state`/`play` pushes, idle timeout, message size limit, per-IP connection cap. If `webCertPath` is set, load the PFX with `webCertPassword` / `VZMUD_WEB_CERT_PASSWORD`. Otherwise document Caddy in front.
3. Implement `password <new>` and `logout all` (revoke tokens and drop other sessions). Wire telnet/JSON/web login through `LoginGuard`. Keep passwordless login only for raw telnet + loopback + `trustLoopback`.
4. Write the vanilla tap page: entity action sheets, two-step pickers, exits, minimap tap, inventory/score/shop/trainer panels, preset chat, keyboard toggle, custom button edit/import/export, login with remember-me token, en + zh-TW.
5. Add Loc strings (keep `Loc.cs` CRLF), content JSON, 399 skills, class tree, exclusive gear, `sim_growth`, and tests. Update existing tests for 8-character registration passwords and the hidden drop-table help checks.
6. Build, run tests, restart the play server, then commit. Push `main` only after build and tests pass.

## Known breakages in this snapshot

- `GameServerHost.cs` references `StartWebAsync`, `ReadIdleAsync`, and `TryHandlePassword`, which are not defined.
- `tests/Game.Tests/LoginAndPositionTests.cs` calls the old 3-argument `CanSkipPassword`.
- New character registration now requires `MinPasswordLength` 8, but existing TCP tests still use passwords such as `pass-a`.
- `login.banner` and `login.badPassword` now expect a length placeholder; Loc strings were not updated.
- Help/look tests that forbid the substring `chance` will fail once the `chance` command is documented.
