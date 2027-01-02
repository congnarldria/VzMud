using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private FeedingConfig Feeding => Content.Foods?.Feeding ?? DefaultFeedingConfig;
        private static readonly FeedingConfig DefaultFeedingConfig = new FeedingConfig();

        private static bool HasFeedId(List<string>? list, string id) =>
            list != null && list.Exists(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));

        private static FoodDef? FeedFood(Item? item)
        {
            if (item == null) return null;
            var foods = EffectCatalog.Foods;
            if (foods == null) return null;
            return foods.Find(item.ShortId) ?? foods.Find(item.Name);
        }

        private static string FeedingKey(MonsterSpawn npc) =>
            (string.IsNullOrEmpty(npc.PlacementId) ? npc.Name : npc.PlacementId) + "|" + npc.TemplateId;

        private FeedingState NpcFeeding(MonsterSpawn npc)
        {
            npc.Feeding ??= NewFeedingState(npc);
            var state = npc.Feeding;
            DriftNpcMood(npc, state);
            return state;
        }

        private FeedingState NewFeedingState(MonsterSpawn npc)
        {
            var cfg = Feeding;
            var state = new FeedingState
            {
                Mood = cfg.TasteFor(npc.TemplateId).BaselineMood,
                LastDriftMs = _state.Clock.NowMs
            };
            if (cfg.RandomAllergyChance > 0 && Content.Foods?.Foods != null)
            {
                foreach (var food in Content.Foods.Foods)
                    if (_state.FeedingRng.NextDouble() < cfg.RandomAllergyChance)
                        state.RandomAllergies.Add(food.Id);
            }
            if (!string.IsNullOrEmpty(npc.PlacementId) &&
                _state.NpcAllergyMemory.TryGetValue(FeedingKey(npc), out var remembered))
                state.KnownAllergies.AddRange(remembered);
            return state;
        }

        private static void ClampMood(FeedingState state) =>
            state.Mood = Math.Max(-100, Math.Min(100, state.Mood));

        private void DriftNpcMood(MonsterSpawn npc, FeedingState state)
        {
            var cfg = Feeding;
            var now = _state.Clock.NowMs;
            var interval = Math.Max(1, cfg.MoodDriftIntervalMs);
            if (now < state.LastDriftMs)
            {
                state.LastDriftMs = now;
                return;
            }
            var steps = (now - state.LastDriftMs) / interval;
            if (steps <= 0) return;
            var baseline = cfg.TasteFor(npc.TemplateId).BaselineMood;
            for (long i = 0; i < Math.Min(steps, 120); i++)
            {
                state.Mood += (baseline - state.Mood) * cfg.MoodRecovery;
                state.Mood += (_state.FeedingRng.NextDouble() * 2 - 1) * cfg.MoodDrift;
                ClampMood(state);
            }
            if (steps > 120) state.Mood = baseline;
            state.LastDriftMs += steps * interval;
        }

        private void ChangeNpcMood(MonsterSpawn npc, double delta)
        {
            var state = NpcFeeding(npc);
            state.Mood += delta;
            ClampMood(state);
        }

        private void NpcAttackedMood(MonsterSpawn npc, bool starting)
        {
            var cfg = Feeding;
            var state = NpcFeeding(npc);
            var now = _state.Clock.NowMs;
            if (starting)
            {
                state.Mood += cfg.AttackMood;
                state.LastAttackMs = now;
            }
            else if (state.LastAttackMs < 0 || now - state.LastAttackMs >= cfg.HitMoodCooldownMs)
            {
                state.Mood += cfg.HitMood;
                state.LastAttackMs = now;
            }
            ClampMood(state);
        }

        private void BattleHitNpcMood(BattleUnit attacker, BattleUnit defender)
        {
            if (!defender.IsMonster || attacker.IsMonster) return;
            var npc = _state.LiveNpcs.FirstOrDefault(n =>
                string.Equals(n.Kind, "npc", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(defender.PlacementId) && n.PlacementId == defender.PlacementId &&
                string.Equals(n.TemplateId, defender.TemplateId, StringComparison.OrdinalIgnoreCase));
            if (npc == null) return;
            NpcAttackedMood(npc, false);
        }

        /// <summary>The NPC's mood as seen in the viewer's local time, from -100 to 100.</summary>
        public double GetNpcMood(MonsterSpawn npc, PlayerState? viewer)
        {
            lock (_state.Sync)
            {
                var cfg = Feeding;
                var state = NpcFeeding(npc);
                var mood = state.Mood;
                if (viewer != null)
                {
                    var now = _state.Clock.NowMs;
                    var utc = now >= 946684800000L ? DateTimeOffset.FromUnixTimeMilliseconds(now) : DateTimeOffset.UtcNow;
                    var hour = GetPlayerLocalTime(viewer.Character, utc).Hour;
                    foreach (var p in cfg.TimePeriods)
                    {
                        var inside = p.StartHour <= p.EndHour
                            ? hour >= p.StartHour && hour < p.EndHour
                            : hour >= p.StartHour || hour < p.EndHour;
                        if (!inside) continue;
                        var taste = cfg.TasteFor(npc.TemplateId);
                        mood += taste.TimeOfDayMood.TryGetValue(p.Id, out var custom) ? custom : p.Mood;
                        break;
                    }
                }
                return Math.Max(-100, Math.Min(100, mood));
            }
        }

        private string FoodTaste(MonsterSpawn npc, FoodDef food)
        {
            var taste = Feeding.TasteFor(npc.TemplateId);
            if (HasFeedId(taste.Liked, food.Id)) return "liked";
            if (HasFeedId(taste.Disliked, food.Id)) return "disliked";
            return "neutral";
        }

        private List<BattleUnit> NpcBattleUnits(MonsterSpawn npc)
        {
            var result = new List<BattleUnit>();
            foreach (var battle in _state.Battles.Values)
            {
                if (battle.Phase == BattlePhase.Ended) continue;
                foreach (var u in battle.Units)
                {
                    if (!u.IsMonster || !u.Alive) continue;
                    if ((npc.Statuses != null && ReferenceEquals(u.Statuses, npc.Statuses)) ||
                        (!string.IsNullOrEmpty(npc.PlacementId) && u.PlacementId == npc.PlacementId &&
                         string.Equals(u.TemplateId, npc.TemplateId, StringComparison.OrdinalIgnoreCase)))
                        result.Add(u);
                }
            }
            return result;
        }

        public double GetFeedAcceptance(MonsterSpawn npc, PlayerState player, FoodDef food)
        {
            lock (_state.Sync)
            {
                var cfg = Feeding;
                var chance = cfg.BaseAcceptance + GetNpcMood(npc, player) / 100.0 * cfg.MoodAcceptanceWeight;
                var taste = FoodTaste(npc, food);
                chance += taste == "liked" ? cfg.LikedAcceptance : taste == "disliked" ? cfg.DislikedAcceptance : cfg.NeutralAcceptance;
                if (NpcBattleUnits(npc).Count > 0) chance += cfg.FightingAcceptance;
                return Math.Max(cfg.MinAcceptance, Math.Min(cfg.MaxAcceptance, chance));
            }
        }

        private List<MonsterSpawn> FeedableNpcs(PlayerState player)
        {
            var list = NpcsHere(player).ToList();
            if (player.Character.Area == AreaKind.Dungeon)
                foreach (var n in Map[player.Character.X, player.Character.Y].Npcs)
                    if (!list.Contains(n)) list.Add(n);
            return list.Where(n => n.Hp > 0 && string.Equals(n.Kind, "npc", StringComparison.OrdinalIgnoreCase)).ToList();
        }

        private static MonsterSpawn? ResolveFeedNpc(List<MonsterSpawn> npcs, string arg, string lang, out string error)
        {
            var match = TargetResolver.Resolve(npcs, TargetResolver.MonsterIds, arg, lang);
            error = match.Error;
            return match.Success ? match.Value : null;
        }

        private static Item? ResolveFeedItem(List<Item> bag, string arg, string lang)
        {
            var match = TargetResolver.Resolve(bag, FeedItemIds, arg, lang);
            if (match.Success && match.Value != null) return match.Value;
            return null;
        }

        private static IEnumerable<string> FeedItemIds(Item item)
        {
            foreach (var id in TargetResolver.ItemIds(item)) yield return id;
            var food = FeedFood(item);
            if (food != null && TargetResolver.IsEnglishId(food.En)) yield return food.En;
            if (food != null && !string.IsNullOrWhiteSpace(food.Zh)) yield return food.Zh;
            else if (!string.IsNullOrWhiteSpace(item.ZhName)) yield return item.ZhName;
        }

        private void HandleFeed(CommandResult result, PlayerState player, string argument)
        {
            var lang = Lang(player);
            bool zh = Loc.IsChinese(lang);
            var tokens = (argument ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            void Fail(string en, string cn)
            {
                result.Ok = false;
                result.Add(player.Name, zh ? cn : en);
            }

            var npcs = FeedableNpcs(player);
            var bag = player.Character.Inventory;

            if (PinnedFeeding != null)
            {
                var pinned = PinnedFeeding;
                if (!npcs.Contains(pinned.Item1))
                {
                    Fail("That NPC is not here.", "那個人已經不在這裡了。");
                    return;
                }
                if (pinned.Item2 == null)
                {
                    Fail("You have no food in your bag to offer.", "你的背包裡沒有可以請人吃的食物。");
                    return;
                }
                ResolveFeeding(result, player, pinned.Item1, pinned.Item2);
                return;
            }

            if (tokens.Length < 2)
            {
                if (tokens.Length == 1)
                {
                    var only = ResolveFeedNpc(npcs, tokens[0], lang, out _);
                    if (only != null && !bag.Any(i => FeedFood(i) != null))
                    {
                        Fail("You have no food in your bag to offer.", "你的背包裡沒有可以請人吃的食物。");
                        return;
                    }
                }
                Fail("Usage: feed <npc> <food> (also: offer <npc> <food>).", "用法：feed <人物> <食物>（也可用 offer <人物> <食物>）。");
                return;
            }

            MonsterSpawn? npc = null;
            Item? item = null;
            MonsterSpawn? firstNpc = null;
            MonsterSpawn? otherNpc = null;
            Item? otherItem = null;
            string firstError = "";
            for (var i = 1; i < tokens.Length; i++)
            {
                var left = string.Join(" ", tokens, 0, i);
                var right = string.Join(" ", tokens, i, tokens.Length - i);
                var n = ResolveFeedNpc(npcs, left, lang, out var error);
                if (i == 1) firstError = error;
                if (n == null) continue;
                firstNpc ??= n;
                var it = ResolveFeedItem(bag, right, lang);
                if (it == null) continue;
                if (FeedFood(it) != null)
                {
                    npc = n;
                    item = it;
                    break;
                }
                if (otherItem == null)
                {
                    otherNpc = n;
                    otherItem = it;
                }
            }

            if (npc == null && otherNpc != null && otherItem != null)
            {
                Fail("That is not food you can offer.", "那不是可以請人吃的食物。");
                return;
            }
            if (npc == null || item == null)
            {
                if (firstNpc != null)
                {
                    // Ordinal errors should keep the usual target-matching message.
                    for (var i = 1; i < tokens.Length; i++)
                    {
                        var n = ResolveFeedNpc(npcs, string.Join(" ", tokens, 0, i), lang, out _);
                        if (!ReferenceEquals(n, firstNpc)) continue;
                        var right = string.Join(" ", tokens, i, tokens.Length - i);
                        TargetResolver.ParseArgument(right, out _, out var index);
                        var m = TargetResolver.Resolve(bag, FeedItemIds, right, lang);
                        if (index != 1 && m.MatchCount > 0 && !string.IsNullOrEmpty(m.Error))
                        {
                            result.Ok = false;
                            result.Add(player.Name, m.Error);
                            return;
                        }
                        break;
                    }
                    Fail("You do not have that food in your bag.", "你的背包裡沒有那種食物。");
                }
                else
                {
                    result.Ok = false;
                    result.Add(player.Name, zh ? "這裡沒有可以請吃的那個人。" : "There is no such NPC here to feed.");
                    if (!string.IsNullOrEmpty(firstError))
                    {
                        var first = TargetResolver.Resolve(npcs, TargetResolver.MonsterIds, tokens[0], lang);
                        if (first.MatchCount > 0)
                            result.Messages[result.Messages.Count - 1].Text = first.Error;
                    }
                }
                return;
            }
            ResolveFeeding(result, player, npc, item);
        }

        [ThreadStatic]
        private static Tuple<MonsterSpawn, Item?>? PinnedFeeding;

        private void ResolveFeeding(CommandResult result, PlayerState player, MonsterSpawn npc, Item item)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            if (!player.Character.Inventory.Contains(item))
            {
                result.Ok = false;
                result.Add(player.Name, zh ? "你的背包裡沒有那種食物。" : "You do not have that food in your bag.");
                return;
            }
            var food = FeedFood(item);
            if (food == null)
            {
                result.Ok = false;
                result.Add(player.Name, zh ? "那不是可以請人吃的食物。" : "That is not food you can offer.");
                return;
            }

            var cfg = Feeding;
            var rng = _state.FeedingRng;
            var now = _state.Clock.NowMs;
            var state = NpcFeeding(npc);
            var mood = GetNpcMood(npc, player);
            var taste = FoodTaste(npc, food);

            if (HasFeedId(state.KnownAllergies, food.Id) && rng.NextDouble() < cfg.KnownAllergyRefusalChance)
            {
                SendFeedingMessage(result, player, npc, food, "refusedAllergy");
                return;
            }

            if (rng.NextDouble() >= GetFeedAcceptance(npc, player, food))
            {
                var key = taste == "disliked" ? "refusedDisliked" : mood <= -30 ? "refusedGrumpy" : "refused";
                SendFeedingMessage(result, player, npc, food, key);
                return;
            }

            player.Character.Inventory.Remove(item);
            npc.Statuses ??= new List<ActiveStatus>();
            var allergic = HasFeedId(cfg.TasteFor(npc.TemplateId).Allergies, food.Id) || HasFeedId(state.RandomAllergies, food.Id);
            var units = NpcBattleUnits(npc);

            void SetStatus(string id, int duration, NpcFoodBuff buff)
            {
                var status = new ActiveStatus
                {
                    Id = id,
                    Stacks = 1,
                    ExpiresAtMs = now + Math.Max(1000, duration),
                    EarnedFromFeeding = true,
                    FeedingBuff = buff
                };
                npc.Statuses.RemoveAll(s => s == null || string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
                npc.Statuses.Add(status);
                foreach (var u in units)
                {
                    if (ReferenceEquals(u.Statuses, npc.Statuses)) continue;
                    u.Statuses ??= new List<ActiveStatus>();
                    u.Statuses.RemoveAll(s => s == null || string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
                    u.Statuses.Add(status);
                }
            }

            if (allergic)
            {
                SetStatus("allergic", cfg.AllergyDurationMs, new NpcFoodBuff { AtkMul = cfg.AllergyAtkMul, DefMul = cfg.AllergyDefMul });
                state.Mood += cfg.AllergyMood;
                ClampMood(state);
                if (!HasFeedId(state.KnownAllergies, food.Id)) state.KnownAllergies.Add(food.Id);
                if (!string.IsNullOrEmpty(npc.PlacementId))
                    _state.NpcAllergyMemory[FeedingKey(npc)] = new List<string>(state.KnownAllergies);

                Dictionary<string, BilingualText>? reaction = cfg.AllergyReactions.Count > 0
                    ? cfg.AllergyReactions[rng.Next(cfg.AllergyReactions.Count)] : null;
                var accepted = taste == "liked" ? "acceptedLiked" : taste == "disliked" ? "acceptedDisliked" : "acceptedNeutral";
                SendFeedingMessage(result, player, npc, food, accepted, reaction, allergic: true);
                return;
            }

            cfg.Buffs.TryGetValue(food.Id, out var foodBuff);
            SetStatus("food:" + food.Id, food.DurationMs, foodBuff ?? new NpcFoodBuff { AtkMul = 1.03 });
            state.Mood += taste == "liked" ? cfg.LikedMood : taste == "disliked" ? cfg.DislikedMood : cfg.NeutralMood;
            ClampMood(state);
            SendFeedingMessage(result, player, npc, food,
                taste == "liked" ? "acceptedLiked" : taste == "disliked" ? "acceptedDisliked" : "acceptedNeutral");
        }

        private static string FeedNpcName(MonsterSpawn npc, string lang)
        {
            var zh = Loc.IsChinese(lang);
            var name = zh && !string.IsNullOrWhiteSpace(npc.ZhName) ? npc.ZhName : npc.Name;
            return ColorMarkup.Wrap("npc", EntityLabel.Format(name, EntityLabel.CreatureId(npc), 1, 1));
        }

        private static string FeedFoodName(FoodDef food, string lang) =>
            EntityLabel.Format(EntityLabel.BaseName(Loc.IsChinese(lang) ? food.Zh : food.En, food.Id, food.En), food.Id, 1, 1);

        private void SendFeedingMessage(CommandResult result, PlayerState player, MonsterSpawn npc, FoodDef food,
            string key, Dictionary<string, BilingualText>? reaction = null, bool allergic = false)
        {
            var cfg = Feeding;
            cfg.Messages.TryGetValue(key, out var m);
            m ??= FallbackFeedingMessage(key);

            string Render(string perspective, string lang)
            {
                var zh = Loc.IsChinese(lang);
                string text;
                if (perspective == "feeder") text = zh ? m.FeederZh : m.FeederEn;
                else if (perspective == "room") text = zh ? m.RoomZh : m.RoomEn;
                else text = zh ? m.TargetZh : m.TargetEn;

                if (allergic)
                {
                    if (reaction == null || !reaction.TryGetValue(perspective, out var r))
                        r = new BilingualText
                        {
                            En = perspective == "target" ? "You have an allergic reaction to {food}." : "{npc} has an allergic reaction to {food}.",
                            Zh = perspective == "target" ? "你對{food}過敏了。" : "{npc}對{food}過敏了。"
                        };
                    text += (zh ? "" : " ") + (zh ? r.Zh : r.En);
                }
                return text.Replace("{player}", EntityLabel.Player(player.Name))
                           .Replace("{npc}", FeedNpcName(npc, lang))
                           .Replace("{food}", FeedFoodName(food, lang));
            }

            result.Add(player.Name, Render("feeder", Lang(player)));
            foreach (var other in OnlinePlayers())
            {
                if (ReferenceEquals(other, player) || !SamePlace(other, player)) continue;
                result.Add(other.Name, Render("room", Lang(other)));
                result.Messages[result.Messages.Count - 1].MarkFilterable(player.Name);
            }
            npc.Feeding!.LastTargetMessage = new BilingualText
            {
                En = Render("target", "en"),
                Zh = Render("target", "zh-TW")
            };
        }

        private static FeedingMessage FallbackFeedingMessage(string key)
        {
            var refused = key.StartsWith("refused", StringComparison.Ordinal);
            return new FeedingMessage
            {
                FeederEn = refused ? "{npc} refuses {food}. You keep it." : "You offer {food} to {npc}, who eats it.",
                FeederZh = refused ? "{npc}拒絕了{food}，食物留在你身上。" : "你把{food}遞給{npc}，對方吃了下去。",
                RoomEn = refused ? "{npc} refuses {food} from {player}." : "{player} offers {food} to {npc}, who eats it.",
                RoomZh = refused ? "{npc}拒絕了{player}給的{food}。" : "{player}把{food}遞給{npc}，對方吃了下去。",
                TargetEn = refused ? "You refuse {food} from {player}." : "You eat {food} offered by {player}.",
                TargetZh = refused ? "你拒絕了{player}給的{food}。" : "你吃下了{player}給的{food}。"
            };
        }

        private IEnumerable<MonsterSpawn> AllWorldNpcs()
        {
            var seen = new HashSet<MonsterSpawn>(ReferenceEqualityComparer.Instance);
            foreach (var n in _state.LiveNpcs)
                if (n != null && string.Equals(n.Kind, "npc", StringComparison.OrdinalIgnoreCase) && seen.Add(n))
                    yield return n;
            for (var y = 0; y < Map.Height; y++)
                for (var x = 0; x < Map.Width; x++)
                    foreach (var n in Map[x, y].Npcs)
                        if (n != null && string.Equals(n.Kind, "npc", StringComparison.OrdinalIgnoreCase) && seen.Add(n))
                            yield return n;
        }

        private void TickNpcFeeding(long now)
        {
            foreach (var npc in AllWorldNpcs())
            {
                NpcFeeding(npc);
                if (npc.Statuses == null) continue;
                npc.Statuses.RemoveAll(s => s != null && s.EarnedFromFeeding && s.ExpiresAtMs > 0 && now >= s.ExpiresAtMs);
                foreach (var u in NpcBattleUnits(npc))
                    if (!ReferenceEquals(u.Statuses, npc.Statuses))
                        u.Statuses?.RemoveAll(s => s != null && s.EarnedFromFeeding && s.ExpiresAtMs > 0 && now >= s.ExpiresAtMs);

                var regen = 0;
                foreach (var s in npc.Statuses)
                    if (EffectRuntime.IsEarnedNpcFood(s) && s.FeedingBuff != null)
                        regen += Math.Max(0, s.FeedingBuff.RegenPerTick);
                if (regen <= 0 || npc.Hp <= 0) continue;
                var battleUnits = NpcBattleUnits(npc);
                if (battleUnits.Count == 0)
                    npc.Hp = Math.Min(npc.MaxHp, npc.Hp + regen);
                else
                    foreach (var u in battleUnits)
                        u.Hp = Math.Min(u.MaxHp, u.Hp + regen);
            }
        }

        private string DescribeNpcFeeding(PlayerState player, MonsterSpawn npc)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var now = _state.Clock.NowMs;
            var mood = GetNpcMood(npc, player);
            string moodText;
            if (mood <= -60) moodText = zh ? "怒氣沖沖" : "furious";
            else if (mood <= -25) moodText = zh ? "心情不太好" : "rather grumpy";
            else if (mood < 25) moodText = zh ? "心情平靜" : "calm";
            else if (mood < 60) moodText = zh ? "心情不錯" : "cheerful";
            else moodText = zh ? "興高采烈" : "overjoyed";
            var sb = new StringBuilder();
            sb.Append(zh ? "看起來" + moodText + "。" : "Seems " + moodText + ".");
            if (npc.Statuses != null)
            {
                foreach (var s in npc.Statuses.Where(s => s != null && s.EarnedFromFeeding && (s.ExpiresAtMs == 0 || s.ExpiresAtMs > now))
                             .OrderBy(s => EffectRuntime.IsFoodStatus(s) ? 1 : 0))
                {
                    var remaining = EffectRuntimeTextRemaining(s.ExpiresAtMs - now, lang);
                    if (EffectRuntime.IsFoodStatus(s))
                    {
                        var f = EffectCatalog.Foods.Find(s.Id);
                        if (f == null) continue;
                        Feeding.Buffs.TryGetValue(f.Id, out var b);
                        var desc = b == null ? "" : zh ? b.DescriptionZh : b.DescriptionEn;
                        sb.AppendLine();
                        sb.Append(ColorMarkup.Wrap("positive", "[" + (zh ? f.Zh : f.En) + "]") + " " + desc +
                                  (zh ? "（" + remaining + "）" : " (" + remaining + ")"));
                    }
                }
            }
            return sb.ToString();
        }

        private static string EffectRuntimeTextRemaining(long ms, string lang) =>
            EffectText.FormatRemainingTimeQualitative(ms, lang);
    }
}
