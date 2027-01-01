# Tappable entities in the web client

Web `text` messages keep the existing `text` field and, when entity references are found, include `markup`. The markup contains inline entity references of the form U+E000 `type|reference` U+E001 ... U+E002. References identify individual entities. Replay stores the same annotated messages. Telnet continues to receive plain names and ANSI colours.

Web state messages include `play.contextEntities`, with each entity's name, current state and valid actions. Tapping a link opens the context action panel below the Play log; closing it restores the normal entity chips. The browser sends `{ "op": "entity", "ref": "...", "action": "...", "choice": "...", "input": "..." }`. The server checks the current state and executes the action against that exact entity.

Duplicate targets support `N.prefix`, for example `kill 2.rat`, `get 2.potion`, and `get all from 2.rat-corpse`. Existing trailing-number syntax remains supported. `consider <creature>` assesses a creature, `track <creature>` examines tracks, and `trade <player> <item>` transfers an item with the same rules as `give`. `search <creature>-corpse` and `get all from <creature>-corpse` act on one corpse.
