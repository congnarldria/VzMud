using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// Player-facing strings. Default language is English. Traditional Chinese is optional via lang zh-TW.
    /// Command verbs and target ids are English. Display language can still switch.
    /// </summary>
    public static class Loc
    {
        public const string English = "en";
        public const string Chinese = "zh-TW";

        public static string Normalize(string? lang)
        {
            if (string.IsNullOrWhiteSpace(lang))
            {
                return English;
            }

            var value = lang.Trim().ToLowerInvariant().Replace('_', '-');
            if (value == "zh" || value == "zh-tw" || value == "zh-hant" || value == "tw" || value == "chinese")
            {
                return Chinese;
            }

            return English;
        }

        public static bool IsChinese(string? lang)
        {
            return Normalize(lang) == Chinese;
        }

        private static readonly object OverrideSync = new object();
        private static Dictionary<string, Dictionary<string, string>> _overrides =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        public static void SetOverrides(Dictionary<string, Dictionary<string, string>>? overrides)
        {
            lock (OverrideSync)
            {
                _overrides = overrides ?? new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            }
        }

        public static string T(string? lang, string key)
        {
            lock (OverrideSync)
            {
                Dictionary<string, string>? over;
                string? overridden;
                if (_overrides.TryGetValue(Normalize(lang), out over) && over != null &&
                    over.TryGetValue(key, out overridden) && !string.IsNullOrEmpty(overridden))
                {
                    return overridden;
                }
            }

            Dictionary<string, string> table = IsChinese(lang) ? Zh : En;
            string value;
            if (table.TryGetValue(key, out value))
            {
                return value;
            }

            if (En.TryGetValue(key, out value))
            {
                return value;
            }

            return key;
        }

        public static string F(string? lang, string key, params object[] args)
        {
            return string.Format(T(lang, key), args);
        }

        public static string DirectionName(string? lang, Direction direction)
        {
            if (IsChinese(lang))
            {
                return Directions.ToChinese(direction);
            }

            switch (direction)
            {
                case Direction.North: return "north";
                case Direction.East: return "east";
                case Direction.South: return "south";
                default: return "west";
            }
        }

        public static string MonsterName(string? lang, string templateId)
        {
            switch (templateId)
            {
                case "slime": return T(lang, "monster.slime");
                case "skeleton": return T(lang, "monster.skeleton");
                case "goblin": return T(lang, "monster.goblin");
                default: return templateId;
            }
        }

        public static bool MatchesMonster(string argument, string templateId, string displayName)
        {
            if (string.IsNullOrWhiteSpace(argument))
            {
                return false;
            }

            if (displayName.IndexOf(argument, StringComparison.OrdinalIgnoreCase) >= 0 ||
                string.Equals(displayName, argument, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var aliases = MonsterAliases(templateId);
            for (var i = 0; i < aliases.Length; i++)
            {
                if (aliases[i].IndexOf(argument, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    argument.IndexOf(aliases[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        public static string[] MonsterAliases(string templateId)
        {
            switch (templateId)
            {
                case "slime": return new[] { "Slime", "slime" };
                case "skeleton": return new[] { "Skeleton", "skeleton" };
                default: return new[] { "Goblin", "goblin" };
            }
        }

        private static readonly Dictionary<string, string> En = new Dictionary<string, string>
        {
            ["login.banner"] = "========================================\r\n  VzMud  ·  server-authoritative  ·  UTF-8\r\n  A new name creates a character. Password must be at least 4 characters.\r\n  Type help for commands. The client cannot cheat; the server checks every action.\r\n========================================\r\n",
            ["login.name"] = "Character name: ",
            ["login.password"] = "Password: ",
            ["login.failed"] = "Login failed. Connection closed.",
            ["login.badName"] = "Name must be 1-16 characters and cannot contain path symbols.",
            ["login.badPassword"] = "Password must be at least 4 characters.",
            ["login.created"] = "New character created.",
            ["login.ok"] = "Login successful.",
            ["login.wrongPassword"] = "Wrong password.",
            ["login.alreadyOnline"] = "That character is already online.",
            ["login.welcome"] = "Welcome back, {0}. Type help for commands.",
            ["login.enterWorld"] = "{0} entered the world.",
            ["login.leaveWorld"] = "{0} left the world.",
            ["login.notInWorld"] = "You are not in the world yet.",
            ["login.bye"] = "Goodbye. Progress is saved by the server.",
            ["error.unknown"] = "I don't understand \"{0}\". Type help for commands.",
            ["error.wall"] = "A wall blocks the way.",
            ["error.tileFull"] = "That tile already has too many adventurers (at most {0}).",
            ["error.gateCrowded"] = "The entrance is too crowded. Try again later.",
            ["error.notLeaderMove"] = "The party leader decides movement. You are a member.",
            ["error.notLeaderTurn"] = "The party leader sets facing.",
            ["error.notLeaderEnter"] = "The party leader must lead the party into the dungeon.",
            ["error.notLeaderLeave"] = "The party leader must lead the party back to town.",
            ["error.noTownExit"] = "There is no exit that way.",
            ["error.alreadyDungeon"] = "You are already in the dungeon.",
            ["error.alreadyTown"] = "You are already in town.",
            ["error.needGate"] = "Go to the square or the dungeon gate, then type enter.",
            ["error.leaveOnlyExit"] = "You can return to town only from the entrance or the far stone door.",
            ["error.noChestHere"] = "There is no chest here.",
            ["error.noChest"] = "There is no unopened chest here.",
            ["error.chestFixed"] = "The chest is too heavy and fixed in place.",
            ["error.chestClosed"] = "{0} is closed.",
            ["error.chestEmpty"] = "{0} is empty.",
            ["error.needContainer"] = "Take that from which container?",
            ["error.nothingPickup"] = "There is nothing here to pick up.",
            ["error.nothingGround"] = "There is nothing on the ground.",
            ["error.noSuchLoot"] = "That item is not on the ground.",
            ["error.noEquip"] = "You do not have that equipment.",
            ["error.notEquip"] = "That is not equipment.",
            ["error.noPotion"] = "You have no potion to use.",
            ["error.restTavern"] = "You can only rest in the tavern.",
            ["error.shopTavern"] = "Only the tavern sells potions.",
            ["error.noGold"] = "Not enough gold (need {0}).",
            ["error.inviteWho"] = "Invite whom?",
            ["error.notOnline"] = "That player is not online.",
            ["error.inviteSelf"] = "You cannot invite yourself.",
            ["error.inviteSamePlace"] = "You can only invite someone standing in the same place.",
            ["error.alreadyParty"] = "That player is already in a party.",
            ["error.partyFull"] = "The party is full (at most 4).",
            ["error.youHaveParty"] = "You are already in a party.",
            ["error.noInvite"] = "You have no party invite.",
            ["error.inviteExpired"] = "The invite expired (the other player is offline or elsewhere).",
            ["error.noParty"] = "You are not in a party.",
            ["error.notInBattle"] = "You are not in combat. Approach a monster or enter the arena first.",
            ["error.notInBattleShort"] = "You are not in combat.",
            ["error.needArena"] = "Go to the arena before challenging anyone.",
            ["error.challengeWho"] = "Challenge whom?",
            ["error.targetNotArena"] = "That player is not in the arena.",
            ["error.someoneFighting"] = "Someone is already fighting.",
            ["error.challengeAlly"] = "You cannot challenge your own party.",
            ["error.notYourPhase"] = "Combat is real-time. Attacks continue on their own.",
            ["error.downed"] = "You are down and must wait for the fight to end.",
            ["error.noTarget"] = "No living foe matches that target.",
            ["error.battleCommand"] = "You cannot use that command in combat.",
            ["error.battleMoveHint"] = "You are fighting. Type flee to try to escape.",
            ["error.sayWhat"] = "Say what?",
            ["error.mapTown"] = "map only works in the dungeon. Town has no dungeon minimap, so there is nothing to show here. Type enter to go to the dungeon, then type map.",
            ["error.notAdmin"] = "Only admins can use builder commands.",
            ["error.reload"] = "Content reload failed: {0}",
            ["error.npcSyntax"] = "Use: npc list | npc add <templateId> [name] | npc remove <id>",
            ["error.npcTemplate"] = "Unknown NPC template {0}.",
            ["error.npcMissing"] = "No NPC placement matches {0}.",
            ["error.descSyntax"] = "Use: desc here <text>",
            ["error.contentWrite"] = "Could not write content files: {0}",
            ["error.askDenied"] = "Only configured bot players can use ask.",
            ["error.askSyntax"] = "Use: ask <text>",
            ["error.askRate"] = "Wait a few seconds before asking again.",
            ["error.bridgeMissing"] = "The bridge isn't configured.",
            ["ok.here"] = "Map {0}  position ({1},{2})",
            ["ok.reload"] = "Content reloaded.",
            ["ok.codeReload"] = "Game code reloaded.",
            ["error.codeReload"] = "Code reload failed: {0}. Keeping the previous code.",
            ["error.codeReloadOff"] = "Code reload is not available.",
            ["ok.color"] = "Color is {0}.",
            ["error.colorSyntax"] = "Use color on or color off.",
            ["error.debugSyntax"] = "Use debug drops.",
            ["ok.respawn"] = "Something stirs and returns.",
            ["look.corpses"] = "Corpses: {0}",
            ["look.corpseLoot"] = "On the corpse: {0}",
            ["ok.npcNone"] = "No NPCs here.",
            ["ok.npcList"] = "NPCs here:\n{0}",
            ["ok.npcAdd"] = "Placed {0} at {1} ({2},{3}).",
            ["ok.npcRemove"] = "Removed {0}.",
            ["ok.desc"] = "Description updated.",
            ["ok.askSent"] = "Sent to VzGame.",
            ["look.npcs"] = "Here: {0}",
            ["ok.inviteSent"] = "Invited {0}.",
            ["ok.inviteRecv"] = "{0} invited you to a party. Type accept or decline.",
            ["ok.joined"] = "You joined {0}'s party.",
            ["ok.memberJoined"] = "{0} joined the party.",
            ["ok.declined"] = "You declined the invite.",
            ["ok.inviteDeclined"] = "{0} declined the invite.",
            ["ok.leftParty"] = "You left the party.",
            ["ok.memberLeft"] = "{0} left the party.",
            ["ok.offlineLeft"] = "{0} went offline and left the party.",
            ["ok.disbanded"] = "The party disbanded.",
            ["ok.newLeader"] = "You are the new party leader.",
            ["ok.enterDungeon"] = "You step into the dark dungeon.",
            ["ok.leaveDungeon"] = "You return to the dungeon gate.",
            ["ok.moved"] = "The party moves {0}.",
            ["ok.turned"] = "You turn to face {0}.",
            ["ok.arrived"] = "You arrive at {0}.",
            ["ok.chest"] = "You open {0}.",
            ["ok.chestAlready"] = "{0} is already open.",
            ["ok.chestRefill"] = "The chest settles shut.",
            ["ok.gold"] = "You pick up {0} gold.",
            ["ok.item"] = "You pick up {0}.",
            ["ok.equip"] = "You equip {0}.",
            ["ok.potion"] = "You drink {0}. HP {1} -> {2}.",
            ["ok.rest"] = "You rest in the tavern. HP is fully restored.",
            ["ok.bought"] = "You buy {0}. Gold left: {1}.",
            ["ok.mode"] = "Control mode is now {0}.",
            ["ok.aiFallbackHint"] = "No usable AI key is configured. Advisor mode will fall back to local auto.",
            ["ok.aiOffline"] = "AI is temporarily offline. Switched to local auto.",
            ["ok.auto"] = "[auto] {0}",
            ["ok.who"] = "Online: {0}",
            ["ok.say"] = "{0}: \"{1}\"",
            ["ok.exp"] = "Gained {0} experience.",
            ["ok.level"] = "Level up! You are now Lv{0}.",
            ["ok.victory"] = "Victory! A corpse remains. Type get.",
            ["ok.defeat"] = "You were defeated and sent back to the tavern to recover.",
            ["ok.arenaWinA"] = "The challenger wins! HP is restored in the arena.",
            ["ok.arenaWinB"] = "The defender wins! HP is restored in the arena.",
            ["ok.encounter"] = "Combat begins.",
            ["ok.arenaStart"] = "Arena battle! {0} versus {1}.",
            ["ok.battleQuit"] = "Disconnecting during combat counts as being downed.",
            ["ok.forfeit"] = "{0} disconnected and is treated as downed.",
            ["ok.wait"] = "{0} waits.",
            ["ok.realtime"] = "Combat is real-time. Attacks continue on their own.",
            ["ok.engage"] = "{0} engages {1}.",
            ["ok.assist"] = "You join the fight to help your party.",
            ["ok.fleeOk"] = "You break away and escape.",
            ["ok.fleeFail"] = "{0} tries to flee but fails.",
            ["ok.fleeOther"] = "{0} flees from the fight.",
            ["ok.combatEnded"] = "The fight breaks up.",
            ["error.fleeWait"] = "You need a moment before trying to flee again.",
            ["error.itemWait"] = "You must wait before using another item.",
            ["error.gearWait"] = "You must wait before changing gear again.",
            ["ok.phasePlayer"] = "The fight continues.",
            ["ok.phaseEnemy"] = "The fight continues.",
            ["ok.phaseFoePlayers"] = "The fight continues.",
            ["ok.phaseRound"] = "The fight continues.",
            ["ok.lang"] = "Language set to {0}.",
            ["ok.langBad"] = "Use lang en or lang zh-TW.",
            ["ok.keyHint"] = "Configure BYOK on the server with environment variables. Do not paste API keys into a public channel. The core never stores a plaintext key.",
            ["town.square"] = "Town Square",
            ["town.tavern"] = "Tavern",
            ["town.gate"] = "Dungeon Gate",
            ["town.arena"] = "Arena",
            ["town.square.desc"] = "A square busy with adventurers. North is the tavern, east is the dungeon gate, south is the arena.",
            ["town.tavern.desc"] = "The hearth is warm. The keeper polishes a mug. Type rest, or buy potion.",
            ["town.gate.desc"] = "A huge stone door leads underground. Type enter to start exploring.",
            ["town.arena.desc"] = "Old sword marks scar the sand. Type challenge <name> to fight in real time.",
            ["town.square.exits"] = "north (tavern), east (dungeon gate), south (arena)",
            ["town.tavern.exits"] = "south (square)",
            ["town.gate.exits"] = "west (square)",
            ["town.arena.exits"] = "north (square)",
            ["look.town"] = "[{0}]\n{1}\nExits: {2}",
            ["look.people"] = "Present: {0}",
            ["look.dungeon"] = "[Dungeon ({0},{1}) depth {2}] facing {3}",
            ["look.exits"] = "Exits: {0}",
            ["look.monsters"] = "Monsters: {0}",
            ["look.chest"] = "There is a chest here.",
            ["look.chests"] = "Chests: {0}",
            ["look.inChest"] = "In the chest: {0}",
            ["look.chestOpen"] = "open",
            ["look.chestEmpty"] = "empty",
            ["chest.name"] = "Chest",
            ["examine.chestClosed"] = "{0} is closed.",
            ["examine.chestOpen"] = "{0} is open. {1}",
            ["examine.chestEmpty"] = "{0} is open and empty.",
            ["look.ground"] = "On the ground: {0}",
            ["look.gold"] = "{0} gold",
            ["look.party"] = "Party size {0} / tile {1}/{2}",
            ["look.battleHint"] = "Commands: kill <id>, hit <id>, flee, use potion, look, say",
            ["tile.wall"] = "A thick stone wall blocks the way.",
            ["tile.start"] = "Dungeon entrance. Damp stairs lead back to town. Torches crackle on the walls.",
            ["tile.exit"] = "A stone door at the far end. Beyond it you can return to town.",
            ["tile.chest"] = "A dust-covered chest sits in the corner.",
            ["tile.floor1"] = "The flagstones are damp, and moss climbs the walls. ({0},{1}).",
            ["tile.floor2"] = "The corridor darkens. The air smells of mildew. ({0},{1}).",
            ["tile.floor3"] = "A deep passage swallows every footstep. ({0},{1}).",
            ["tile.monsters"] = " Monsters lurk here.",
            ["tile.cleared"] = " Footprints remain after the fight.",
            ["monster.goblin"] = "Goblin",
            ["monster.slime"] = "Slime",
            ["monster.skeleton"] = "Skeleton",
            ["item.potion"] = "Healing Potion",
            ["item.potionStrong"] = "Concentrated Healing Potion",
            ["item.starter"] = "Training Shortsword",
            ["item.weapon"] = "{0} (weapon ATK+{1})",
            ["item.armor"] = "{0} (armor DEF+{1})",
            ["item.potionDesc"] = "{0} (restores {1} HP)",
            ["mode.manual"] = "Manual",
            ["mode.auto"] = "LocalAuto",
            ["mode.ai"] = "AI advisor AI_BYOK",
            ["status.line1"] = "[{0}] Lv{1}  EXP {2}/{3}",
            ["status.line2"] = "HP {0}/{1}  ATK {2}  DEF {3}  SPD {4}",
            ["status.line3"] = "Move {0}  Range {1}  Gold {2}",
            ["status.weapon"] = "Weapon: {0}",
            ["status.armor"] = "Armor: {0}",
            ["status.none"] = "none",
            ["status.mode"] = "Mode: {0}",
            ["inv.empty"] = "Your pack is empty.",
            ["inv.title"] = "[Inventory]",
            ["map.title"] = "[Minimap {0}] facing {1}  position ({2},{3})",
            ["map.legend"] = "Legend: arrow=you  #wall  .floor  !monster  Cchest  Sstart  Eexit  @other",
            ["map.legend.area"] = "Legend: arrow=you  #wall  .street  Ssquare  Ttavern  Ggate  Aarena  @other",
            ["party.title"] = "[Party]",
            ["battle.ended"] = "The battle is already over.",
            ["battle.downMove"] = "You are down and cannot move.",
            ["battle.acted"] = "Your next swing is not ready yet.",
            ["battle.moved"] = "You are fighting. Type flee to try to escape.",
            ["battle.badTile"] = "You cannot move to that tile.",
            ["battle.occupied"] = "That tile is occupied.",
            ["battle.stay"] = "{0} holds position.",
            ["battle.range"] = "Out of move range (move {0}).",
            ["battle.movedTo"] = "{0} moves to ({1},{2}).",
            ["battle.downAtk"] = "You are down and cannot attack.",
            ["battle.noTarget"] = "No attack target found.",
            ["battle.ally"] = "You cannot attack an ally.",
            ["battle.outOfRange"] = "That foe is not in this fight.",
            ["battle.hit"] = "{0} attacks {1} for {2} damage.",
            ["battle.kill"] = " {0} falls.",
            ["battle.hp"] = " {0} has {1}/{2} HP left.",
            ["battle.title"] = "[Combat] {0}",
            ["battle.phase.player"] = "fighting",
            ["battle.phase.enemy"] = "fighting",
            ["battle.phase.fighting"] = "fighting",
            ["battle.phase.ended"] = "ended",
            ["battle.legend"] = "Fighters:",
            ["battle.unit"] = "  {0} HP {1}/{2}  target: {3}",
            ["battle.actedMark"] = "",
            ["battle.noTargetShort"] = "none",
            ["help"] = "======== Commands ========\nTopics: help movement | look | items | combat | party | shop | social | battle | match\nMove: n s e w ne nw se sw u d | go <dir> | forward back left right\nLook: l / look [id]    Items: i / inventory | sc / score | hp\nLoot: get <id|all> | drop <id> | give <id|amount> to <player>\nGear: wield <id> | unwield | wear <id> | remove <id|all>\nFight: kill <id> | hit <id> | flee    Combat is real-time; attacks continue on their own\nParty: party | party invite <id> | party join | party leave | party disband | follow <id>\nShop: list | buy <id>     Talk: say <msg> | 'msg | tell <id> <msg> | reply <msg> | chat <msg> | emote <text> | who\nOther: alias | alias <name> <command $*> | alias -d <name> | h | lang en | lang zh-TW | color on|off | help | quit\nAliases are saved on the character. Self-aliases and loops are rejected.\nmap shows the explored tiles of the current map, including town, dungeon, and arena.\nAdmins: here | npc list | npc add <templateId> [name] | npc remove <id> | desc here <text> | reload | reload code\nBot players: ask <text>\nTargets: any prefix of the id works, case-insensitive. kill g, kill gob, and kill goblin all match.\nIf several things match, the first in room/list order wins. Add a number for the Nth match: kill g 2, potion 3.\nShown names include the English id in parentheses, for example Goblin (goblin).\nCommands, aliases, ids, and player names are all case-insensitive, including login.\nCommands and target ids are English only. color on|off toggles ANSI colours.\nThe server validates every action.",
            ["help.movement"] = "Movement: n s e w ne nw se sw u d, or go <dir>. Dungeon crawl also accepts forward, back, left, right. At the dungeon entrance, u returns to town.",
            ["help.look"] = "l or look shows the room. look <id> or examine <id> inspects a player, monster, item, corpse, or chest. Names show the English id in parentheses. map shows the tiles you have explored on the current map, including town, dungeon, and arena.",
            ["help.items"] = "i / inventory lists items. get <id> or get all picks up loot. get <id|all> from chest takes from an opened chest. drop <id> puts an item down. give <id|amount> to <player> transfers an item or gold. wield/unwield weapons; wear/remove armor. open <id> opens a chest.",
            ["help.combat"] = "Monsters in a room do not attack until you kill <id> or hit <id>. That starts a real-time fight and the target fights back. The server heartbeat resolves attacks. flee tries to escape. You can use, wield, look, and say at any time.",
            ["help.party"] = "party shows the group. party invite <id>, party join, party leave, party disband. follow <id> walks with another player. A tile holds at most 4 characters.",
            ["help.shop"] = "In the tavern, list shows goods and buy <id> purchases them. rest restores HP.",
            ["help.social"] = "say <msg> or '<msg> speaks to the room. tell <id> <msg> whispers. reply <msg> answers the last tell. chat <msg> talks to everyone online. emote <text> performs an action. who lists online players.",
            ["help.battle"] = "Real-time room combat starts only when you kill <id> or hit <id>. Monsters do not attack on sight unless the server aggro switch is on. After combat starts, attacks resolve on the server heartbeat. flee has a success chance. Party members in the same place auto-assist. Unit targets use the same prefix and index rules.",
            ["help.match"] = "Target matching: type any prefix of the English id, ignoring case. kill g, look gob, get p, tell a hi, and party invite b all work. The first match in room or list order wins. An optional number picks the Nth match: kill goblin 2, get potion 1. An index past the last match is an error. The same rules apply to combat targets and to player names.",
            ["json.bad"] = "JSON could not be parsed",
            ["json.needLogin"] = "login first",
            ["json.loginFailed"] = "login failed",
            ["server.start"] = "Starting VzMud server...",
            ["server.data"] = "Data directory: {0}",
            ["server.key"] = "Put the AI key in environment variable MUD_AI_API_KEY. Do not hardcode it.",
            ["server.ports"] = "Telnet port: {0}  JSON port: {1}",
            ["server.telnet"] = "On Windows 10: telnet localhost {0}",
            ["server.stop"] = "Press Ctrl+C to stop.",
            ["ok.drop"] = "You drop {0}.",
            ["ok.give"] = "You give {0} to {1}.",
            ["ok.receive"] = "{0} gives you {1}.",
            ["ok.unwield"] = "You unwield {0}.",
            ["ok.remove"] = "You remove {0}.",
            ["ok.tell"] = "You tell {0}: {1}",
            ["ok.tellRecv"] = "{0} tells you: {1}",
            ["ok.chat"] = "[chat] {0}: {1}",
            ["ok.emote"] = "{0} {1}",
            ["ok.follow"] = "You follow {0}.",
            ["ok.unfollow"] = "You stop following.",
            ["ok.aliasSet"] = "Alias {0} = {1}",
            ["ok.aliasList"] = "Aliases:\n{0}",
            ["ok.aliasEmpty"] = "You have no aliases.",
            ["ok.aliasDeleted"] = "Deleted alias {0}.",
            ["ok.history"] = "History:\n{0}",
            ["ok.historyEmpty"] = "No command history yet.",
            ["ok.shop"] = "Shop:\n{0}",
            ["ok.hp"] = "HP {0}/{1}",
            ["ok.lookAt"] = "{0}",
            ["error.noItem"] = "You do not have that item.",
            ["error.giveSyntax"] = "Use: give <id|amount> to <player>",
            ["error.notHere"] = "That person is not here.",
            ["error.noTell"] = "Tell whom, and what?",
            ["error.noReply"] = "You have nobody to reply to.",
            ["error.nothingWielded"] = "You are not wielding anything.",
            ["error.nothingWorn"] = "You are not wearing that.",
            ["error.aliasSyntax"] = "Use: alias <name> <command>",
            ["error.aliasDeleteSyntax"] = "Use: alias -d <name>",
            ["error.aliasMissing"] = "No alias named {0}.",
            ["error.aliasSelf"] = "Alias {0} cannot expand to itself.",
            ["error.aliasLoop"] = "Alias {0} would loop: {1}.",
            ["error.shopOnly"] = "There is no shop here.",
            ["error.noSuchGood"] = "The shop does not sell that.",
            ["error.followSelf"] = "You cannot follow yourself.",
            ["error.noFollow"] = "You are not following anyone.",
            ["error.cantDrop"] = "You cannot drop that here.",
            ["error.needTarget"] = "Name a target.",
            ["error.noMatch"] = "No match for '{0}'.",
            ["error.badIndex"] = "There is no '{0} {1}' here. {2} match(es).",
            ["error.noVertical"] = "There is no exit that way.",
            ["error.notWeapon"] = "That is not a weapon.",
            ["error.notArmor"] = "That is not armor.",
            ["ok.wield"] = "You wield {0}.",
            ["ok.wear"] = "You wear {0}."
        };

        private static readonly Dictionary<string, string> Zh = new Dictionary<string, string>
        {
            ["login.banner"] = "========================================\r\n  VzMud  ·  伺服器權威  ·  UTF-8\r\n  新名稱會自動建立角色。密碼至少 4 碼。\r\n  輸入 help 查看指令。指令只用英文。禁止客戶端作弊。\r\n========================================\r\n",
            ["login.name"] = "角色名稱：",
            ["login.password"] = "密碼：",
            ["login.failed"] = "登入失敗，連線結束。",
            ["login.badName"] = "名稱需為 1～16 個字，且不可含路徑符號。",
            ["login.badPassword"] = "密碼至少 4 個字元。",
            ["login.created"] = "新角色已建立。",
            ["login.ok"] = "登入成功。",
            ["login.wrongPassword"] = "密碼錯誤。",
            ["login.alreadyOnline"] = "此角色已在線上。",
            ["login.welcome"] = "歡迎回來，{0}。輸入 help 查看指令。",
            ["login.enterWorld"] = "{0} 進入了世界。",
            ["login.leaveWorld"] = "{0} 離開了世界。",
            ["login.notInWorld"] = "尚未進入世界。",
            ["login.bye"] = "再見。進度已交由伺服器保存。",
            ["error.unknown"] = "聽不懂「{0}」。輸入 help 查看指令。",
            ["error.wall"] = "那邊是牆，無法前進。",
            ["error.tileFull"] = "那一格已有太多冒險者（每格最多 {0} 人）。",
            ["error.gateCrowded"] = "入口太擠了，稍後再進去。",
            ["error.notLeaderMove"] = "隊伍移動由隊長決定。你目前是隊員。",
            ["error.notLeaderTurn"] = "面向由隊長調整。",
            ["error.notLeaderEnter"] = "請由隊長帶隊進入地城。",
            ["error.notLeaderLeave"] = "請由隊長帶隊回城。",
            ["error.noTownExit"] = "這個方向沒有出路。",
            ["error.alreadyDungeon"] = "你已經在地城裡。",
            ["error.alreadyTown"] = "你已經在城鎮。",
            ["error.needGate"] = "請先到廣場或地城入口，再輸入 enter。",
            ["error.leaveOnlyExit"] = "只有入口或深處石門可以回城。",
            ["error.noChestHere"] = "這裡沒有寶箱。",
            ["error.noChest"] = "這裡沒有可打開的寶箱。",
            ["error.chestFixed"] = "寶箱太重，而且固定在原地。",
            ["error.chestClosed"] = "{0} 是關著的。",
            ["error.chestEmpty"] = "{0} 是空的。",
            ["error.needContainer"] = "要從哪個容器拿取？",
            ["error.nothingPickup"] = "這裡沒有可撿的東西。",
            ["error.nothingGround"] = "地上什麼都沒有。",
            ["error.noSuchLoot"] = "地上沒有那樣東西。",
            ["error.noEquip"] = "背包裡沒有這件裝備。",
            ["error.notEquip"] = "這不是可裝備的物品。",
            ["error.noPotion"] = "沒有可用的藥水。",
            ["error.restTavern"] = "只有酒館可以休息。",
            ["error.shopTavern"] = "只有酒館出售藥水。",
            ["error.noGold"] = "金幣不足（需要 {0}）。",
            ["error.inviteWho"] = "邀請誰？",
            ["error.notOnline"] = "對方不在線上。",
            ["error.inviteSelf"] = "不能邀請自己。",
            ["error.inviteSamePlace"] = "只能邀請站在同一地點的冒險者。",
            ["error.alreadyParty"] = "對方已有隊伍。",
            ["error.partyFull"] = "隊伍已滿（最多 4 人）。",
            ["error.youHaveParty"] = "你已經在隊伍中。",
            ["error.noInvite"] = "目前沒有隊伍邀請。",
            ["error.inviteExpired"] = "邀請已失效（對方離線或不在同一地點）。",
            ["error.noParty"] = "你沒有隊伍。",
            ["error.notInBattle"] = "現在不在戰鬥中。靠近怪物或進入競技場後再攻擊。",
            ["error.notInBattleShort"] = "現在不在戰鬥中。",
            ["error.needArena"] = "請先到競技場再挑戰。",
            ["error.challengeWho"] = "挑戰誰？",
            ["error.targetNotArena"] = "對方不在競技場。",
            ["error.someoneFighting"] = "有人正在戰鬥中。",
            ["error.challengeAlly"] = "不能挑戰自己的隊友。",
            ["error.notYourPhase"] = "戰鬥是即時進行的，攻擊會自動繼續。",
            ["error.downed"] = "你已倒下，等待戰鬥結束。",
            ["error.noTarget"] = "沒有符合的存活敵人。",
            ["error.battleCommand"] = "戰鬥中無法執行這個指令。",
            ["error.battleMoveHint"] = "你正在戰鬥。輸入 flee 嘗試逃跑。",
            ["error.sayWhat"] = "要說什麼？",
            ["error.mapTown"] = "map 只能在地城使用。城鎮沒有地城小地圖，所以這裡無法顯示。請先輸入 enter 進入地城，再輸入 map。",
            ["error.notAdmin"] = "只有管理員可以使用建造指令。",
            ["error.reload"] = "內容重載失敗：{0}",
            ["error.npcSyntax"] = "用法：npc list｜npc add <模板id> [名稱]｜npc remove <id>",
            ["error.npcTemplate"] = "未知的 NPC 模板 {0}。",
            ["error.npcMissing"] = "找不到符合 {0} 的 NPC。",
            ["error.descSyntax"] = "用法：desc here <文字>",
            ["error.contentWrite"] = "無法寫入內容檔：{0}",
            ["error.askDenied"] = "只有設定過的 bot 角色可以使用 ask。",
            ["error.askSyntax"] = "用法：ask <文字>",
            ["error.askRate"] = "請稍候幾秒再問。",
            ["error.bridgeMissing"] = "橋接尚未設定。",
            ["ok.here"] = "地圖 {0}  位置({1},{2})",
            ["ok.reload"] = "內容已重載。",
            ["ok.codeReload"] = "遊戲程式已重載。",
            ["error.codeReload"] = "程式重載失敗：{0}。繼續使用先前的程式。",
            ["error.codeReloadOff"] = "目前無法重載程式。",
            ["ok.color"] = "顏色為 {0}。",
            ["error.colorSyntax"] = "請用 color on 或 color off。",
            ["error.debugSyntax"] = "請用 debug drops。",
            ["ok.respawn"] = "有東西重新出現了。",
            ["look.corpses"] = "屍體：{0}",
            ["look.corpseLoot"] = "屍體上：{0}",
            ["ok.npcNone"] = "這裡沒有 NPC。",
            ["ok.npcList"] = "這裡的 NPC：\n{0}",
            ["ok.npcAdd"] = "已放置 {0} 於 {1} ({2},{3})。",
            ["ok.npcRemove"] = "已移除 {0}。",
            ["ok.desc"] = "描述已更新。",
            ["ok.askSent"] = "已送到 VzGame。",
            ["look.npcs"] = "這裡有：{0}",
            ["ok.inviteSent"] = "已邀請 {0}。",
            ["ok.inviteRecv"] = "{0} 邀請你加入隊伍。輸入 accept 或 decline。",
            ["ok.joined"] = "你加入了 {0} 的隊伍。",
            ["ok.memberJoined"] = "{0} 加入了隊伍。",
            ["ok.declined"] = "你拒絕了邀請。",
            ["ok.inviteDeclined"] = "{0} 拒絕了邀請。",
            ["ok.leftParty"] = "你離開了隊伍。",
            ["ok.memberLeft"] = "{0} 離開了隊伍。",
            ["ok.offlineLeft"] = "{0} 離線離開隊伍。",
            ["ok.disbanded"] = "隊伍已解散。",
            ["ok.newLeader"] = "你成為新隊長。",
            ["ok.enterDungeon"] = "你們踏入陰暗的地城。",
            ["ok.leaveDungeon"] = "你們回到地城入口。",
            ["ok.moved"] = "隊伍向{0}移動。",
            ["ok.turned"] = "你轉向{0}。",
            ["ok.arrived"] = "你們來到{0}。",
            ["ok.chest"] = "你打開了 {0}。",
            ["ok.chestAlready"] = "{0} 已經打開了。",
            ["ok.chestRefill"] = "寶箱又合上了。",
            ["ok.gold"] = "你撿起 {0} 金幣。",
            ["ok.item"] = "你撿起了 {0}。",
            ["ok.equip"] = "你裝備了 {0}。",
            ["ok.potion"] = "你喝下{0}，HP {1} → {2}。",
            ["ok.rest"] = "你在酒館休息，HP 完全回復。",
            ["ok.bought"] = "你買下 {0}，剩餘金幣 {1}。",
            ["ok.mode"] = "操作模式改為 {0}。",
            ["ok.aiFallbackHint"] = "尚未設定可用的 AI 金鑰，軍師模式會在決策時自動改用本地掛機。",
            ["ok.aiOffline"] = "AI 暫時離線，已自動切換為本地掛機模式。",
            ["ok.auto"] = "〔掛機〕{0}",
            ["ok.who"] = "在線：{0}",
            ["ok.say"] = "{0}：「{1}」",
            ["ok.exp"] = "獲得經驗 {0}。",
            ["ok.level"] = "升級！現在是 Lv{0}。",
            ["ok.victory"] = "戰鬥勝利！留下一具屍體，輸入 get。",
            ["ok.defeat"] = "你們被打敗，被送回酒館休養。",
            ["ok.arenaWinA"] = "挑戰方獲勝！雙方 HP 已在競技場回復。",
            ["ok.arenaWinB"] = "應戰方獲勝！雙方 HP 已在競技場回復。",
            ["ok.encounter"] = "戰鬥開始。",
            ["ok.arenaStart"] = "競技場開戰！{0} 對上 {1}。",
            ["ok.battleQuit"] = "戰鬥中離線將視為倒下。",
            ["ok.forfeit"] = "{0} 離線，視同倒下。",
            ["ok.wait"] = "{0} 待機。",
            ["ok.realtime"] = "戰鬥是即時進行的，攻擊會自動繼續。",
            ["ok.engage"] = "{0} 與 {1} 交戰。",
            ["ok.assist"] = "你加入戰鬥，協助隊友。",
            ["ok.fleeOk"] = "你脫離戰鬥並逃走了。",
            ["ok.fleeFail"] = "{0} 試圖逃跑，但失敗了。",
            ["ok.fleeOther"] = "{0} 逃離了戰鬥。",
            ["ok.combatEnded"] = "戰鬥解散了。",
            ["error.fleeWait"] = "還要再等一下才能再次逃跑。",
            ["error.itemWait"] = "還要再等一下才能再使用物品。",
            ["error.gearWait"] = "還要再等一下才能再更換裝備。",
            ["ok.phasePlayer"] = "戰鬥持續進行。",
            ["ok.phaseEnemy"] = "戰鬥持續進行。",
            ["ok.phaseFoePlayers"] = "戰鬥持續進行。",
            ["ok.phaseRound"] = "戰鬥持續進行。",
            ["ok.lang"] = "語言已設為 {0}。",
            ["ok.langBad"] = "請使用 lang en 或 lang zh-TW。",
            ["ok.keyHint"] = "請在伺服器端以環境變數設定 BYOK，不要把金鑰打在公開頻道。核心不會保存明文金鑰。",
            ["town.square"] = "城鎮廣場",
            ["town.tavern"] = "酒館",
            ["town.gate"] = "地城入口",
            ["town.arena"] = "競技場",
            ["town.square.desc"] = "冒險者來往的廣場。北面是酒館，東面是地城入口，南面是競技場。",
            ["town.tavern.desc"] = "爐火溫暖。老闆擦著杯子。可 rest 或 buy potion。",
            ["town.gate.desc"] = "巨大的石門通往地下。輸入 enter 開始探索。",
            ["town.arena.desc"] = "沙地上留著舊日劍痕。輸入 challenge <名字> 進行即時對決。",
            ["town.square.exits"] = "北（酒館）、東（地城入口）、南（競技場）",
            ["town.tavern.exits"] = "南（廣場）",
            ["town.gate.exits"] = "西（廣場）",
            ["town.arena.exits"] = "北（廣場）",
            ["look.town"] = "【{0}】\n{1}\n出口：{2}",
            ["look.people"] = "在場：{0}",
            ["look.dungeon"] = "【地城 ({0},{1}) 深度{2}】面向{3}",
            ["look.exits"] = "出口：{0}",
            ["look.monsters"] = "怪物：{0}",
            ["look.chest"] = "這裡有一只寶箱。",
            ["look.chests"] = "寶箱：{0}",
            ["look.inChest"] = "寶箱內：{0}",
            ["look.chestOpen"] = "已打開",
            ["look.chestEmpty"] = "空的",
            ["chest.name"] = "寶箱",
            ["examine.chestClosed"] = "{0} 是關著的。",
            ["examine.chestOpen"] = "{0} 已打開。{1}",
            ["examine.chestEmpty"] = "{0} 已打開，裡面是空的。",
            ["look.ground"] = "地上：{0}",
            ["look.gold"] = "{0} 金幣",
            ["look.party"] = "隊伍人數 {0}／本格 {1}/{2}",
            ["look.battleHint"] = "輸入：kill <id>、hit <id>、flee、use potion、look、say",
            ["tile.wall"] = "厚實的石牆擋住去路。",
            ["tile.start"] = "地城入口。潮濕的階梯通往城鎮，火把在牆上噼啪作響。",
            ["tile.exit"] = "深處的石門。推開後可以返回城鎮。",
            ["tile.chest"] = "角落放著一只落滿灰塵的寶箱。",
            ["tile.floor1"] = "石板地面微微潮濕，牆上長著青苔。（{0},{1}）。",
            ["tile.floor2"] = "甬道轉暗，空氣帶著霉味。（{0},{1}）。",
            ["tile.floor3"] = "深處迴廊，腳步聲被黑暗吞沒。（{0},{1}）。",
            ["tile.monsters"] = "這裡有怪物徘徊。",
            ["tile.cleared"] = "戰鬥後的地面還留著腳印。",
            ["monster.goblin"] = "哥布林",
            ["monster.slime"] = "史萊姆",
            ["monster.skeleton"] = "骷髏兵",
            ["item.potion"] = "治療藥水",
            ["item.potionStrong"] = "濃縮治療藥水",
            ["item.starter"] = "練習用短劍",
            ["item.weapon"] = "{0}（武器 攻擊+{1}）",
            ["item.armor"] = "{0}（防具 防禦+{1}）",
            ["item.potionDesc"] = "{0}（回復 {1} HP）",
            ["mode.manual"] = "手動 Manual",
            ["mode.auto"] = "本地掛機 LocalAuto",
            ["mode.ai"] = "AI 軍師 AI_BYOK",
            ["status.line1"] = "【{0}】 Lv{1}  EXP {2}/{3}",
            ["status.line2"] = "HP {0}/{1}  攻擊 {2}  防禦 {3}  速度 {4}",
            ["status.line3"] = "移動 {0}  射程 {1}  金幣 {2}",
            ["status.weapon"] = "武器：{0}",
            ["status.armor"] = "防具：{0}",
            ["status.none"] = "無",
            ["status.mode"] = "模式：{0}",
            ["inv.empty"] = "背包是空的。",
            ["inv.title"] = "【背包】",
            ["map.title"] = "【小地圖 {0}】面向{1}  位置({2},{3})",
            ["map.legend"] = "符號：箭頭=你  #牆  .地板  !怪  C箱  S入口  E出口  @其他冒險者",
            ["map.legend.area"] = "符號：箭頭=你  #牆  .街道  S廣場  T酒館  G城門  A競技場  @其他冒險者",
            ["party.title"] = "【隊伍】",
            ["battle.ended"] = "戰鬥已結束。",
            ["battle.downMove"] = "你已倒下，無法移動。",
            ["battle.acted"] = "下一次攻擊尚未準備好。",
            ["battle.moved"] = "你正在戰鬥。輸入 flee 嘗試逃跑。",
            ["battle.badTile"] = "無法移動到該格。",
            ["battle.occupied"] = "該格已有單位。",
            ["battle.stay"] = "{0} 原地待命。",
            ["battle.range"] = "超出移動範圍（移動力 {0}）。",
            ["battle.movedTo"] = "{0} 移動到 ({1},{2})。",
            ["battle.downAtk"] = "你已倒下，無法攻擊。",
            ["battle.noTarget"] = "找不到攻擊目標。",
            ["battle.ally"] = "不能攻擊同伴。",
            ["battle.outOfRange"] = "那個敵人沒有在這場戰鬥中。",
            ["battle.hit"] = "{0} 攻擊 {1}，造成 {2} 傷害。",
            ["battle.kill"] = "{0} 倒下了。",
            ["battle.hp"] = "{0} 剩餘 HP {1}/{2}。",
            ["battle.title"] = "【戰鬥】{0}",
            ["battle.phase.player"] = "交戰中",
            ["battle.phase.enemy"] = "交戰中",
            ["battle.phase.fighting"] = "交戰中",
            ["battle.phase.ended"] = "結束",
            ["battle.legend"] = "參戰者：",
            ["battle.unit"] = "  {0} HP {1}/{2}  目標：{3}",
            ["battle.actedMark"] = "",
            ["battle.noTargetShort"] = "無",
            ["help"] = "======== 指令說明 ========\n主題：help movement | look | items | combat | party | shop | social | battle | match\n移動：n s e w ne nw se sw u d｜go <方向>｜forward back left right\n觀察：l / look [id]　物品：i / inventory｜sc / score｜hp\n撿取：get <id|all>｜drop <id>｜give <id|數量> to <玩家>\n裝備：wield <id>｜unwield｜wear <id>｜remove <id|all>\n戰鬥：kill <id>｜hit <id>｜flee　戰鬥即時進行，攻擊會自動繼續\n隊伍：party｜party invite <id>｜party join｜party leave｜party disband｜follow <id>\n商店：list｜buy <id>　交談：say｜'｜tell｜reply｜chat｜emote｜who\n其他：alias｜alias <名稱> <指令 $*>｜alias -d <名稱>｜h｜lang en｜lang zh-TW｜color on|off｜help｜quit\n別名會存到角色上。指向自己或形成循環的別名會被拒絕。\nmap 顯示目前地圖上你已探索的格子，城鎮、地城、競技場都可以。\n管理員：here｜npc list｜npc add <模板id> [名稱]｜npc remove <id>｜desc here <文字>｜reload\nBot 角色：ask <文字>\n目標可用 id 的任意前綴，不分大小寫。kill g、kill gob、kill goblin 都可以。\n多個符合時取房間／列表中的第一個。加數字可選第 N 個：kill g 2、potion 3。\n指令、別名、id、玩家名稱（含登入）都不分大小寫。\n指令與目標 id 只用英文。color on|off 開關顏色。顯示語言仍可用 lang zh-TW。",
            ["help.movement"] = "移動：n s e w ne nw se sw u d，或 go <方向>。地城也可 forward、back、left、right。在入口輸入 u 可回城。",
            ["help.look"] = "l 或 look 查看房間。look <id> 或 examine <id> 查看玩家、怪物、物品、屍體或寶箱。名稱後面會顯示英文 id。map 顯示目前地圖上你已探索的格子，城鎮、地城、競技場都可以。",
            ["help.items"] = "i 查看背包。get <id> 或 get all 撿取。get <id|all> from chest 從已打開的寶箱拿取。drop <id> 丟下。give <id|數量> to <玩家> 給予物品或金幣。wield/unwield 武器；wear/remove 防具。open <id> 打開寶箱。",
            ["help.combat"] = "房間裡的怪物不會主動攻擊，直到你 kill <id> 或 hit <id>。這會開始即時戰鬥，目標會還手。伺服器心跳結算攻擊。flee 嘗試逃跑。戰鬥中仍可 use、wield、look、say。",
            ["help.party"] = "party 顯示隊伍。party invite / join / leave / disband。follow <id> 跟隨其他玩家。每格最多 4 人。",
            ["help.shop"] = "酒館中 list 查看商品，buy <id> 購買。rest 回復 HP。",
            ["help.social"] = "say 或 ' 對房間說話。tell 密語。reply 回覆。chat 對全服說話。emote 做動作。who 列出在線玩家。",
            ["help.battle"] = "即時房間戰鬥只在你 kill <id> 或 hit <id> 後開始。除非伺服器開啟 aggro，怪物不會一見面就攻擊。開戰後攻擊由伺服器心跳結算。flee 有成功機率。同一地點的隊友會自動助戰。單位目標同樣使用前綴與序號。",
            ["help.match"] = "目標比對：輸入英文 id 的任意前綴，不分大小寫。kill g、look gob、get p、tell a hi、party invite b 都可以。多個符合時取第一個。加數字選第 N 個：kill goblin 2。序號超出範圍會提示錯誤。戰鬥目標與玩家名稱使用同一套規則。",
            ["json.bad"] = "JSON 無法解析",
            ["json.needLogin"] = "請先 login",
            ["json.loginFailed"] = "登入失敗",
            ["server.start"] = "啟動 VzMud 伺服器…",
            ["server.data"] = "資料目錄：{0}",
            ["server.key"] = "AI 金鑰請放環境變數 MUD_AI_API_KEY，不要寫進程式。",
            ["server.ports"] = "Telnet 埠：{0}  JSON 埠：{1}",
            ["server.telnet"] = "Windows 10 可用： telnet localhost {0}",
            ["server.stop"] = "按 Ctrl+C 結束。",
            ["ok.drop"] = "你丟下 {0}。",
            ["ok.give"] = "你把 {0} 給了 {1}。",
            ["ok.receive"] = "{0} 給了你 {1}。",
            ["ok.unwield"] = "你卸下 {0}。",
            ["ok.remove"] = "你脫下 {0}。",
            ["ok.tell"] = "你告訴 {0}：{1}",
            ["ok.tellRecv"] = "{0} 告訴你：{1}",
            ["ok.chat"] = "[chat] {0}：{1}",
            ["ok.emote"] = "{0} {1}",
            ["ok.follow"] = "你開始跟隨 {0}。",
            ["ok.unfollow"] = "你停止跟隨。",
            ["ok.aliasSet"] = "別名 {0} = {1}",
            ["ok.aliasList"] = "別名：\n{0}",
            ["ok.aliasEmpty"] = "你還沒有別名。",
            ["ok.aliasDeleted"] = "已刪除別名 {0}。",
            ["ok.history"] = "歷史：\n{0}",
            ["ok.historyEmpty"] = "還沒有指令紀錄。",
            ["ok.shop"] = "商店：\n{0}",
            ["ok.hp"] = "HP {0}/{1}",
            ["ok.lookAt"] = "{0}",
            ["error.noItem"] = "你沒有那樣東西。",
            ["error.giveSyntax"] = "用法：give <id|數量> to <玩家>",
            ["error.notHere"] = "對方不在這裡。",
            ["error.noTell"] = "要告訴誰、說什麼？",
            ["error.noReply"] = "沒有可以回覆的對象。",
            ["error.nothingWielded"] = "你沒有裝備武器。",
            ["error.nothingWorn"] = "你沒有穿戴那樣東西。",
            ["error.aliasSyntax"] = "用法：alias <名稱> <指令>",
            ["error.aliasDeleteSyntax"] = "用法：alias -d <名稱>",
            ["error.aliasMissing"] = "沒有名為 {0} 的別名。",
            ["error.aliasSelf"] = "別名 {0} 不能展開成自己。",
            ["error.aliasLoop"] = "別名 {0} 會形成循環：{1}。",
            ["error.shopOnly"] = "這裡沒有商店。",
            ["error.noSuchGood"] = "商店沒有賣那樣東西。",
            ["error.followSelf"] = "不能跟隨自己。",
            ["error.noFollow"] = "你沒有在跟隨任何人。",
            ["error.cantDrop"] = "這裡不能丟東西。",
            ["error.needTarget"] = "請指定目標。",
            ["error.noMatch"] = "找不到「{0}」。",
            ["error.badIndex"] = "這裡沒有「{0} {1}」。符合的只有 {2} 個。",
            ["error.noVertical"] = "這個方向沒有出路。",
            ["error.notWeapon"] = "這不是武器。",
            ["error.notArmor"] = "這不是防具。",
            ["ok.wield"] = "你裝備了 {0}。",
            ["ok.wear"] = "你穿上了 {0}。"
        };
    }
}
