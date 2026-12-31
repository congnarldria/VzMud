# Outmatched combat

The outmatched object in content/world.json controls when an attack does no damage.

| Setting | Default | Meaning |
|---|---|---|
| enabled | true | Enable or disable the rule. |
| levelDifference | 30 | Damage is zero if the defender is at least this many levels above the attacker. Zero disables this check. |
| defenseRatio | 2.0 | Damage is zero if effective attack is below effective defense and defense is at least this multiple of the attack. Set to 1 to make every attack below defense deal zero damage. Zero disables this check. |
| powerRatio | 0 | Damage is zero if defender power is at least this multiple of attacker power. Zero disables this check. |
| applyToRifts | true | Apply the level and power checks to Spatial Rifts, using the strongest contributor that opened or strengthened the rift. |

Otherwise combat damage remains the attack minus defense, with the usual minimum of one. Outmatched attacks cannot cause critical, enchantment, or triggered-skill damage, and zero damage does not feed Spatial Rifts. Spatial skills use the caster's level and attack. Environmental rifts with no known contributor keep their previous behavior.

Creature templates in content/monsters.json can define level and power. A level of zero uses the dungeon depth, and a power of zero uses the creature's level. All 15 strong town NPCs have level 90, power 90, and defense 90. Players below level 61 cannot hurt them; a level-90 player can. These hidden stats are not shown in their descriptions.
