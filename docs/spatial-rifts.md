# Spatial Rift calibration

Spatial Rifts are purely damage-based. Damage dealt by players, monsters, tile effects, traps, and backlash on a dungeon tile is added together over a rolling window. There is no attacker-level requirement. Rift damage itself is not added again, to avoid a feedback loop.

Default values in `content/world.json` under `spatialRift`:

| Setting | Default |
|---|---|
| `rollingWindowMs` | 6000 |
| `baseOverloadThreshold` | 2000 |
| `perDepthThreshold` | 0 |
| `riftTickMs` | 4000 |
| `baseMaxHpDamageFraction` | 0.08 |

The threshold is `baseOverloadThreshold + depth * perDepthThreshold`, so by default it is 2000 at every depth. Previously it was 60 + 15 × depth (90 at depth 2). The values can be changed in content without changing code.

## Damage accounting and rift ticks

Combat messages show the post-mitigation damage of the attack. God mode absorbs the full incoming hit and restores the player; both the displayed message and the rift accumulator use that full amount. Healing and god-mode restoration do not add damage.

Rifts deal damage for the first time one `riftTickMs` interval after opening, and then once per interval. The default is 4000 ms, slower than the normal 1800 ms attack interval. Values that are not slower than the normal attack interval are raised to at least 250 ms above it. A nonpositive value uses the default of 4000 ms. Each target is affected at most once per interval, including when rifts overlap. The base damage remains 8% of maximum HP per tick, modified by rift size, distance, and protection. Expiration is still checked on every server poll.

## Derivation

The reference is a fully equipped level-60 assassin attacking a target with no defense:

- Base attack: 8 + 59 levels × 2 attack per level. No class available before level 60 gives more than 2 attack per level. This gives 126.
- Weapon: generated maximum at depth 5 is 2 + 5 × 2 = 12; Godforged quality adds 6; three Sharpness enchantments at power 5 add 15; five flawless diamonds add 3 each, or 15. Upgrades have no gameplay cap, so the reference assumes +10. The weapon total is 58.
- Assassin affinity with a dagger is 1.4, giving round(58 × 1.4) = 81. Sharpness also adds its 15 again in combat. Attack = 126 + 81 + 15 = 222. Berserk multiplies this by 1.25, giving 278 per hit.
- Critical hits: luck is about 10 + 59 × 0.5668 = 43. Critical chance is 8% + 43 / 4 + 12% = 30%. A critical hit adds half of the hit, 139.
- Timing: normal attacks occur every 1800 ms, or 4 times in 6 seconds. Haste reduces the interval to 1333 ms, allowing 5 attacks in the inclusive 6-second window.
- Expected sustained output: 5 × (278 + 0.30 × 139) ≈ 1599 damage. If all five hits are critical, the output is 2085.
- Four strong anomaly skills add roughly 35 expected damage per round, about 175 over five rounds, bringing the sustained estimate to about 1775.

Natural monsters are much weaker. A depth-5 skeleton has 7 + 5 / 2 = 9 attack, and even at level 60 it has 37 attack; four hits plus criticals remain far below the player reference. Thus the level-60 player build determines the threshold. Rounding the estimate up gives **2000**, about 22 times the previous depth-2 threshold.

## Testing

```text
enter
godmode on
spawn skeleton 90
kill skeleton
riftinfo
```

`spawn <monster-id> [level]` is admin-only and places a non-respawning monster on the current dungeon tile or in the current town room. Level ranges from 1 to 99 and defaults to the current tile depth (1 in town). At level 1 the monster keeps its normal template stats. Above level 1, the template stats at that level are increased by:

- HP: +25 × (level − 1)
- Attack: +round(0.09 × (level² − 1))
- Defense: +(level − 1) / 3, rounded down

A tile holds at most four monsters for this command, matching the four monsters that join a battle.

## Town rooms

Town rooms also support admin spawning, fighting with the kill command, and riftinfo. Town monsters are separate from dungeon monsters, appear only in the room where they were spawned, do not wander, and are removed on death without respawning. Their loot is placed on the ground in that room.

Combat damage accumulates separately for each town room, with the same default threshold of 2000. A town rift affects players, companions, monsters, and NPCs in that room only. It does not spread into other rooms or the dungeon, and it never relocates players.
