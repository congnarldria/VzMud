using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Game.Core
{
    /// <summary>Checks that people and creatures named in bilingual world descriptions are present.</summary>
    public static class DescriptionValidator
    {
        internal sealed class Mention
        {
            public string En;
            public string[] Zh;
            public string[] Entities;

            public Mention(string en, string zh, string entities)
            {
                En = en;
                Zh = Split(zh);
                Entities = Split(entities);
            }

            private static string[] Split(string value) =>
                string.IsNullOrEmpty(value) ? new string[0] : value.Split('|');
        }

        internal static readonly Mention[] Mentions =
        {
            new Mention(@"merchants?|vendors?|traders?|shopkeepers?|peddlers?|stallholders?", "商人|商販|攤販|小販|店主|老闆娘", "merchant|vendor|trader|shopkeeper"),
            new Mention(@"adventurers?|adventuress(?:es)?", "冒險者|冒險家", "adventurer|explorers"),
            new Mention(@"keepers?|barkeeps?|barkeepers?|bartenders?|innkeepers?|barm[ae]n|barmaids?", "老闆|酒保|掌櫃|酒吧主人", "barkeep|keeper|bartender|innkeeper"),
            new Mention(@"scouts?|patrons?|customers?|drinkers?", "斥候|酒客|顧客|客人", "scout|patron|patrons|customer"),
            new Mention(@"spectators?|onlookers?|crowds?", "觀眾(?!席)|圍觀者|人群", "spectator|spectators|crowd|onlooker"),
            new Mention(@"duelists?|gladiators?|fighters?", "決鬥者|角鬥士", "duelist|fighter|gladiator"),
            new Mention(@"trainers?|guildmasters?", "導師|訓練師|教官|戰士長", "trainer"),
            new Mention(@"archmages?|mages?|wizards?|sorcerers?", "大法師|法師|魔法師", "archmage|mage|wizard"),
            new Mention(@"rogue masters?|thieves|thief", "盜賊大師|盜賊導師|小偷", "roguemaster|rogue"),
            new Mention(@"clerics?|priests?|priestess(?:es)?|high ?priests?", "牧師|祭司|神官", "highpriest|priest|cleric"),
            new Mention(@"ranger masters?|rangers?", "遊俠大師|遊俠導師", "rangermaster|ranger"),
            new Mention(@"bard masters?|bards?|minstrels?", "吟遊詩人", "bardmaster|bard"),
            new Mention(@"warriors?", "戰士(?![長大廳訓])", "guildmaster|warrior|fighter|duelist"),
            new Mention(@"travel(?:l)?ers?|storytellers?|pilgrims?|wanderers?", "旅人|旅行者|說書人|朝聖者", "traveler|traveller|storyteller|adventurer"),
            new Mention(@"guards?|sentries|sentry|soldiers?|knights?|watchmen|watchman|patrols?", "守衛|衛兵|士兵|騎士|哨兵|巡邏隊", "guard|soldier|knight|sentry|patrol"),
            new Mention(@"blacksmiths?|smiths?", "鐵匠(?!鋪)", "blacksmith|smith"),
            new Mention(@"pigeons?|doves?|birds?", "白鴿|鴿子|雀鳥|飛鳥", "pigeon|pigeons|bird|birds"),
            new Mention(@"goblins?", "哥布林", "goblin"),
            new Mention(@"slimes?", "史萊姆", "slime"),
            new Mention(@"skeletons?", "骷髏", "skeleton"),
            new Mention(@"explorers?|miners?|monks?|witches|witch|villagers?|townspeople|townsperson|peasants?|children|child|men|man|women|woman|people|someone|somebody|strangers?|hunters?|hunters|captives?|prisoners?|survivors?|mercenar(?:y|ies)|assassins?|beggars?|elders?|sailors?|farmers?|cooks?|chefs?|servants?|nomads?|bandits?|cultists?|ghosts?|spectres?|specters?|wraiths?|zombies?|spirits?|demons?|dragons?|wolves|wolf|rats?|bats?|spiders?|cats?|dogs?|horses?|crows?|ravens?|creatures?|monsters?|beasts?|animals?|he|she|they",
                "探險者|探險家|前人|村民|鎮民|居民|有人|某人|陌生人|守夜人|獵人|囚犯|孩子|小孩|孩童|老人|老者|男[人子]|女[人子]|婦女|人們|人們|傭兵|乞丐|工匠|幽靈|鬼魂|惡魔|巨龍|野狼|老鼠|蝙蝠|蜘蛛|烏鴉|馬匹|怪物|野獸|動物|身影", "")
        };

        private static string Clean(string text, string location)
        {
            var s = text ?? "";
            // Proper names of places and instructions to the player do not describe another entity.
            s = Regex.Replace(s, @"\b(Warriors' Hall|Mage Tower|Ranger Lodge|Narrow Rogue Crawlspace|Bard Stage)\b", "", RegexOptions.IgnoreCase);
            s = s.Replace("旅人酒館", "");
            return s;
        }

        internal static IEnumerable<Mention> WebNpcMentions()
        {
            return Mentions.Where(m => m.Entities.Length > 0);
        }

        internal static IEnumerable<Mention> Find(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) yield break;
            var s = Clean(text!, "");
            foreach (var m in Mentions)
            {
                var english = Regex.IsMatch(s, @"(?<![A-Za-z])(?:" + m.En + @")(?![A-Za-z])", RegexOptions.IgnoreCase);
                var chinese = m.Zh.Any(z => Regex.IsMatch(s, z));
                if (english || chinese) yield return m;
            }
        }

        internal static bool Matches(Mention mention, IEnumerable<NpcTemplate> present)
        {
            foreach (var t in present)
            {
                if (mention.Entities.Length == 0) return true;
                foreach (var e in mention.Entities)
                {
                    if (string.Equals(t.Id, e, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(t.Name, e, StringComparison.OrdinalIgnoreCase) ||
                        (t.Aliases != null && t.Aliases.Any(a => string.Equals(a, e, StringComparison.OrdinalIgnoreCase))))
                        return true;
                }
            }

            return false;
        }

        public static bool Coordinates(string mapId, string? room, int? x, int? y, out int rx, out int ry)
        {
            rx = x ?? 0;
            ry = y ?? 0;
            switch ((room ?? "").ToLowerInvariant())
            {
                case "square": rx = 1; ry = 3; return true;
                case "tavern": rx = 1; ry = 1; return true;
                case "gate": rx = 5; ry = 3; return true;
                case "arena":
                    if (string.Equals(mapId, MapIds.Arena, StringComparison.OrdinalIgnoreCase)) { rx = x ?? 2; ry = y ?? 2; }
                    else { rx = 2; ry = 2; }
                    return true;
                case "hall": rx = 3; ry = 3; return true;
                case "tower": rx = 5; ry = 4; return true;
                case "alley": rx = 1; ry = 4; return true;
                case "temple": rx = 3; ry = 1; return true;
                case "lodge": rx = 3; ry = 4; return true;
                case "stage": rx = 5; ry = 1; return true;
            }

            return x.HasValue && y.HasValue;
        }

        public static List<string> Validate(ContentPack pack, bool includeLocalizedFallbacks = true)
        {
            var errors = new List<string>();

            var grid = pack.TownGrid ?? TownGridData.CreateDefault();
            List<NpcTemplate> At(string map, int x, int y) =>
                pack.Placements
                    .Where(p => string.Equals(p.MapId, map, StringComparison.OrdinalIgnoreCase) && p.X == x && p.Y == y)
                    .Select(p => pack.FindTemplate(p.TemplateId))
                    .Where(t => t != null)
                    .Select(t => t!)
                    .ToList();

            List<NpcTemplate> ForTownKey(string key, string fallbackMap, int? fx, int? fy)
            {
                if (!string.IsNullOrWhiteSpace(key) && grid.Landmarks.TryGetValue(key, out var lm))
                {
                    var isInterior = grid.FindInteriorByMapId(lm.MapId) != null;
                    return pack.Placements
                        .Where(p => string.Equals(p.MapId, lm.MapId, StringComparison.OrdinalIgnoreCase) &&
                                    (isInterior || (p.X == lm.X && p.Y == lm.Y)))
                        .Select(p => pack.FindTemplate(p.TemplateId))
                        .Where(t => t != null)
                        .Select(t => t!)
                        .ToList();
                }
                if (Coordinates(fallbackMap, key, fx, fy, out var rx, out var ry)) return At(fallbackMap, rx, ry);
                return new List<NpcTemplate>();
            }

            void Check(string where, string? en, string? zh, IEnumerable<NpcTemplate> present)
            {
                var list = present.ToList();
                foreach (var text in new[] { Tuple.Create("en", en), Tuple.Create("zh-TW", zh) })
                {
                    foreach (var m in Find(text.Item2))
                    {
                        if (!Matches(m, list))
                        {
                            var expected = m.Entities.Length == 0 ? "a person or creature" : string.Join("/", m.Entities);
                            errors.Add(where + " [" + text.Item1 + "]: missing " + expected + " (" + m.En + ") in: " + text.Item2);
                        }
                    }
                }
            }

            foreach (var room in pack.Rooms)
            {
                // The arena room describes the separate arena map, where the player actually arrives.
                var map = string.Equals(room.Room, "arena", StringComparison.OrdinalIgnoreCase) ? MapIds.Arena : room.MapId;
                var present = !string.IsNullOrWhiteSpace(room.Room)
                    ? ForTownKey(room.Room!, map, room.X, room.Y)
                    : (Coordinates(map, room.Room, room.X, room.Y, out var x, out var y)
                        ? (string.Equals(map, MapIds.Arena, StringComparison.OrdinalIgnoreCase)
                            ? ForTownKey("arena", map, room.X, room.Y)
                            : At(map, x, y))
                        : new List<NpcTemplate>());
                Check("room " + room.MapId + ":" + (room.Room ?? (room.X + "," + room.Y)), room.Description, room.ZhDescription, present);
            }

            if (includeLocalizedFallbacks)
            {
                foreach (var key in new[] { "square", "tavern", "gate", "arena", "hall", "tower", "alley", "temple", "lodge", "stage" })
                {
                    var map = key == "arena" ? MapIds.Arena : MapIds.Town;
                    Check("fallback town." + key, Loc.T("en", "town." + key + ".desc"), Loc.T("zh-TW", "town." + key + ".desc"), ForTownKey(key, map, null, null));
                }

                foreach (var key in new[] { "wall", "start", "exit", "chest", "floor1", "floor2", "floor3", "cleared" })
                {
                    Check("fallback tile." + key, Loc.T("en", "tile." + key), Loc.T("zh-TW", "tile." + key), new NpcTemplate[0]);
                }
            }

            var world = pack.World;
            if (world == null) return errors;

            if (world.Ambient != null)
            {
                foreach (var pair in world.Ambient)
                {
                    if (pair.Value == null) continue;
                    var keys = new List<string>();
                    var key = pair.Key.ToLowerInvariant();
                    if (key == "arena") keys.Add("arena");
                    else if (key == "town") keys.AddRange(new[] { "square", "tavern", "gate", "hall", "tower", "alley", "temple", "lodge", "stage" });
                    else if (key.StartsWith("town:", StringComparison.Ordinal))
                    {
                        var room = key.Substring(5);
                        if (grid.Landmarks.ContainsKey(room)) keys.Add(room);
                        else errors.Add("ambient " + key + ": unknown room");
                    }

                    for (var i = 0; i < pair.Value.Count; i++)
                    {
                        var line = pair.Value[i];
                        if (keys.Count == 0)
                            Check("ambient " + key + "[" + i + "]", line.En, line.Zh, new NpcTemplate[0]);
                        foreach (var k in keys)
                            Check("ambient " + key + "[" + i + "] at " + k, line.En, line.Zh, ForTownKey(k, k == "arena" ? MapIds.Arena : MapIds.Town, null, null));
                    }
                }
            }

            if (world.DungeonTileDescriptions != null)
            {
                foreach (var pair in world.DungeonTileDescriptions)
                {
                    if (pair.Value == null) continue;
                    for (var i = 0; i < pair.Value.Count; i++)
                    {
                        // Shared dungeon descriptions can appear on any tile of their kind.
                        var line = pair.Value[i];
                        Check("dungeon " + pair.Key + "[" + i + "]", line.En, line.Zh, new NpcTemplate[0]);
                    }
                }
            }

            if (world.WallDescriptions != null)
                for (var i = 0; i < world.WallDescriptions.Count; i++)
                    Check("wall[" + i + "]", world.WallDescriptions[i].En, world.WallDescriptions[i].Zh, new NpcTemplate[0]);

            if (world.WallFeatures != null)
                for (var i = 0; i < world.WallFeatures.Count; i++)
                    Check("wall feature[" + i + "]", world.WallFeatures[i].En, world.WallFeatures[i].Zh, new NpcTemplate[0]);

            if (world.SecretPassages != null)
                foreach (var p in world.SecretPassages)
                    Check("secret passage " + p.MapId + " " + p.X + "," + p.Y, p.En, p.Zh, At(p.MapId, p.X, p.Y));

            return errors;
        }
    }

    public sealed partial class GameWorld
    {
        private bool AmbientCreaturesPresent(PlayerState player, BilingualText line)
        {
            var templates = NpcsHere(player).Select(n => Content.FindTemplate(n.TemplateId))
                .Where(t => t != null).Select(t => t!).ToList();
            var monsters = player.Character.Area == AreaKind.Dungeon
                ? Map[player.Character.X, player.Character.Y].Monsters
                : TownMonsters(player.Character.TownRoom);
            templates.AddRange(monsters.Select(n => Content.FindTemplate(n.TemplateId)).Where(t => t != null).Select(t => t!));
            return DescriptionValidator.Find(line.En).Concat(DescriptionValidator.Find(line.Zh))
                .All(m => DescriptionValidator.Matches(m, templates));
        }
    }
}
