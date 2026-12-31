using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private sealed class TownRiftRoom
        {
            public DungeonTile Tile = new DungeonTile { Kind = TileKind.Floor, Depth = 1 };
            public List<TileDamageSample> Damage = new List<TileDamageSample>();
            public List<RiftContributorSample> Contributors = new List<RiftContributorSample>();
            public SpatialRiftState? Rift;
            public long ShieldUntilMs;
        }

        private readonly Dictionary<TownRoom, TownRiftRoom> _townRiftRooms = new Dictionary<TownRoom, TownRiftRoom>();

        public IReadOnlyDictionary<TownRoom, DungeonTile> TownMonsterRooms =>
            _townRiftRooms.ToDictionary(kv => kv.Key, kv => kv.Value.Tile);

        public SpatialRiftState? GetTownRift(TownRoom room) =>
            _townRiftRooms.TryGetValue(room, out var state) ? state.Rift : null;

        private TownRiftRoom TownState(TownRoom room)
        {
            if (!_townRiftRooms.TryGetValue(room, out var state))
            {
                state = new TownRiftRoom();
                _townRiftRooms[room] = state;
            }

            return state;
        }

        private List<MonsterSpawn> TownMonsters(TownRoom room) =>
            _townRiftRooms.TryGetValue(room, out var state) ? state.Tile.Monsters : new List<MonsterSpawn>();

        private static bool InTown(PlayerState p, TownRoom room) =>
            p.Character.Area == AreaKind.Town && p.Character.TownRoom == room;

        private static int TownRiftThreshold(SpatialRiftConfig cfg) =>
            Math.Max(1, cfg.BaseOverloadThreshold);

        private BattleState? ActiveTownBattle(TownRoom room) =>
            _state.Battles.Values.FirstOrDefault(b =>
                !b.IsArena && b.Phase != BattlePhase.Ended && b.TownLocation == room);

        private void RecordTownBattleDamage(CommandResult result, BattleState battle, int damage, BattleUnit source)
        {
            var town = TownState(battle.TownLocation!.Value);
            var sample = new RiftContributorSample { AtMs = _state.Clock.NowMs, Damage = damage };
            if (source.OwnerPlayerName != null && !source.IsMonster)
            {
                var p = Find(source.OwnerPlayerName);
                sample.Id = "player:" + source.OwnerPlayerName;
                sample.En = sample.Zh = p != null ? p.Name : source.OwnerPlayerName;
            }
            else
            {
                sample.Id = "battle:" + battle.Id + ":" + source.Id;
                sample.En = ColorMarkup.Strip(BattleEngine.Display(source, "en"));
                sample.Zh = ColorMarkup.Strip(BattleEngine.Display(source, "zh-TW"));
            }

            RefreshCombatLevels(battle);
            sample.Power = Math.Max(1, source.Power > 0 ? source.Power : source.Level);
            RecordTownDamage(result, battle.TownLocation.Value, damage, sample);
        }

        public void RecordTownDamage(CommandResult result, TownRoom room, int damage)
        {
            RecordTownDamage(result, room, damage, new RiftContributorSample
            {
                AtMs = _state.Clock.NowMs, Id = "environment", Environment = true, Damage = damage
            });
        }

        private void RecordTownDamage(CommandResult result, TownRoom room, int damage, RiftContributorSample sample)
        {
            if (damage <= 0) return;
            var cfg = _state.Content.World?.SpatialRift ?? new SpatialRiftConfig();
            var now = _state.Clock.NowMs;
            var cutoff = now - cfg.RollingWindowMs;
            var town = TownState(room);
            town.Contributors.RemoveAll(s => s.AtMs < cutoff);
            town.Contributors.Add(sample);
            town.Damage.Add(new TileDamageSample { AtMs = now, Amount = damage, SourcePower = sample.Power });
            town.Damage.RemoveAll(s => s.AtMs < cutoff);
            if (town.Damage.Sum(s => (long)s.Amount) < TownRiftThreshold(cfg)) return;

            var sourcePower = town.Damage.Max(s => s.SourcePower);
            town.Damage.Clear();
            if (town.Rift != null && town.Rift.ExpiresAtMs > now && town.Rift.Size > 0)
            {
                town.Rift.SourcePower = Math.Max(town.Rift.SourcePower, sourcePower);
                town.Rift.Size = Math.Min(6, town.Rift.Size + 1);
                town.Rift.ExpiresAtMs = Math.Max(town.Rift.ExpiresAtMs, now + cfg.BaseDurationMs);
                town.Rift.LastOverloadMs = now;
                return;
            }

            town.Rift = new SpatialRiftState
            {
                SourcePower = sourcePower,
                CenterX = -1,
                CenterY = -1,
                Size = 1,
                CreatedAtMs = now,
                ExpiresAtMs = now + cfg.BaseDurationMs,
                LastOverloadMs = now
            };
            foreach (var p in _state.Players.Values.Where(p => p.Online && InTown(p, room)))
            {
                result.Add(p.Name, ColorMarkup.Wrap("map.rift", Loc.T(Lang(p), "town.rift.open")));
            }
        }

        private void TickTownRifts(CommandResult result)
        {
            if (_townRiftRooms.Count == 0) return;
            var cfg = _state.Content.World?.SpatialRift ?? new SpatialRiftConfig();
            var now = _state.Clock.NowMs;
            foreach (var pair in _townRiftRooms)
            {
                var room = pair.Key;
                var town = pair.Value;
                town.Contributors.RemoveAll(s => s.AtMs < now - cfg.RollingWindowMs);
                town.Damage.RemoveAll(s => s.AtMs < now - cfg.RollingWindowMs);
                var rift = town.Rift;
                if (rift == null) continue;
                if (rift.ExpiresAtMs <= now || rift.Size <= 0)
                {
                    town.Rift = null;
                    continue;
                }

                if (now - rift.LastOverloadMs >= cfg.RollingWindowMs && rift.Size > 1)
                {
                    rift.Size--;
                    rift.LastOverloadMs = now;
                }

                var interval = EffectiveRiftTickMs(cfg);
                if (!RiftDamageDue(rift, now, interval)) continue;
                rift.LastDamageMs = now;

                var factor = cfg.BaseMaxHpDamageFraction * (1.0 + (rift.Size - 1) * 0.25);
                foreach (var p in _state.Players.Values.Where(p => p.Online && InTown(p, room)).ToList())
                {
                    if (AllowRiftTargetDamage(p, now, interval))
                    {
                        if (rift.Size >= cfg.Radius1SizeThreshold)
                        {
                            TryRevealMysterySkill(result, p, "large-rift");
                        }

                        var wardLv = EffectiveSkillLevel(p.Character, "rift-ward");
                        var wardMul = 1.0 - Math.Min(0.70, wardLv * 0.12);
                        if (town.ShieldUntilMs > now) wardMul *= 0.50;
                        var dmg = Math.Max(1, (int)Math.Round(p.Character.MaxHp * factor * wardMul));
                        if (!HasQuirkyStatus(p.Character, "rift-touched") &&
                            RiftOutmatched(rift, p.Character.Level, p.Character.Level))
                        {
                            dmg = 0;
                        }
                        else if (HasQuirkyStatus(p.Character, "rift-touched"))
                        {
                            p.Character.Hp = Math.Min(p.Character.MaxHp, p.Character.Hp + dmg);
                        }
                        else
                        {
                            p.Character.Hp = Math.Max(1, p.Character.Hp - dmg);
                            RestoreGod(p);
                        }

                        var zh = Loc.IsChinese(Lang(p));
                        if (dmg == 0)
                            result.Add(p.Name, RiftNoDamageMessage(p));
                        else
                        result.Add(p.Name, ColorMarkup.Wrap("map.rift", zh
                            ? $"空間裂縫的撕裂力量對你造成 {dmg} 點傷害！(HP {p.Character.Hp}/{p.Character.MaxHp})"
                            : $"The Spatial Rift tears at you for {dmg} damage! (HP {p.Character.Hp}/{p.Character.MaxHp})"));

                    }

                    foreach (var companion in p.Companions.Where(c => c.Area == AreaKind.Town && c.Hp > 0))
                    {
                        if (!AllowRiftTargetDamage(companion, now, interval)) continue;
                        if (RiftOutmatched(rift, p.Character.Level, p.Character.Level)) continue;
                        companion.Hp = Math.Max(0, companion.Hp -
                            Math.Max(1, (int)Math.Round(companion.MaxHp * factor)));
                    }

                    p.Companions.RemoveAll(c => c.Hp <= 0);
                }

                foreach (var m in town.Tile.Monsters)
                {
                    if (!AllowRiftTargetDamage(m, now, interval)) continue;
                    if (RiftOutmatched(rift, SpawnLevel(m), SpawnPower(m))) continue;
                    m.Hp = Math.Max(1, m.Hp - Math.Max(1, (int)Math.Round(m.MaxHp * factor)));
                }

                var viewer = _state.Players.Values.FirstOrDefault(p => p.Online && InTown(p, room));
                if (viewer != null)
                {
                    foreach (var npc in NpcsHere(viewer))
                    {
                        if (AllowRiftTargetDamage(npc, now, interval) &&
                            !RiftOutmatched(rift, SpawnLevel(npc), SpawnPower(npc)))
                            npc.Hp = Math.Max(1, npc.Hp - Math.Max(1, (int)Math.Round(npc.MaxHp * factor)));
                    }
                }
            }
        }

        private void HandleTownRiftInfo(CommandResult result, PlayerState player)
        {
            var lang = Lang(player);
            var room = player.Character.TownRoom;
            var town = TownState(room);
            var cfg = _state.Content.World?.SpatialRift ?? new SpatialRiftConfig();
            var now = _state.Clock.NowMs;
            var cutoff = now - cfg.RollingWindowMs;
            var total = town.Damage.Where(s => s.AtMs >= cutoff).Sum(s => (long)s.Amount);
            var threshold = TownRiftThreshold(cfg);
            var name = TownName(player, room);
            var sb = new StringBuilder();
            sb.AppendLine(Loc.F(lang, "town.riftinfo.summary", name, total, threshold, cfg.RollingWindowMs / 1000.0));
            sb.Append(Loc.F(lang, "debug.riftinfo.threshold", threshold, Math.Max(0L, threshold - total),
                cfg.BaseOverloadThreshold, cfg.PerDepthThreshold));
            var groups = town.Contributors.Where(s => s.AtMs >= cutoff)
                .GroupBy(s => s.Id)
                .Select(g => new { First = g.First(), Damage = g.Sum(s => (long)s.Damage), Hits = g.Count() })
                .OrderByDescending(g => g.Damage).ToList();
            if (groups.Count > 0)
            {
                sb.AppendLine();
                sb.Append(Loc.T(lang, "debug.riftinfo.contributors"));
                foreach (var g in groups)
                {
                    var label = g.First.Environment
                        ? Loc.T(lang, "debug.riftinfo.environment")
                        : (Loc.IsChinese(lang) ? g.First.Zh : g.First.En);
                    sb.AppendLine();
                    sb.Append(Loc.F(lang, "debug.riftinfo.contributor", label, g.Damage, g.Hits));
                }
            }

            sb.AppendLine();
            if (town.Rift != null && town.Rift.ExpiresAtMs > now && town.Rift.Size > 0)
            {
                sb.Append(Loc.F(lang, "town.riftinfo.active", name, town.Rift.Size));
            }
            else
            {
                sb.Append(Loc.T(lang, "town.riftinfo.none"));
            }

            result.Add(player.Name, ColorMarkup.Wrap("map.rift", sb.ToString()));
        }

        private void LeaveTownLoot(TownRoom room, IList<MonsterSpawn> fallen, int depth)
        {
            foreach (var monster in fallen)
            {
                var template = _state.Content.FindTemplate(monster.TemplateId);
                var corpse = new Corpse { TemplateId = monster.TemplateId, Name = monster.Name };
                LootGenerator.RollMonsterLoot(_state.Rng, _state.Content, template, Math.Max(1, depth), corpse);
                _state.TownGround[room].AddRange(corpse.Items);
                _state.TownGold[room] += corpse.Gold;
            }
        }
    }
}
