using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private readonly Dictionary<string, List<TileDamageSample>> _tileDamageLog = new Dictionary<string, List<TileDamageSample>>(StringComparer.Ordinal);
        private readonly Dictionary<string, SpatialRiftState> _rifts = new Dictionary<string, SpatialRiftState>(StringComparer.Ordinal);
        private readonly Dictionary<string, long> _stabilizeShieldUntilMs = new Dictionary<string, long>(StringComparer.Ordinal);
        private long _lastReinforcementMs;

        public IReadOnlyDictionary<string, SpatialRiftState> ActiveRifts => _rifts;

        // =====================================================================
        // All-Bodies Crowding Tiers (players + monsters + NPCs + companions)
        // Applies to EVERYONE on the tile!
        // =====================================================================

        public int CountAllBodiesOnDungeonTile(int x, int y)
        {
            var bodies = 0;
            foreach (var p in _state.Players.Values)
            {
                if (!p.Online) continue;
                if (p.Character.Area == AreaKind.Dungeon && p.Character.X == x && p.Character.Y == y)
                {
                    bodies++;
                }
                foreach (var c in p.Companions)
                {
                    if (c.Area == AreaKind.Dungeon && c.X == x && c.Y == y && c.Hp > 0) bodies++;
                }
            }
            if (Map.InBounds(x, y))
            {
                bodies += Map[x, y].Monsters.Count;
                bodies += Map[x, y].Npcs.Count;
            }
            return bodies;
        }

        public double GetCrowdingMalus(int x, int y, out string tagEn, out string tagZh)
        {
            var cfg = _state.Content.World?.Crowding ?? new CrowdingConfig();
            var bodies = CountAllBodiesOnDungeonTile(x, y);
            if (bodies > cfg.VeryCrowdedBodyThreshold)
            {
                tagEn = "(Very Crowded)";
                tagZh = "(非常擁擠)";
                return cfg.VeryCrowdedMalus;
            }
            if (bodies > cfg.CrowdedBodyThreshold)
            {
                tagEn = "(Crowded)";
                tagZh = "(擁擠)";
                return cfg.CrowdedMalus;
            }
            tagEn = "";
            tagZh = "";
            return 0.0;
        }

        // =====================================================================
        // Anti-Crowd: Multi-Party Reward Split, Message Aggregation, Reinforcement
        // =====================================================================

        /// <summary>Splits XP/loot across multiple parties: highest-damage party gets full share (1.0), others get ParticipationXpShare (no inflation).</summary>
        public Dictionary<string, (double XpMultiplier, bool GetsLoot)> ComputePartyRewardShares(Dictionary<string, int> damageByParty)
        {
            var shares = new Dictionary<string, (double, bool)>(StringComparer.OrdinalIgnoreCase);
            if (damageByParty == null || damageByParty.Count == 0) return shares;
            var cfg = _state.Content.World?.AntiCrowd ?? new AntiCrowdConfig();
            var winner = damageByParty.OrderByDescending(kv => kv.Value).First().Key;
            foreach (var kv in damageByParty)
            {
                var isWinner = string.Equals(kv.Key, winner, StringComparison.OrdinalIgnoreCase);
                shares[kv.Key] = (isWinner ? 1.0 : cfg.ParticipationXpShare, isWinner);
            }
            return shares;
        }

        /// <summary>Aggregates repeated action lines in the same heartbeat (e.g. '5 adventurers attack the goblin.').</summary>
        public List<string> AggregateHeartbeatLines(IEnumerable<string> lines, string actionSuffix, string subjectPluralEn = "adventurers")
        {
            var cfg = _state.Content.World?.AntiCrowd ?? new AntiCrowdConfig();
            var list = lines.ToList();
            var matching = list.Where(l => l.EndsWith(actionSuffix, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matching.Count < cfg.AggregateMinCount) return list;
            var others = list.Where(l => !l.EndsWith(actionSuffix, StringComparison.OrdinalIgnoreCase)).ToList();
            others.Add($"{matching.Count} {subjectPluralEn}{actionSuffix}");
            return others;
        }

        private void TickCrowdReinforcement(CommandResult result)
        {
            var cfg = _state.Content.World?.AntiCrowd ?? new AntiCrowdConfig();
            var now = _state.Clock.NowMs;
            if (now - _lastReinforcementMs < cfg.ReinforcementCooldownMs) return;

            var realPlayersInDungeon = _state.Players.Values.Count(p => p.Online && !p.IsLinkDead && p.Character.Area == AreaKind.Dungeon);
            if (realPlayersInDungeon <= cfg.ReinforcementPlayerThreshold) return;

            _lastReinforcementMs = now;
            var anchor = _state.Players.Values.FirstOrDefault(p => p.Online && p.Character.Area == AreaKind.Dungeon);
            if (anchor == null) return;

            var tile = Map[anchor.Character.X, anchor.Character.Y];
            tile.Monsters.Add(new MonsterSpawn
            {
                TemplateId = "patrol-enforcer",
                Name = "Reinforcement Patrol",
                ZhName = "增援巡邏魔物",
                Hp = 45 + tile.Depth * 15,
                MaxHp = 45 + tile.Depth * 15,
                Atk = 8 + tile.Depth * 3,
                Def = 4 + tile.Depth * 2,
                Depth = tile.Depth
            });

            foreach (var p in _state.Players.Values.Where(p => p.Online && p.Character.Area == AreaKind.Dungeon))
            {
                var zh = Loc.IsChinese(Lang(p));
                result.Add(p.Name, ColorMarkup.Wrap("error", zh
                    ? "地城深處傳來沉重腳步聲——人潮驚動了更強的增援巡邏魔物！"
                    : "Heavy footsteps echo through the dungeon — the crowd has drawn a stronger reinforcement patrol!"));
            }
        }

        // =====================================================================
        // Spatial Rift (空間裂縫): Rolling Damage Overload, Radius & Falloff,
        // Damages EVERYONE (players, monsters, NPCs, companions!), Escape, Rift Ward, Stabilize Space
        // =====================================================================

        /// <summary>Record damage dealt on a dungeon tile (by players OR monsters!) to check for Spatial Rift overload.</summary>
        public void RecordTileDamage(CommandResult result, int x, int y, int damageAmount)
        {
            if (damageAmount <= 0 || !Map.InBounds(x, y)) return;
            var cfg = _state.Content.World?.SpatialRift ?? new SpatialRiftConfig();
            var now = _state.Clock.NowMs;
            var key = DungeonMap.Key(x, y);

            if (!_tileDamageLog.TryGetValue(key, out var samples))
            {
                samples = new List<TileDamageSample>();
                _tileDamageLog[key] = samples;
            }
            samples.Add(new TileDamageSample { AtMs = now, Amount = damageAmount, SourcePower = _attributedRiftPower });
            var cutoff = now - cfg.RollingWindowMs;
            samples.RemoveAll(s => s.AtMs < cutoff);

            var rollingTotal = samples.Sum(s => (long)s.Amount);
            var threshold = GetRiftThreshold(x, y, cfg);
            if (rollingTotal < threshold) return;

            var sourcePower = samples.Max(s => s.SourcePower);
            if (_rifts.TryGetValue(key, out var existing))
            {
                existing.SourcePower = Math.Max(existing.SourcePower, sourcePower);
                existing.Size = Math.Min(6, existing.Size + 1);
                existing.ExpiresAtMs = Math.Max(existing.ExpiresAtMs, now + cfg.BaseDurationMs);
                existing.LastOverloadMs = now;
                samples.Clear();
            }
            else
            {
                var rift = new SpatialRiftState
                {
                    SourcePower = sourcePower,
                    CenterX = x,
                    CenterY = y,
                    Size = 1,
                    CreatedAtMs = now,
                    ExpiresAtMs = now + cfg.BaseDurationMs,
                    LastOverloadMs = now
                };
                _rifts[key] = rift;
                samples.Clear();
                foreach (var p in _state.Players.Values.Where(p => p.Online && p.Character.Area == AreaKind.Dungeon))
                {
                    var d = Math.Abs(p.Character.X - x) + Math.Abs(p.Character.Y - y);
                    if (d <= 2)
                    {
                        var zh = Loc.IsChinese(Lang(p));
                        result.Add(p.Name, ColorMarkup.Wrap("map.rift", zh
                            ? "周遭空間劇烈扭曲，一道空間裂縫正在附近撕裂！"
                            : "Space warps around you; a rift tears nearby!"));
                    }
                }
            }
        }

        private sealed class RiftTargetClock
        {
            public long? LastDamageMs;
        }

        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, RiftTargetClock> _riftTargetClocks =
            new System.Runtime.CompilerServices.ConditionalWeakTable<object, RiftTargetClock>();

        private long EffectiveRiftTickMs(SpatialRiftConfig cfg)
        {
            long configured = cfg.RiftTickMs > 0 ? cfg.RiftTickMs : 4000;
            // Rift damage must be slower than a normal attack, even if the content value is too small.
            long minimum = Math.Max(200L, (long)CombatIntervalMs) + 250L;
            return Math.Max(configured, minimum);
        }

        private static bool RiftDamageDue(SpatialRiftState rift, long now, long interval)
        {
            return now - (rift.LastDamageMs ?? rift.CreatedAtMs) >= interval;
        }

        private bool AllowRiftTargetDamage(object target, long now, long interval)
        {
            var clock = _riftTargetClocks.GetValue(target, _ => new RiftTargetClock());
            if (clock.LastDamageMs.HasValue && now - clock.LastDamageMs.Value < interval)
            {
                return false;
            }
            clock.LastDamageMs = now;
            return true;
        }

        public double GetRiftDamageFactorAt(int x, int y, out SpatialRiftState? strongestRift)
        {
            return GetRiftDamageFactor(x, y, out strongestRift, null);
        }

        private double GetRiftDamageFactor(int x, int y, out SpatialRiftState? strongestRift, HashSet<SpatialRiftState>? due, Func<SpatialRiftState, bool>? allowed = null)
        {
            strongestRift = null;
            var best = 0.0;
            var cfg = _state.Content.World?.SpatialRift ?? new SpatialRiftConfig();
            var now = _state.Clock.NowMs;

            foreach (var rift in _rifts.Values)
            {
                if (rift.ExpiresAtMs <= now) continue;
                if (due != null && !due.Contains(rift)) continue;
                if (allowed != null && !allowed(rift)) continue;
                var dist = Math.Abs(rift.CenterX - x) + Math.Abs(rift.CenterY - y);
                var rad = rift.Radius(cfg);
                if (dist > rad) continue; // Edge walls do NOT block rift damage!
                var falloff = dist == 0 ? 1.0 : dist == 1 ? cfg.Distance1Falloff : cfg.Distance2Falloff;
                var factor = cfg.BaseMaxHpDamageFraction * (1.0 + (rift.Size - 1) * 0.25) * falloff;
                if (factor > best)
                {
                    best = factor;
                    strongestRift = rift;
                }
            }
            return best;
        }

        private void TickSpatialRifts(CommandResult result)
        {
            TickTownRifts(result);
            var cfg = _state.Content.World?.SpatialRift ?? new SpatialRiftConfig();
            var now = _state.Clock.NowMs;
            var expired = new List<string>();

            foreach (var kv in _rifts)
            {
                var rift = kv.Value;
                if (rift.ExpiresAtMs <= now || rift.Size <= 0)
                {
                    expired.Add(kv.Key);
                    continue;
                }
                // Shrink gradually when overload stops
                if (now - rift.LastOverloadMs >= cfg.RollingWindowMs && rift.Size > 1)
                {
                    rift.Size--;
                    rift.LastOverloadMs = now;
                }
            }
            foreach (var k in expired) _rifts.Remove(k);
            foreach (var k in _riftContributors.Keys.ToList())
            {
                _riftContributors[k].RemoveAll(c => c.AtMs < now - cfg.RollingWindowMs);
                if (_riftContributors[k].Count == 0) _riftContributors.Remove(k);
            }
            if (_rifts.Count == 0) return;

            var interval = EffectiveRiftTickMs(cfg);
            var due = new HashSet<SpatialRiftState>(_rifts.Values.Where(r => RiftDamageDue(r, now, interval)));
            if (due.Count == 0) return;
            // Apply one tick after a delayed poll; never burst through missed ticks.
            foreach (var r in due) r.LastDamageMs = now;

            // 1. Damage players & companions in any active rift field
            foreach (var p in _state.Players.Values)
            {
                if (!p.Online || p.Character.Area != AreaKind.Dungeon) continue;
                var factor = GetRiftDamageFactor(p.Character.X, p.Character.Y, out var rift, due);
                if (factor <= 0 || rift == null) continue;

                if (AllowRiftTargetDamage(p, now, interval))
                {
                    // Trigger mystery skill 'rift-resonance' inside a large rift!
                    if (rift.Size >= cfg.Radius1SizeThreshold)
                    {
                        TryRevealMysterySkill(result, p, "large-rift");
                    }

                    // Passive Rift Ward reduction + active Stabilize Space tile shield
                    var wardLv = EffectiveSkillLevel(p.Character, "rift-ward");
                    var wardMul = 1.0 - Math.Min(0.70, wardLv * 0.12);
                    var tileKey = DungeonMap.Key(p.Character.X, p.Character.Y);
                    if (_stabilizeShieldUntilMs.TryGetValue(tileKey, out var shieldUntil) && shieldUntil > now)
                    {
                        wardMul *= 0.50;
                    }

                    var dmg = Math.Max(1, (int)Math.Round(p.Character.MaxHp * factor * wardMul));
                    var resisted = false;
                    if (!HasQuirkyStatus(p.Character, "rift-touched") &&
                        RiftOutmatched(rift, p.Character.Level, p.Character.Level))
                    {
                        var effective = GetRiftDamageFactor(p.Character.X, p.Character.Y, out _, due,
                            r => !RiftOutmatched(r, p.Character.Level, p.Character.Level));
                        if (effective <= 0)
                        {
                            resisted = true;
                            dmg = 0;
                        }
                        else
                        {
                            dmg = Math.Max(1, (int)Math.Round(p.Character.MaxHp * effective * wardMul));
                        }
                    }
                    if (resisted)
                    {
                        // The rift is too weak to harm this player.
                    }
                    else if (HasQuirkyStatus(p.Character, "rift-touched"))
                    {
                        p.Character.Hp = Math.Min(p.Character.MaxHp, p.Character.Hp + dmg);
                    }
                    else
                    {
                        p.Character.Hp = Math.Max(1, p.Character.Hp - dmg);
                        // Rift damage does not feed back into the rift accumulator.
                        RestoreGod(p);
                    }
                    var zh = Loc.IsChinese(Lang(p));
                    if (resisted)
                        result.Add(p.Name, RiftNoDamageMessage(p));
                    else
                    result.Add(p.Name, ColorMarkup.Wrap("map.rift", zh
                        ? $"空間裂縫的撕裂力量對你造成 {dmg} 點傷害！(HP {p.Character.Hp}/{p.Character.MaxHp})"
                        : $"The Spatial Rift tears at you for {dmg} damage! (HP {p.Character.Hp}/{p.Character.MaxHp})"));

                }

                foreach (var c in p.Companions)
                {
                    if (c.Area == AreaKind.Dungeon && c.Hp > 0)
                    {
                        var cf = GetRiftDamageFactor(c.X, c.Y, out _, due,
                            r => !RiftOutmatched(r, p.Character.Level, p.Character.Level));
                        if (cf > 0 && AllowRiftTargetDamage(c, now, interval)) c.Hp = Math.Max(0, c.Hp - Math.Max(1, (int)Math.Round(c.MaxHp * cf)));
                    }
                }
                p.Companions.RemoveAll(c => c.Hp <= 0);
            }

            // 2. Damage monsters & NPCs in any active rift field!
            for (var y = 0; y < Map.Height; y++)
            {
                for (var x = 0; x < Map.Width; x++)
                {
                    var dt = Map[x, y];
                    if (dt.Monsters.Count == 0 && dt.Npcs.Count == 0) continue;
                    var factor = GetRiftDamageFactor(x, y, out var strongest, due);
                    if (factor <= 0) continue;
                    foreach (var m in dt.Monsters.Concat(dt.Npcs))
                    {
                        var targetFactor = factor;
                        if (RiftOutmatched(strongest, SpawnLevel(m), SpawnPower(m)))
                        {
                            targetFactor = GetRiftDamageFactor(x, y, out _, due,
                                r => !RiftOutmatched(r, SpawnLevel(m), SpawnPower(m)));
                        }
                        if (targetFactor > 0 && AllowRiftTargetDamage(m, now, interval))
                            m.Hp = Math.Max(1, m.Hp - Math.Max(1, (int)Math.Round(m.MaxHp * targetFactor)));
                    }
                }
            }
        }

        private void HandleStabilizeSpace(CommandResult result, PlayerState player)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var lv = EffectiveSkillLevel(player.Character, "stabilize-space");
            if (lv <= 0)
            {
                result.Add(player.Name, zh ? "你尚未學會「穩定空間」。" : "You have not learned Stabilize Space.");
                result.Ok = false;
                return;
            }
            var now = _state.Clock.NowMs;
            if (player.SenseCooldowns.TryGetValue("stabilize-space", out var cd) && cd > now)
            {
                result.Add(player.Name, zh ? "穩定空間尚在冷卻中。" : "Stabilize Space is still cooling down.");
                result.Ok = false;
                return;
            }
            player.SenseCooldowns["stabilize-space"] = now + 35_000;
            var tileKey = DungeonMap.Key(player.Character.X, player.Character.Y);
            _stabilizeShieldUntilMs[tileKey] = now + 12_000;

            var calmed = false;
            if (player.Character.Area == AreaKind.Town)
            {
                var town = TownState(player.Character.TownRoom);
                town.ShieldUntilMs = now + 12_000;
                if (town.Rift != null)
                {
                    town.Rift.Size = Math.Max(0, town.Rift.Size - Math.Max(1, lv / 2));
                    calmed = true;
                    if (town.Rift.Size <= 0) town.Rift = null;
                }

                result.Add(player.Name, ColorMarkup.Wrap("positive", zh
                    ? (calmed ? "你施展穩定空間，附近的空間裂縫明顯收縮並庇護了此格盟友！" : "你施展穩定空間，為此格盟友張開了抗裂護幕。")
                    : (calmed ? "You cast Stabilize Space — nearby rifts shrink and allies on this tile are shielded!" : "You cast Stabilize Space, shielding allies on this tile.")));
                return;
            }

            foreach (var rift in _rifts.Values.ToList())
            {
                var d = Math.Abs(rift.CenterX - player.Character.X) + Math.Abs(rift.CenterY - player.Character.Y);
                if (d <= 2)
                {
                    rift.Size = Math.Max(0, rift.Size - Math.Max(1, lv / 2));
                    calmed = true;
                }
            }
            foreach (var k in _rifts.Where(kv => kv.Value.Size <= 0).Select(kv => kv.Key).ToList())
            {
                _rifts.Remove(k);
            }

            result.Add(player.Name, ColorMarkup.Wrap("positive", zh
                ? (calmed ? "你施展穩定空間，附近的空間裂縫明顯收縮並庇護了此格盟友！" : "你施展穩定空間，為此格盟友張開了抗裂護幕。")
                : (calmed ? "You cast Stabilize Space — nearby rifts shrink and allies on this tile are shielded!" : "You cast Stabilize Space, shielding allies on this tile.")));
        }
    }
}
