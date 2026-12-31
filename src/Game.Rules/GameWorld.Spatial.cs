using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private readonly Dictionary<string, long> _spatialCooldowns = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        private bool TryCastSpatial(CommandResult result, PlayerState player, string spellId, string targetArg)
        {
            var skill = EffectCatalog.SpatialSkills.Find(spellId);
            if (skill == null)
            {
                return false;
            }

            var lang = Lang(player);
            if (player.Character.Area != AreaKind.Dungeon)
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? "空間技能只能在地城中使用。" : "Spatial skills can only be cast in the dungeon.");
                result.Ok = false;
                return true;
            }

            if (!EffectCatalog.SpatialSkills.CanUse(skill, player.Character.ClassId))
            {
                result.Add(player.Name, Loc.IsChinese(lang)
                    ? $"你的職業無法施放 {skill.Zh}。"
                    : $"Your class cannot cast {skill.En}.");
                result.Ok = false;
                return true;
            }

            var now = _state.Clock.NowMs;
            var cdKey = player.Name + ":" + skill.Id;
            if (_spatialCooldowns.TryGetValue(cdKey, out var readyAt) && now < readyAt)
            {
                var waitSec = Math.Max(1, (int)Math.Ceiling((readyAt - now) / 1000.0));
                result.Add(player.Name, Loc.IsChinese(lang) ? $"{skill.Zh} 冷卻中（尚餘 {waitSec} 秒）。" : $"{skill.En} is on cooldown ({waitSec}s left).");
                result.Ok = false;
                return true;
            }

            if (player.Character.Mana < skill.ManaCost)
            {
                result.Add(player.Name, Loc.T(lang, "error.noMana"));
                result.Ok = false;
                return true;
            }

            // Recall special case
            if (string.Equals(skill.Effect, "recall", StringComparison.OrdinalIgnoreCase))
            {
                DungeonTile? markTile = null;
                for (var y = 0; y < Map.Height && markTile == null; y++)
                {
                    for (var x = 0; x < Map.Width; x++)
                    {
                        var t = Map[x, y];
                        if (t.TileEffects.Any(e => string.Equals(e.SkillId, "teleport-mark", StringComparison.OrdinalIgnoreCase) &&
                                                   string.Equals(e.Caster, player.Name, StringComparison.OrdinalIgnoreCase) &&
                                                   e.ExpiresAtMs > now))
                        {
                            markTile = t;
                            break;
                        }
                    }
                }

                if (markTile == null)
                {
                    result.Add(player.Name, Loc.IsChinese(lang) ? "你沒有啟用中的傳送印記。" : "You have no active Teleport Mark.");
                    result.Ok = false;
                    return true;
                }

                player.Character.Mana -= skill.ManaCost;
                _spatialCooldowns[cdKey] = now + skill.CooldownMs;
                player.Character.X = markTile.X;
                player.Character.Y = markTile.Y;
                result.Add(player.Name, Loc.IsChinese(lang)
                    ? $"你施放了 {skill.Zh}，瞬移回 ({markTile.X},{markTile.Y})！"
                    : $"You cast {skill.En} and blink back to ({markTile.X},{markTile.Y})!");
                return true;
            }

            // Resolve target tile: here | <direction> | <x> <y>
            var tx = player.Character.X;
            var ty = player.Character.Y;
            var arg = (targetArg ?? "").Trim();
            if (!string.IsNullOrEmpty(arg) && !string.Equals(arg, "here", StringComparison.OrdinalIgnoreCase))
            {
                var parts = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && int.TryParse(parts[0], out var px) && int.TryParse(parts[1], out var py))
                {
                    tx = px;
                    ty = py;
                }
                else if (TryParseSpatialDir(parts[0], out var dx, out var dy))
                {
                    tx += dx;
                    ty += dy;
                }
                else
                {
                    result.Add(player.Name, Loc.IsChinese(lang) ? "用法：cast <技能> here|<方向>|<x> <y>" : "Usage: cast <skill> here|<direction>|<x> <y>");
                    result.Ok = false;
                    return true;
                }
            }

            if (tx < 0 || ty < 0 || tx >= Map.Width || ty >= Map.Height || Map[tx, ty].Kind == TileKind.Wall)
            {
                result.Add(player.Name, Loc.T(lang, "error.wall"));
                result.Ok = false;
                return true;
            }

            var dist = Math.Max(Math.Abs(tx - player.Character.X), Math.Abs(ty - player.Character.Y));
            if (dist > skill.Range)
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? $"目標超出射程（最大距離 {skill.Range}）。" : $"Target is out of range (max range {skill.Range}).");
                result.Ok = false;
                return true;
            }

            var tile = Map[tx, ty];
            if (!skill.Stackable && tile.TileEffects.Any(e => e.ExpiresAtMs > now))
            {
                tile.TileEffects.RemoveAll(e => string.Equals(e.SkillId, skill.Id, StringComparison.OrdinalIgnoreCase));
            }

            var active = new ActiveTileEffect
            {
                SkillId = skill.Id,
                Caster = player.Name,
                CasterLevel = Math.Max(1, player.Character.Level),
                CasterAttack = Math.Max(1, player.Character.TotalAtk),
                CreatedAtMs = now,
                ExpiresAtMs = now + Math.Max(1000, skill.DurationMs),
                LastTickMs = now
            };

            // Link Paired Portal if caster already has one
            if (string.Equals(skill.Effect, "portal", StringComparison.OrdinalIgnoreCase))
            {
                for (var y = 0; y < Map.Height; y++)
                {
                    for (var x = 0; x < Map.Width; x++)
                    {
                        var other = Map[x, y].TileEffects.FirstOrDefault(e =>
                            string.Equals(e.SkillId, skill.Id, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(e.Caster, player.Name, StringComparison.OrdinalIgnoreCase) &&
                            e.ExpiresAtMs > now && (x != tx || y != ty));
                        if (other != null)
                        {
                            other.LinkedX = tx;
                            other.LinkedY = ty;
                            active.LinkedX = x;
                            active.LinkedY = y;
                            break;
                        }
                    }
                }
            }

            tile.TileEffects.Add(active);
            player.Character.Mana -= skill.ManaCost;
            _spatialCooldowns[cdKey] = now + skill.CooldownMs;

            // Immediate Echo Bell reveal
            if (string.Equals(skill.Effect, "reveal", StringComparison.OrdinalIgnoreCase))
            {
                RevealNearby(player, tx, ty);
            }

            var sName = Loc.IsChinese(lang) ? skill.Zh : skill.En;
            result.Add(player.Name, Loc.IsChinese(lang)
                ? $"你在 ({tx},{ty}) 施放了 {sName}！"
                : $"You cast {sName} on ({tx},{ty})!");
            return true;
        }

        private void RevealNearby(PlayerState caster, int cx, int cy)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    var nx = cx + dx;
                    var ny = cy + dy;
                    if (nx < 0 || ny < 0 || nx >= Map.Width || ny >= Map.Height) continue;
                    var t = Map[nx, ny];
                    foreach (var m in t.Monsters)
                        foreach (var mod in m.Modifiers) mod.Revealed = true;
                    foreach (var ch in t.Chests)
                        foreach (var mod in ch.Modifiers) mod.Revealed = true;
                    var sps = Content.World?.SecretPassages;
                    if (sps != null)
                    {
                        foreach (var s in sps)
                        {
                            if (s != null && s.X == nx && s.Y == ny) GrantSecretDiscovery(caster, s);
                        }
                    }
                }
            }
        }

        private void TickTileEffects(CommandResult result)
        {
            var now = _state.Clock.NowMs;
            for (var y = 0; y < Map.Height; y++)
            {
                for (var x = 0; x < Map.Width; x++)
                {
                    var tile = Map[x, y];
                    if (tile.TileEffects == null || tile.TileEffects.Count == 0) continue;

                    tile.TileEffects.RemoveAll(e => e == null || now >= e.ExpiresAtMs);
                    foreach (var eff in tile.TileEffects.ToList())
                    {
                        if (now - eff.LastTickMs < 1000) continue;
                        eff.LastTickMs = now;
                        var def = EffectCatalog.SpatialSkills.Find(eff.SkillId);
                        if (def == null) continue;

                        if (def.Effect == "burn" || def.Effect == "consecrate")
                        {
                            var baseDmg = Math.Max(1, (int)Math.Round(def.Magnitude));
                            foreach (var m in tile.Monsters.ToList())
                            {
                                var dmg = def.Effect == "consecrate" && m.TemplateId.Contains("skeleton", StringComparison.OrdinalIgnoreCase)
                                    ? baseDmg * 2 : baseDmg;
                                var monsterBefore = m.Hp;
                                if (SpatialOutmatchedBySpawn(eff, m))
                                {
                                    var caster = Find(eff.Caster);
                                    if (caster != null && caster.Online && caster.Character.Area == AreaKind.Dungeon &&
                                        Math.Abs(caster.Character.X - x) <= 2 && Math.Abs(caster.Character.Y - y) <= 2)
                                    {
                                        var lang = Lang(caster);
                                        result.Add(caster.Name, Loc.F(lang, "battle.outmatched.self", caster.Name, SpawnLabel(m, lang)));
                                    }
                                    continue;
                                }
                                m.Hp = Math.Max(0, m.Hp - dmg);
                                RecordEnvironmentDamage(result, x, y, Math.Max(0, monsterBefore - m.Hp), eff.Caster);
                            }
                            if (def.FriendlyFire)
                            {
                                foreach (var p in _state.Players.Values.Where(p => p.Online && p.Character.Area == AreaKind.Dungeon && p.Character.X == x && p.Character.Y == y))
                                {
                                    if (SpatialOutmatchedByPlayer(eff, p))
                                    {
                                        var lang = Lang(p);
                                        var caster = Find(eff.Caster);
                                        var casterName = caster != null ? EntityLabel.Player(caster.Name) : eff.Caster;
                                        result.Add(p.Name, Loc.F(lang, "battle.outmatched.target", casterName));
                                        continue;
                                    }
                                    p.Character.Hp = Math.Max(1, p.Character.Hp - baseDmg);
                                    AfterPlayerDamage(result, p, baseDmg, caster: eff.Caster);
                                }
                            }
                        }
                        else if (def.Effect == "sanctuary")
                        {
                            var heal = Math.Max(1, (int)Math.Round(def.Magnitude));
                            foreach (var p in _state.Players.Values.Where(p => p.Online && p.Character.Area == AreaKind.Dungeon && p.Character.X == x && p.Character.Y == y))
                            {
                                p.Character.Hp = Math.Min(p.Character.MaxHp, p.Character.Hp + heal);
                            }
                        }
                        else if (def.Effect == "pull")
                        {
                            // Pull 1 monster from an adjacent tile into (x,y), respecting the 4-per-tile limit
                            if (tile.Monsters.Count < 4)
                            {
                                var pulled = false;
                                int[] dxs = { 1, -1, 0, 0 };
                                int[] dys = { 0, 0, 1, -1 };
                                for (var k = 0; k < 4 && !pulled; k++)
                                {
                                    var nx = x + dxs[k];
                                    var ny = y + dys[k];
                                    if (nx < 0 || ny < 0 || nx >= Map.Width || ny >= Map.Height) continue;
                                    var adj = Map[nx, ny];
                                    if (adj.Monsters.Count > 0)
                                    {
                                        var mon = adj.Monsters[0];
                                        adj.Monsters.RemoveAt(0);
                                        tile.Monsters.Add(mon);
                                        pulled = true;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        private bool IsTileBlockedByWall(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Map.Width || y >= Map.Height) return false;
            var now = _state.Clock.NowMs;
            return Map[x, y].TileEffects.Any(e => e.ExpiresAtMs > now && string.Equals(e.SkillId, "stone-wall", StringComparison.OrdinalIgnoreCase));
        }

        private void TriggerTileEntryEffects(CommandResult result, PlayerState player, DungeonTile tile)
        {
            var now = _state.Clock.NowMs;
            var trap = tile.TileEffects.FirstOrDefault(e =>
                e.ExpiresAtMs > now &&
                string.Equals(e.SkillId, "trap-rune", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(e.Caster, player.Name, StringComparison.OrdinalIgnoreCase));
            if (trap != null)
            {
                var def = EffectCatalog.SpatialSkills.Find(trap.SkillId);
                var dmg = def != null ? Math.Max(1, (int)Math.Round(def.Magnitude)) : 10;
                if (SpatialOutmatchedByPlayer(trap, player))
                {
                    tile.TileEffects.Remove(trap);
                    var viewerLang = Lang(player);
                    result.Add(player.Name, Loc.F(viewerLang, "battle.outmatched.target", EntityLabel.Player(trap.Caster)));
                    return;
                }
                player.Character.Hp = Math.Max(1, player.Character.Hp - dmg);
                AfterPlayerDamage(result, player, dmg, caster: trap.Caster);
                tile.TileEffects.Remove(trap);
                var lang = Lang(player);
                result.Add(player.Name, ColorMarkup.Wrap("negative", Loc.IsChinese(lang)
                    ? $"你踩中了陷阱符文，受到 {dmg} 點傷害！"
                    : $"You trigger a Trap Rune for {dmg} damage!"));
            }
        }

        private string FormatTileEffectLines(DungeonTile tile, string lang)
        {
            if (tile.TileEffects == null || tile.TileEffects.Count == 0) return "";
            var now = _state.Clock.NowMs;
            var sb = new StringBuilder();
            foreach (var eff in tile.TileEffects)
            {
                if (now >= eff.ExpiresAtMs) continue;
                var def = EffectCatalog.SpatialSkills.Find(eff.SkillId);
                if (def == null) continue;
                var line = Loc.IsChinese(lang) ? $"{def.TileLineZh} ({def.Zh})" : $"{def.TileLineEn} ({def.En})";
                sb.AppendLine(ColorMarkup.Wrap(def.Color, line));
            }
            return sb.ToString();
        }

        private static bool TryParseSpatialDir(string word, out int dx, out int dy)
        {
            dx = 0; dy = 0;
            switch ((word ?? "").Trim().ToLowerInvariant())
            {
                case "n": case "north": dy = -1; return true;
                case "s": case "south": dy = 1; return true;
                case "e": case "east": dx = 1; return true;
                case "w": case "west": dx = -1; return true;
                case "ne": case "northeast": dx = 1; dy = -1; return true;
                case "nw": case "northwest": dx = -1; dy = -1; return true;
                case "se": case "southeast": dx = 1; dy = 1; return true;
                case "sw": case "southwest": dx = -1; dy = 1; return true;
                default: return false;
            }
        }
    }
}
