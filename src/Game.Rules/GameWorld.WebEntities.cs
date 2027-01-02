using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Game.Core
{
    public sealed partial class GameWorld : IWebEntityWorld
    {
        private sealed class WebRefHolder
        {
            public string Value = "";
        }

        private sealed class WebNode
        {
            public WebEntity View = new WebEntity();
            public object? Source;
            public BattleUnit? Unit;
            public Chest? Chest;
            public Corpse? Corpse;
            public string Id = "";
            public string Where = "";
            public int Index = 1;
            public List<string> Names = new List<string>();
            public List<string> Labels = new List<string>();
            public bool Historical;
        }

        private readonly ConditionalWeakTable<object, WebRefHolder> _webRefs = new ConditionalWeakTable<object, WebRefHolder>();
        private readonly string _webRefPrefix = Guid.NewGuid().ToString("N").Substring(0, 6);
        private long _webRefSeq;
        private readonly Dictionary<string, List<WebNode>> _webHistory = new Dictionary<string, List<WebNode>>(StringComparer.OrdinalIgnoreCase);

        private string WebRef(object source)
        {
            return _webRefs.GetValue(source, _ => new WebRefHolder { Value = _webRefPrefix + "-" + (++_webRefSeq) }).Value;
        }

        private static string CleanWeb(string? s) => ColorMarkup.Strip(s ?? "").Trim();

        private static void AddWebName(List<string> list, string? value)
        {
            var s = CleanWeb(value);
            if (s.Length > 0 && !list.Contains(s, StringComparer.OrdinalIgnoreCase)) list.Add(s);
        }

        private WebNode NewWebNode(object source, string type, string id, string name, string state, string where)
        {
            return new WebNode
            {
                Source = source,
                Id = id ?? "",
                Where = where,
                View = new WebEntity { Ref = WebRef(source), Type = type, Name = CleanWeb(name), State = state }
            };
        }

        private static string WebTarget<T>(IList<T> list, T? value, string id, Func<T, IEnumerable<string>> ids) where T : class
        {
            if (value == null) return id;
            var matches = TargetResolver.Collect(list, ids, id);
            var index = -1;
            for (var i = 0; i < matches.Count; i++)
            {
                if (ReferenceEquals(matches[i], value)) { index = i; break; }
            }
            if (index < 0) return id;
            return matches.Count > 1 && index > 0 ? (index + 1) + "." + id : id;
        }

        private static WebEntityAction WA(string id, string en, string zh, string command, string target = "")
        {
            return new WebEntityAction { Id = id, En = en, Zh = zh, Command = command, Target = target };
        }

        private static void AddWA(WebNode n, string id, string en, string zh, string verb, string target, string suffix = "")
        {
            n.View.Actions.Add(WA(id, en, zh, (verb + " " + target + suffix).Trim(), target));
        }

        private void AddFeedAction(PlayerState p, WebNode n, MonsterSpawn m)
        {
            var list = FeedableNpcs(p);
            if (!list.Contains(m)) return;
            var npcArg = WebTarget(list, m, EntityLabel.CreatureId(m), TargetResolver.MonsterIds);
            var foods = p.Character.Inventory.Where(i => FeedFood(i) != null).ToList();
            if (foods.Count == 0)
            {
                n.View.Actions.Add(WA("feed", "Feed", "請吃", "feed " + npcArg, npcArg));
                return;
            }
            var feed = WA("feed", "Feed…", "請吃…", "", npcArg);
            foreach (var item in foods)
            {
                var food = FeedFood(item)!;
                var itemArg = WebTarget(p.Character.Inventory, item, EntityLabel.ItemId(item), FeedItemIds);
                feed.Choices.Add(WA("feed:" + WebRef(item),
                    EntityLabel.Format(EntityLabel.BaseName(food.En, EntityLabel.ItemId(item), food.En), EntityLabel.ItemId(item), 1, 1),
                    EntityLabel.Format(EntityLabel.BaseName(food.Zh, EntityLabel.ItemId(item), food.En), EntityLabel.ItemId(item), 1, 1),
                    "feed " + npcArg + " " + itemArg, npcArg));
            }
            n.View.Actions.Add(feed);
        }

        private string WebLocation(PlayerState p)
        {
            var c = p.Character;
            return c.Area == AreaKind.Town
                ? "town:" + c.TownRoom
                : CurrentMapId(p) + ":" + c.X + ":" + c.Y;
        }

        public List<WebEntity> BuildWebEntities(string name)
        {
            lock (_state.Sync)
            {
                var p = Find(name);
                if (p == null) return new List<WebEntity>();
                var nodes = CollectWebNodes(p, true);
                RememberWebNodes(p, nodes);
                return nodes.Select(n => n.View).ToList();
            }
        }

        public void AttachWebEntities(string name, PlayContext play)
        {
            lock (_state.Sync)
            {
                var p = Find(name);
                if (p == null) return;
                var nodes = CollectWebNodes(p, true);
                RememberWebNodes(p, nodes);
                play.ContextEntities = nodes.Select(n => n.View).ToList();
                play.FirstPerson = BuildFirstPersonView(p, play.ContextEntities);
                var used = new HashSet<string>();
                foreach (var ent in play.Entities)
                {
                    var match = nodes.FirstOrDefault(n => !used.Contains(n.View.Ref) &&
                        !string.IsNullOrEmpty(ent.Ref) && n.View.Ref == ent.Ref);
                    if (match == null) match = nodes.FirstOrDefault(n => !used.Contains(n.View.Ref) &&
                        n.View.Type == ent.Kind &&
                        string.Equals(n.Id, ent.Id, StringComparison.OrdinalIgnoreCase) &&
                        n.Where == "room");
                    if (match == null) continue;
                    ent.Ref = match.View.Ref;
                    used.Add(ent.Ref);
                }
                AttachPanelDescription(p, play, nodes);
            }
        }

        private void RememberWebNodes(PlayerState p, List<WebNode> nodes)
        {
            if (!_webHistory.TryGetValue(p.Name, out var history))
            {
                history = new List<WebNode>();
                _webHistory[p.Name] = history;
            }
            var current = new HashSet<string>(nodes.Select(n => n.View.Ref));
            var previous = history.Where(n => !current.Contains(n.View.Ref)).ToList();
            // Keep lightweight snapshots only; historical entries never grant actions.
            var next = new List<WebNode>();
            foreach (var n in nodes)
            {
                if (n.View.Type == "exit" || n.View.Type == "wall" || n.View.Type == "door") continue;
                next.Add(n);
            }
            foreach (var n in previous)
            {
                if (!n.Historical)
                {
                    next.Add(new WebNode
                    {
                        Id = n.Id, Where = n.Where, Index = n.Index, Names = n.Names, Labels = n.Labels,
                        Historical = true,
                        View = new WebEntity { Ref = n.View.Ref, Type = n.View.Type, Name = n.View.Name }
                    });
                }
                else next.Add(n);
                if (next.Count >= nodes.Count + 100) break;
            }
            _webHistory[p.Name] = next;
        }

        private List<WebNode> CollectWebNodes(PlayerState p, bool actions)
        {
            var c = p.Character;
            var lang = Lang(p);
            var zh = Loc.IsChinese(lang);
            Func<string, string, string> L = (en, cn) => zh ? cn : en;
            var nodes = new List<WebNode>();
            var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
            BattleState? battle = null;
            if (p.BattleId != null) _state.Battles.TryGetValue(p.BattleId, out battle);
            if (battle != null && battle.Phase == BattlePhase.Ended) battle = null;
            var selfUnit = battle?.FindUnit(p.Name);
            var foes = battle != null && selfUnit != null ? BattleEngine.LivingFoes(battle, selfUnit) : new List<BattleUnit>();
            var assigned = new HashSet<BattleUnit>();
            var people = OnlinePlayers().Where(o => !ReferenceEquals(o, p) && SamePlace(o, p)).ToList();

            void Add(WebNode n)
            {
                if (n.Source != null && !seen.Add(n.Source)) return;
                nodes.Add(n);
            }

            void AddPlayer(PlayerState other, string where)
            {
                var local = where == "room";
                var state = local ? L("Player · here", "玩家・在這裡") : L("Player · online elsewhere", "玩家・在其他地方");
                if (other.IsAfk) state += " · AFK";
                if (!string.IsNullOrEmpty(other.PartyId) && other.PartyId == p.PartyId) state += L(" · party member", "・隊友");
                var n = NewWebNode(other, "player", other.Name, other.Name, state, where);
                AddWebName(n.Names, other.Name);
                n.View.Target = other.Name;
                if (actions)
                {
                    if (local)
                    {
                        var lookPeople = OnlinePlayers().Where(o => SamePlace(o, p)).ToList();
                        AddWA(n, "look", "Look", "查看", "look", WebTarget(lookPeople, other, other.Name, TargetResolver.PlayerIds));
                    }
                    n.View.Actions.Add(WA("profile", "Profile", "個人檔案", "profile " + other.Name));
                    var online = OnlinePlayers();
                    var tt = WebTarget(online, other, other.Name, TargetResolver.PlayerIds);
                    var tell = WA("tell", "Tell…", "密語…", "tell " + tt, tt);
                    tell.Input = "text";
                    n.View.Actions.Add(tell);
                    if (local && string.IsNullOrEmpty(other.PartyId))
                    {
                        AddWA(n, "invite", "Invite", "邀請", "party invite", tt);
                    }
                    if (local)
                    {
                        var give = WA("give", "Trade / give…", "交易／給予…", "");
                        var giveTarget = WebTarget(online, other, other.Name, TargetResolver.PlayerIds);
                        foreach (var item in c.Inventory)
                        {
                            if (ReferenceEquals(item, c.Weapon) || ReferenceEquals(item, c.Armor)) continue;
                            var it = WebTarget(c.Inventory, item, EntityLabel.ItemId(item), TargetResolver.ItemIds);
                            var labelEn = ItemText(item, "en");
                            var labelZh = ItemText(item, "zh-TW");
                            give.Choices.Add(new WebEntityAction
                            {
                                Id = "give:" + WebRef(item),
                                En = CleanWeb(labelEn), Zh = CleanWeb(labelZh),
                                Command = "give " + it + " to " + giveTarget,
                                Target = ""
                            });
                        }
                        if (c.Gold > 0)
                        {
                            var gold = WA("gold", "Give gold…", "給予金幣…", "give {input} to " + giveTarget, giveTarget);
                            gold.Input = "gold";
                            give.Choices.Add(gold);
                        }
                        if (give.Choices.Count > 0) n.View.Actions.Add(give);
                    }
                }
                Add(n);
            }

            foreach (var other in people) AddPlayer(other, "room");

            var monsters = c.Area == AreaKind.Dungeon ? Map[c.X, c.Y].Monsters : TownMonsters(c.TownRoom);
            var npcs = NpcsHere(p).ToList();
            if (c.Area == AreaKind.Dungeon)
            {
                foreach (var npc in Map[c.X, c.Y].Npcs)
                    if (!npcs.Contains(npc)) npcs.Add(npc);
            }

            var creatures = new List<KeyValuePair<MonsterSpawn, string>>();
            foreach (var m in monsters) creatures.Add(new KeyValuePair<MonsterSpawn, string>(m, "monster"));
            foreach (var m in npcs) creatures.Add(new KeyValuePair<MonsterSpawn, string>(m, "npc"));

            var unitByCreature = new Dictionary<MonsterSpawn, BattleUnit>(ReferenceEqualityComparer.Instance);
            foreach (var pair in creatures)
            {
                var m = pair.Key;
                if (string.IsNullOrEmpty(m.PlacementId) || battle == null) continue;
                var u = battle.Units.FirstOrDefault(x => x.IsMonster && x.Alive && !assigned.Contains(x) &&
                    x.PlacementId == m.PlacementId && string.Equals(x.TemplateId, m.TemplateId, StringComparison.OrdinalIgnoreCase));
                if (u != null) { unitByCreature[m] = u; assigned.Add(u); }
            }
            foreach (var pair in creatures)
            {
                var m = pair.Key;
                if (unitByCreature.ContainsKey(m) || battle == null) continue;
                var u = battle.Units.FirstOrDefault(x => x.IsMonster && x.Alive && !assigned.Contains(x) &&
                    string.IsNullOrEmpty(x.PlacementId) && string.IsNullOrEmpty(m.PlacementId) &&
                    string.Equals(x.TemplateId, m.TemplateId, StringComparison.OrdinalIgnoreCase));
                if (u != null) { unitByCreature[m] = u; assigned.Add(u); }
            }

            var tavern = AtShop(p);
            var shopNpc = npcs.Where(n => n.TemplateId == "barkeep" || n.TemplateId == "merchant").ToList();
            if (tavern && shopNpc.Count == 0) shopNpc = npcs.ToList();

            foreach (var pair in creatures)
            {
                var m = pair.Key;
                var kind = pair.Value;
                unitByCreature.TryGetValue(m, out var unit);
                var id = EntityLabel.CreatureId(m);
                var en = CleanWeb(EffectText.EnglishCreatureName(m));
                var cn = CleanWeb(EffectText.ChineseCreatureName(m));
                var display = zh ? cn : en;
                var hp = unit != null ? unit.Hp : m.Hp;
                var maxHp = unit != null ? unit.MaxHp : m.MaxHp;
                var concealed = kind == "npc" || (unit != null && unit.ConcealedNpc);
                var template = Content.FindTemplate(m.TemplateId);
                if (kind == "monster" && template != null && string.Equals(template.Kind, "npc", StringComparison.OrdinalIgnoreCase)) concealed = true;
                var state = kind == "npc" ? L("NPC", "NPC") : L("Creature", "生物");
                if (!concealed) state += " · HP " + hp + "/" + maxHp;
                if (unit != null) state += L(" · in combat", "・戰鬥中");
                var statuses = CleanWeb(EffectText.TagsForCreatureStatuses(m.Statuses, lang));
                if (kind == "npc" && m.Statuses != null)
                {
                    foreach (var fed in m.Statuses.Where(x => x != null && EffectRuntime.IsEarnedNpcFood(x)))
                    {
                        var fedFood = EffectCatalog.Foods.Find(fed.Id);
                        var fedName = fedFood == null ? fed.Id.Substring(5) : (zh ? fedFood.Zh : fedFood.En);
                        var fedTag = "(" + fedName + ")";
                        var at = statuses.IndexOf(fedTag, StringComparison.Ordinal);
                        if (at >= 0)
                            statuses = statuses.Substring(0, at) + "(" + fedName + " — " +
                                EffectText.FormatRemainingTimeQualitative(fed.ExpiresAtMs - _state.Clock.NowMs, lang) + ")" +
                                statuses.Substring(at + fedTag.Length);
                    }
                }
                if (statuses.Length > 0) state += " · " + statuses;
                var n = NewWebNode(m, kind, id, display, state, "room");
                n.Unit = unit;
                foreach (var s in new[] { en, cn, m.Name, m.ZhName, template?.Name, template?.Zh, Loc.MonsterName("en", id), Loc.MonsterName("zh-TW", id) })
                {
                    if (s != null && !s.StartsWith("monster.", StringComparison.Ordinal)) AddWebName(n.Names, s);
                }
                AddWebName(n.Names, cn + " (" + en + ")");
                n.Labels.Add(CleanWeb(EntityLabel.Creature(m, "en", 1, 1)));
                n.Labels.Add(CleanWeb(EntityLabel.Creature(m, "zh-TW", 1, 1)));
                n.View.Target = WebTarget(kind == "npc" ? npcs : monsters, m, id, TargetResolver.MonsterIds);
                if (actions && hp > 0)
                {
                    var t = n.View.Target;
                    var bt = unit != null ? WebTarget(foes, unit, id, TargetResolver.UnitIds) : t;
                    AddWA(n, "look", "Look", "查看", "look", unit != null ? bt : t);
                    if (kind == "npc")
                    {
                        if (template != null && ((template.Talk != null && template.Talk.Count > 0) || !string.IsNullOrWhiteSpace(template.ClassId)))
                        {
                            var talkList = NpcsHere(p).Where(x =>
                            {
                                var xt = Content.FindTemplate(x.TemplateId);
                                return xt != null && (template.Talk != null && template.Talk.Count > 0
                                    ? xt.Talk != null && xt.Talk.Count > 0
                                    : !string.IsNullOrWhiteSpace(xt.ClassId));
                            }).ToList();
                            AddWA(n, "talk", "Talk", "交談", "talk", WebTarget(talkList, m, id, TargetResolver.MonsterIds));
                        }
                        else if (NpcsHere(p).Contains(m))
                        {
                            AddWA(n, "talk", "Talk", "交談", "talk", WebTarget(NpcsHere(p), m, id, TargetResolver.MonsterIds));
                        }
                        AddFeedAction(p, n, m);
                        if (tavern && shopNpc.Contains(m))
                        {
                            n.View.Actions.Add(WA("list", "List goods", "查看商品", "list"));
                            var buy = WA("buy", "Buy…", "購買…", "");
                            var goods = GetShopOffers(p).Select(o => o.Item).ToList();
                            foreach (var offer in GetShopOffers(p))
                            {
                                if (c.Gold < offer.Price) continue;
                                var ot = WebTarget(goods, offer.Item, EntityLabel.ItemId(offer.Item), TargetResolver.ItemIds);
                                buy.Choices.Add(WA("buy:" + offer.Id,
                                    CleanWeb(ItemText(offer.Item, "en")) + " · " + offer.Price + " gold",
                                    CleanWeb(ItemText(offer.Item, "zh-TW")) + "・" + offer.Price + " 金幣",
                                    "buy " + ot));
                            }
                            if (buy.Choices.Count > 0) n.View.Actions.Add(buy);
                            if (battle == null)
                            {
                                var sell = WA("sell", "Sell…", "出售…", "");
                                foreach (var item in c.Inventory)
                                {
                                    if (ReferenceEquals(item, c.Weapon) || ReferenceEquals(item, c.Armor)) continue;
                                    sell.Choices.Add(SaleAction(item, "sell:" + WebRef(item)));
                                }
                                if (sell.Choices.Count > 0) n.View.Actions.Add(sell);
                            }
                        }

                        var cls = _state.Content.Classes?.Classes.FirstOrDefault(x => x.Id == c.ClassId);
                        var catalog = _state.Content.ClassSkills ?? ClassSkillCatalog.CreateDefault();
                        var train = WA("train", "Train…", "訓練…", "");
                        if (cls != null)
                        {
                            foreach (var slot in cls.LearnableSkills)
                            {
                                var def = catalog.Find(slot.SkillId);
                                if (def == null) continue;
                                var isTrainer = string.Equals(slot.TrainerId, m.TemplateId, StringComparison.OrdinalIgnoreCase) ||
                                    (template != null && !string.IsNullOrWhiteSpace(template.ClassId) &&
                                     string.Equals(template.ClassId, cls.Id, StringComparison.OrdinalIgnoreCase));
                                if (!isTrainer || c.Level < slot.UnlockLevel) continue;
                                c.SkillLevels.TryGetValue(slot.SkillId, out var current);
                                if (current >= slot.MaxLevel) continue;
                                train.Choices.Add(WA("train:" + slot.SkillId,
                                    def.En + " (" + slot.SkillId + ")",
                                    def.Zh + " (" + slot.SkillId + ")",
                                    "train " + slot.SkillId));
                            }
                        }
                        if (train.Choices.Count > 0) n.View.Actions.Add(train);
                        if (template != null && !string.IsNullOrWhiteSpace(template.ClassId) && !c.PermanentClass)
                        {
                            AddWA(n, "join", "Join class", "加入職業", "join", t);
                        }
                        if (!c.PermanentClass && _state.Content.Classes != null)
                        {
                            foreach (var ac in _state.Content.Classes.Classes.Where(x => x.IsNpcClass &&
                                string.Equals(x.TrainerId, m.TemplateId, StringComparison.OrdinalIgnoreCase)))
                            {
                                n.View.Actions.Add(WA("apprentice:" + ac.Id, "Apprentice", "拜師", "apprentice " + ac.Id));
                            }
                        }
                    }

                    if (battle != null)
                    {
                        if (unit != null && foes.Contains(unit))
                            AddWA(n, "kill", "Kill", "攻擊", "kill", bt);
                    }
                    else if (kind == "monster" || IsProvokableNpc(m))
                    {
                        var killTarget = t;
                        if (kind == "npc")
                            killTarget = WebTarget(NpcsHere(p).Where(IsProvokableNpc).ToList(), m, id, TargetResolver.MonsterIds);
                        AddWA(n, "kill", "Kill", "攻擊", "kill", killTarget);
                    }

                    if (kind == "monster" || (kind == "npc" && unit != null))
                    {
                        var cast = WA("cast", "Cast…", "施法…", "");
                        if (unit != null && foes.Contains(unit))
                        {
                            foreach (var spell in EffectCatalog.Enchantments.Spells)
                            {
                                if (spell.TargetSelf || c.Mana < spell.ManaCost) continue;
                                cast.Choices.Add(WA("cast:" + spell.Id,
                                    spell.En + " (" + spell.ManaCost + " MP)",
                                    spell.Zh + "（" + spell.ManaCost + " MP）",
                                    "cast " + spell.Id + " " + bt, bt));
                            }
                        }
                        if (cast.Choices.Count > 0) n.View.Actions.Add(cast);
                    }
                    if (kind == "monster")
                    {
                        AddWA(n, "consider", "Consider", "評估", "consider", t);
                        var track = "2"; // replaced below
                        track = id;
                        AddWA(n, "track", "Track", "追蹤", "track", t);
                    }
                }
                if (n.View.Name.Length == 0) n.View.Name = id;
                Add(n);
            }

            // Arena or other battle opponents not represented by room creatures.
            if (battle != null)
            {
                foreach (var u in battle.Units)
                {
                    if (!u.Alive || !u.IsMonster || assigned.Contains(u)) continue;
                    var id = string.IsNullOrEmpty(u.TemplateId) ? "monster" : u.TemplateId;
                    var en = CleanWeb(Loc.MonsterName("en", id));
                    var cn = CleanWeb(Loc.MonsterName("zh-TW", id));
                    var n = NewWebNode(u, u.ConcealedNpc ? "npc" : "monster", id, zh ? cn : en,
                        u.ConcealedNpc ? "NPC" : L("Creature", "生物") + " · HP " + u.Hp + "/" + u.MaxHp, "room");
                    n.Unit = u;
                    AddWebName(n.Names, en); AddWebName(n.Names, cn); AddWebName(n.Names, u.DisplayName);
                    var bt = WebTarget(foes, u, id, TargetResolver.UnitIds);
                    n.View.Target = bt;
                    if (actions)
                    {
                        var all = battle.Units.Where(x => x.Alive).ToList();
                        AddWA(n, "look", "Look", "查看", "look", WebTarget(all, u, id, TargetResolver.UnitIds));
                        if (foes.Contains(u)) AddWA(n, "kill", "Kill", "攻擊", "kill", bt);
                    }
                    Add(n);
                }
            }

            var chests = ChestsHere(p);
            foreach (var chest in chests)
            {
                var id = EntityLabel.ChestId(chest);
                var locked = !chest.Opened && EffectRuntime.IsLocked(chest);
                var state = chest.Opened
                    ? (chest.IsEmpty ? L("Chest · open, empty", "寶箱・已打開，空的") : L("Chest · open", "寶箱・已打開"))
                    : locked ? L("Chest · locked", "寶箱・上鎖") : L("Chest · closed", "寶箱・關閉");
                var en = CleanWeb(EffectText.EnglishChestName(chest));
                var cn = CleanWeb(EffectText.ChineseChestName(chest));
                var n = NewWebNode(chest, "chest", id, zh ? cn : en, state, "room");
                n.Chest = chest;
                AddWebName(n.Names, en); AddWebName(n.Names, cn); AddWebName(n.Names, cn + " (" + en + ")");
                var t = WebTarget(chests, chest, id, TargetResolver.ChestIds);
                n.View.Target = t;
                if (actions)
                {
                    AddWA(n, "look", "Look", "查看", "look", t);
                    if (!chest.Opened && !locked) AddWA(n, "open", "Open", "打開", "open", t);
                    if (locked) AddWA(n, "unlock", "Unlock", "開鎖", "unlock", t);
                    if (chest.Opened && !chest.IsEmpty) AddWA(n, "getall", "Get all from", "全部拿取", "get all from", t);
                }
                Add(n);
            }

            var corpses = c.Area == AreaKind.Dungeon && Map[c.X, c.Y].Corpses != null
                ? Map[c.X, c.Y].Corpses : new List<Corpse>();
            foreach (var corpse in corpses)
            {
                var id = string.IsNullOrWhiteSpace(corpse.TemplateId) ? "corpse" : corpse.TemplateId;
                var corpseId = id == "corpse" ? "corpse" : id + "-corpse";
                var empty = corpse.Items.Count == 0 && corpse.Gold <= 0;
                var display = zh && !string.IsNullOrWhiteSpace(corpse.TemplateId)
                    ? Loc.MonsterName(lang, corpse.TemplateId) : corpse.Name;
                if (string.IsNullOrWhiteSpace(display)) display = id;
                display += L(" corpse", "的屍體");
                var n = NewWebNode(corpse, "corpse", id, display,
                    empty ? L("Corpse · empty", "屍體・沒有物品") : L("Corpse · has loot", "屍體・有物品"), "room");
                n.Corpse = corpse;
                foreach (var labelLang in new[] { "en", "zh-TW" })
                {
                    var label = CleanWeb(EntityLabel.Corpse(corpse, labelLang, 1, 1));
                    n.Labels.Add(label);
                    var at = label.LastIndexOf("(" + id + ")", StringComparison.OrdinalIgnoreCase);
                    if (at > 0) AddWebName(n.Names, label.Substring(0, at));
                }
                AddWebName(n.Names, display);
                var t = WebTarget(corpses, corpse, corpseId, TargetResolver.CorpseIds);
                n.View.Target = t;
                if (actions)
                {
                    AddWA(n, "look", "Look", "查看", "look", t);
                    AddWA(n, "search", "Search", "搜索", "search", t);
                    if (!empty) AddWA(n, "getall", "Get all from", "全部拿取", "get all from", t);
                }
                Add(n);
            }

            TryGround(p, out var ground, out _);
            foreach (var item in ground) AddWebItem(p, item, "ground", null, null, actions, nodes, seen);
            foreach (var item in c.Inventory)
            {
                var equipped = ReferenceEquals(item, c.Weapon) || ReferenceEquals(item, c.Armor);
                AddWebItem(p, item, equipped ? "equipped" : "bag", null, null, actions, nodes, seen);
            }
            if (c.Weapon != null) AddWebItem(p, c.Weapon, "equipped", null, null, actions, nodes, seen);
            if (c.Armor != null) AddWebItem(p, c.Armor, "equipped", null, null, actions, nodes, seen);
            foreach (var corpse in corpses)
                foreach (var item in corpse.Items)
                    AddWebItem(p, item, "corpse", null, corpse, actions, nodes, seen);
            foreach (var chest in chests.Where(x => x.Opened))
                foreach (var item in chest.Items)
                    AddWebItem(p, item, "chest", chest, null, actions, nodes, seen);

            if (tavern)
            {
                var offers = GetShopOffers(p);
                var goods = offers.Select(o => o.Item).ToList();
                foreach (var offer in offers)
                {
                    var item = offer.Item;
                    var n = AddWebItem(p, item, "shop", null, null, actions, nodes, seen);
                    if (n != null)
                    {
                        n.View.State = L("For sale", "商店商品") + " · " + offer.Price + L(" gold", " 金幣");
                        var t = WebTarget(goods, item, EntityLabel.ItemId(item), TargetResolver.ItemIds);
                        n.View.Target = t;
                        if (actions && c.Gold >= offer.Price)
                            AddWA(n, "buy", "Buy", "購買", "buy", t);
                    }
                }
            }

            foreach (var other in OnlinePlayers().Where(o => !ReferenceEquals(o, p) && !SamePlace(o, p)))
                AddPlayer(other, "remote");

            AddWebSurroundings(p, nodes, actions);

            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var n in nodes)
            {
                var key = n.View.Type + "|" + n.Where + "|" + n.Id;
                counts.TryGetValue(key, out var count);
                n.Index = ++count;
                counts[key] = count;
            }
            return nodes;
        }

        private WebEntityAction SaleAction(Item item, string id)
        {
            var price = SellPrice(item);
            var a = WA(id, "Sell", "出售", "sell #" + item.Id);
            if (id != "sell")
            {
                a.En = CleanWeb(ItemText(item, "en")) + " · " + price + " gold";
                a.Zh = CleanWeb(ItemText(item, "zh-TW")) + "・" + price + " 金幣";
            }
            if (NeedsSaleConfirmation(item))
            {
                a.Confirm = "Sell " + CleanWeb(ItemText(item, "en")) + " for " + price + " gold?";
                a.ConfirmZh = "確定要以 " + price + " 金幣出售 " + CleanWeb(ItemText(item, "zh-TW")) + " 嗎？";
            }
            return a;
        }

        private WebNode? AddWebItem(PlayerState p, Item item, string where, Chest? chest, Corpse? corpse,
            bool actions, List<WebNode> nodes, HashSet<object> seen)
        {
            if (item == null || !seen.Add(item)) return null;
            var c = p.Character;
            var zh = Loc.IsChinese(Lang(p));
            Func<string, string, string> L = (en, cn) => zh ? cn : en;
            var id = EntityLabel.ItemId(item);
            var en = CleanWeb(EffectText.EnglishItemName(item));
            var shortName = CleanWeb(ItemText(item, Lang(p)));
            var suffix = "(" + id + ")";
            var display = shortName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                ? shortName.Substring(0, shortName.Length - suffix.Length).Trim() : (zh ? CleanWeb(EffectText.ChineseItemName(item)) : en);
            string state;
            switch (where)
            {
                case "ground": state = L("Item · on the ground", "物品・在地上"); break;
                case "bag": state = L("Item · in your bag", "物品・在背包中"); break;
                case "equipped": state = L("Item · equipped", "物品・已裝備"); break;
                case "chest": state = L("Item · in a chest", "物品・在寶箱中"); break;
                case "corpse": state = L("Item · on a corpse", "物品・在屍體上"); break;
                default: state = L("Item · for sale", "物品・商店商品"); break;
            }
            var n = NewWebNode(item, "item", id, display, state, where);
            n.Chest = chest; n.Corpse = corpse;
            AddWebName(n.Names, en);
            AddWebName(n.Names, display);
            AddWebName(n.Names, EffectText.ChineseItemName(item));
            AddWebName(n.Names, item.Name);
            AddWebName(n.Names, item.ZhName);
            var chineseText = CleanWeb(ItemText(item, "zh-TW"));
            if (chineseText.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                var chineseName = chineseText.Substring(0, chineseText.Length - suffix.Length).Trim();
                AddWebName(n.Names, chineseName);
                AddWebName(n.Names, chineseName + " (" + en + ")");
            }
            AddWebName(n.Names, EffectText.ChineseItemName(item) + " (" + en + ")");
            var food = EffectCatalog.Foods?.Find(item.ShortId) ?? EffectCatalog.Foods?.Find(item.Name);
            if (food != null) { AddWebName(n.Names, food.En); AddWebName(n.Names, food.Zh); }
            foreach (var l in new[] { "en", "zh-TW" })
            {
                n.Labels.Add(CleanWeb(EntityLabel.Item(item, l, 1, 1)));
                n.Labels.Add(CleanWeb(ItemText(item, l, true)));
                n.Labels.Add(CleanWeb(ItemText(item, l, false)));
            }

            string t;
            if (where == "bag" || where == "equipped")
                t = WebTarget(where == "equipped" ? OwnedItems(p) : c.Inventory, item, id, TargetResolver.ItemIds);
            else if (where == "shop")
                t = id;
            else
                t = WebTarget(CollectLootItems(p), item, id, TargetResolver.ItemIds);
            n.View.Target = t;

            if (actions && where != "shop")
            {
                if (where == "equipped")
                    n.View.Actions.Add(WA("look", "Look", "查看", "look @" ));
                else
                    AddWA(n, "look", "Look", "查看", "look", t);
                // Equipped items may no longer be in the inventory; handled directly below.
                if (where == "equipped")
                {
                    n.View.Actions.RemoveAt(n.View.Actions.Count - 1);
                    n.View.Actions.Add(WA("look", "Look", "查看", "look " + t, t));
                }

                if (where == "ground" || where == "chest" || where == "corpse")
                {
                    if (chest != null)
                    {
                        var ct = nodes.FirstOrDefault(x => ReferenceEquals(x.Source, chest))?.View.Target ?? EntityLabel.ChestId(chest);
                        var inside = WebTarget(chest.Items, item, id, TargetResolver.ItemIds);
                        AddWA(n, "get", "Get", "撿取", "get", inside, " from " + ct);
                    }
                    else if (corpse != null)
                    {
                        var ct = nodes.FirstOrDefault(x => ReferenceEquals(x.Source, corpse))?.View.Target ?? "corpse";
                        var inside = WebTarget(corpse.Items, item, id, TargetResolver.ItemIds);
                        AddWA(n, "get", "Get", "撿取", "get", inside, " from " + ct);
                    }
                    else AddWA(n, "get", "Get", "撿取", "get", t);
                }

                var carried = where == "bag";
                if (carried)
                {
                    if (food != null) AddWA(n, "eat", "Eat", "食用", "eat", WebTarget(OwnedItems(p), item, id, TargetResolver.ItemIds));
                    if (item.Kind == ItemKind.Potion)
                    {
                        var potions = c.Inventory.Where(i => i.Kind == ItemKind.Potion).ToList();
                        AddWA(n, "use", "Use", "使用", "use", WebTarget(potions, item, id, TargetResolver.ItemIds));
                    }
                    if (item.Kind == ItemKind.Weapon) AddWA(n, "equip", "Equip", "裝備", "equip", t);
                    if (item.Kind == ItemKind.Armor) AddWA(n, "equip", "Equip", "裝備", "equip", t);

                    var gears = OwnedItems(p).Where(g => (g.Kind == ItemKind.Weapon || g.Kind == ItemKind.Armor) && !ReferenceEquals(g, item)).ToList();
                    if (string.Equals(item.ShortId, "town-return-scroll", StringComparison.OrdinalIgnoreCase) && p.BattleId == null)
                    {
                        AddWA(n, "read", "Read", "閱讀", "read", "town-return-scroll");
                    }
                    else if ((!string.IsNullOrWhiteSpace(item.ScrollKind) || !string.IsNullOrWhiteSpace(item.GemId)) && gears.Count > 0)
                    {
                        var gem = !string.IsNullOrWhiteSpace(item.GemId);
                        var use = WA(gem ? "socket" : "read", gem ? "Socket into…" : "Read on…", gem ? "鑲嵌到…" : "閱讀用於…", "");
                        foreach (var gear in gears)
                        {
                            var owned = OwnedItems(p);
                            var left = WebTarget(owned, item, id, TargetResolver.ItemIds);
                            var right = WebTarget(owned, gear, EntityLabel.ItemId(gear), TargetResolver.ItemIds);
                            use.Choices.Add(WA("gear:" + WebRef(gear), CleanWeb(ItemText(gear, "en")), CleanWeb(ItemText(gear, "zh-TW")),
                                (gem ? "socket " : "read ") + left + " " + right));
                        }
                        n.View.Actions.Add(use);
                    }
                    if (AtShop(p) && p.BattleId == null) n.View.Actions.Add(SaleAction(item, "sell"));
                    AddWA(n, "drop", "Drop", "丟下", "drop", t);
                }
                else if (where == "equipped")
                {
                    if (ReferenceEquals(c.Weapon, item)) n.View.Actions.Add(WA("unwield", "Unwield", "卸下", "unwield"));
                    else n.View.Actions.Add(WA("remove", "Remove", "脫下", "remove " + id));
                }
                else if (where == "ground")
                {
                    // Taking the item first makes these actions available for floor items too.
                    if (food != null) n.View.Actions.Add(WA("eat", "Get and eat", "撿取並食用", "get " + t, t));
                    if (item.Kind == ItemKind.Potion) n.View.Actions.Add(WA("use", "Get and use", "撿取並使用", "get " + t, t));
                    if (item.Kind == ItemKind.Weapon || item.Kind == ItemKind.Armor)
                        n.View.Actions.Add(WA("equip", "Get and equip", "撿取並裝備", "get " + t, t));
                }
            }
            nodes.Add(n);
            return n;
        }

        private static readonly string[][] WebDirections =
        {
            new[] { "n", "north", "北" },
            new[] { "e", "east", "東", "东" },
            new[] { "s", "south", "南" },
            new[] { "w", "west", "西" },
            new[] { "ne", "northeast", "東北", "东北" },
            new[] { "nw", "northwest", "西北" },
            new[] { "se", "southeast", "東南", "东南" },
            new[] { "sw", "southwest", "西南" },
            new[] { "u", "up", "上" },
            new[] { "d", "down", "下" }
        };

        private static string[]? WebDirection(string dir)
        {
            return WebDirections.FirstOrDefault(d => d.Any(x => string.Equals(x, dir, StringComparison.OrdinalIgnoreCase)));
        }

        private void AddWebSurroundings(PlayerState p, List<WebNode> nodes, bool actions)
        {
            var c = p.Character;
            var zh = Loc.IsChinese(Lang(p));
            Func<string, string, string> L = (en, cn) => zh ? cn : en;
            var location = p.Name + ":" + WebLocation(p);
            var exits = new PlayContext();
            AddExits(exits, p);
            if (c.Area == AreaKind.Town)
            {
                foreach (var part in Regex.Split(CleanWeb(TownExitsLive(p, c.TownRoom)), "[,，、]"))
                {
                    var m = Regex.Match(part.Trim(), @"^([A-Za-z]+|[一-鿿]{1,3})");
                    if (!m.Success) continue;
                    var direction = WebDirection(m.Groups[1].Value);
                    if (direction != null && !exits.Exits.Any(e => WebDirection(e.Dir) == direction))
                        exits.Exits.Add(new PlayExit { Dir = direction[0], Label = direction[0] });
                }
            }
            foreach (var e in exits.Exits)
            {
                var d = WebDirection(e.Dir);
                if (d == null) continue;
                if (nodes.Any(n => n.View.Type == "exit" && n.Id == d[0])) continue;
                var n = new WebNode
                {
                    Id = d[0], Where = "room",
                    View = new WebEntity
                    {
                        Ref = "exit:" + location + ":" + d[0],
                        Type = "exit",
                        Name = zh ? d[2] + "方出口" : char.ToUpperInvariant(d[1][0]) + d[1].Substring(1) + " exit",
                        State = L("Exit", "出口"),
                        Target = d[0]
                    }
                };
                n.Names.AddRange(d);
                if (actions)
                {
                    if (p.BattleId == null) n.View.Actions.Add(WA("go", "Go", "前往", d[0]));
                    if (d[0] == "n" || d[0] == "e" || d[0] == "s" || d[0] == "w")
                        n.View.Actions.Add(WA("look", "Look", "查看", "look " + d[1]));
                }
                nodes.Add(n);
            }

            foreach (var dir in new[] { Direction.North, Direction.East, Direction.South, Direction.West })
            {
                var d = WebDirections[(int)dir];
                Directions.Offset(dir, out var dx, out var dy);
                var nx = c.X + dx;
                var ny = c.Y + dy;
                TileEdge? edge;
                bool wall;
                if (c.Area == AreaKind.Dungeon)
                {
                    edge = Map.Edges.TryGet(c.X, c.Y, dir);
                    wall = !Map.Walkable(nx, ny) || IsTileBlockedByWall(nx, ny);
                }
                else
                {
                    var area = CurrentAreaMap(p);
                    edge = area.Edges.TryGet(c.X, c.Y, dir);
                    wall = !area.InBounds(nx, ny) || !area[nx, ny].Walkable;
                }
                if (edge != null && edge.Kind == EdgeKind.Wall) wall = true;
                if (edge != null && edge.Kind == EdgeKind.Door)
                {
                    var door = new WebNode
                    {
                        Id = d[0], Where = "room",
                        View = new WebEntity
                        {
                            Ref = "door:" + location + ":" + d[0], Type = "door",
                            Name = zh ? d[2] + "方的門" : char.ToUpperInvariant(d[1][0]) + d[1].Substring(1) + " door",
                            State = edge.DoorState == DoorState.Open ? L("Door · open", "門・已打開")
                                : edge.DoorState == DoorState.Locked ? L("Door · locked", "門・上鎖") : L("Door · closed", "門・關閉"),
                            Target = d[1]
                        }
                    };
                    if (actions && p.BattleId == null)
                    {
                        if (edge.DoorState == DoorState.Open) door.View.Actions.Add(WA("close", "Close door", "關門", "close door " + d[1]));
                        else if (edge.DoorState == DoorState.Closed) door.View.Actions.Add(WA("open", "Open door", "開門", "open door " + d[1]));
                        else door.View.Actions.Add(WA("unlock", "Unlock door", "開啟門鎖", "unlock door " + d[1]));
                    }
                    nodes.Add(door);
                    continue;
                }
                if (!wall) continue;
                var w = new WebNode
                {
                    Id = d[0], Where = "room",
                    View = new WebEntity
                    {
                        Ref = "wall:" + location + ":" + d[0], Type = "wall",
                        Name = zh ? d[2] + "側牆壁" : char.ToUpperInvariant(d[1][0]) + d[1].Substring(1) + " wall",
                        State = L("Wall", "牆壁"), Target = d[1]
                    }
                };
                if (actions)
                {
                    w.View.Actions.Add(WA("look", "Look", "查看", "look wall " + d[1]));
                    w.View.Actions.Add(WA("search", "Search", "搜索", "search " + d[1]));
                }
                nodes.Add(w);
            }
        }
    }
}
