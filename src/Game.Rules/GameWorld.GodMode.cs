using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        // Runtime-only admin testing state. Resets when the server restarts.
        private readonly HashSet<string> _godModePlayers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private bool IsGod(PlayerState? player)
        {
            return player != null && _godModePlayers.Contains(player.Name) && IsAdmin(player);
        }

        private PlayerState? GodOwner(BattleUnit? unit)
        {
            if (unit == null || unit.IsMonster || unit.OwnerPlayerName == null || _godModePlayers.Count == 0)
            {
                return null;
            }

            var player = Find(unit.OwnerPlayerName);
            return IsGod(player) ? player : null;
        }

        private bool IsGodUnit(BattleUnit? unit)
        {
            return GodOwner(unit) != null;
        }

        private void RestoreGodUnit(BattleUnit? unit)
        {
            var player = GodOwner(unit);
            if (player == null)
            {
                return;
            }

            var full = Math.Max(1, player.Character.MaxHp + player.Character.GearHpBonus);
            unit!.MaxHp = full;
            unit.Hp = full;
            player.Character.Hp = full;
        }

        private void RestoreGod(PlayerState? player)
        {
            if (!IsGod(player))
            {
                return;
            }

            player!.Character.Hp = Math.Max(1, player.Character.MaxHp + player.Character.GearHpBonus);
            if (player.BattleId != null && _state.Battles.TryGetValue(player.BattleId, out var battle))
            {
                foreach (var unit in battle.Units)
                {
                    if (!unit.IsMonster && unit.OwnerPlayerName != null &&
                        string.Equals(unit.OwnerPlayerName, player.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        RestoreGodUnit(unit);
                    }
                }
            }
        }

        private void RestoreBattleGods(BattleState battle)
        {
            if (_godModePlayers.Count == 0) return;
            foreach (var unit in battle.Units)
            {
                RestoreGodUnit(unit);
            }
        }

        private void RestoreAllGods()
        {
            if (_godModePlayers.Count == 0) return;
            foreach (var name in _godModePlayers)
            {
                RestoreGod(Find(name));
            }
        }

        private void RecordBattleDamage(CommandResult result, BattleState battle, int damage, BattleUnit source)
        {
            if (!battle.IsArena && damage > 0)
            {
                if (battle.TownLocation.HasValue)
                {
                    RecordTownBattleDamage(result, battle, damage, source);
                    return;
                }

                if (source.OwnerPlayerName != null && !source.IsMonster)
                {
                    var p = Find(source.OwnerPlayerName);
                    RecordAttributedDamage(result, battle.TileX, battle.TileY, damage,
                        "player:" + source.OwnerPlayerName,
                        p != null ? p.Name : source.OwnerPlayerName,
                        p != null ? p.Name : source.OwnerPlayerName);
                }
                else
                {
                    RecordAttributedDamage(result, battle.TileX, battle.TileY, damage,
                        "battle:" + battle.Id + ":" + source.Id,
                        ColorMarkup.Strip(BattleEngine.Display(source, "en")),
                        ColorMarkup.Strip(BattleEngine.Display(source, "zh-TW")));
                }
            }
        }

        private void AfterPlayerDamage(CommandResult result, PlayerState player, int damage, bool affectsRift = true,
            string? caster = null)
        {
            if (affectsRift && damage > 0 && player.Character.Area == AreaKind.Dungeon)
            {
                RecordEnvironmentDamage(result, player.Character.X, player.Character.Y, damage, caster);
            }

            RestoreGod(player);
        }

        private bool TryHandleAdminDebugCommand(CommandResult result, PlayerState player, string trimmed)
        {
            var parts = trimmed.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return false;

            var god = string.Equals(parts[0], "godmode", StringComparison.OrdinalIgnoreCase);
            var info = string.Equals(parts[0], "riftinfo", StringComparison.OrdinalIgnoreCase);
            var spawn = string.Equals(parts[0], "spawn", StringComparison.OrdinalIgnoreCase);
            if (!god && !info && !spawn) return false;

            if (!RequireAdmin(result, player)) return true;
            var argument = parts.Length > 1 ? parts[1].Trim().ToLowerInvariant() : "";
            if (spawn)
            {
                HandleAdminSpawn(result, player, argument);
            }
            else if (god)
            {
                HandleGodMode(result, player, argument);
            }
            else if (argument.Length > 0)
            {
                result.Add(player.Name, Loc.T(Lang(player), "debug.riftinfo.usage"));
                result.Ok = false;
            }
            else
            {
                HandleRiftInfo(result, player);
            }

            return true;
        }

        private void HandleGodMode(CommandResult result, PlayerState player, string argument)
        {
            var lang = Lang(player);
            var enabled = IsGod(player);
            switch (argument)
            {
                case "":
                    enabled = !enabled;
                    break;
                case "on":
                    enabled = true;
                    break;
                case "off":
                    enabled = false;
                    break;
                case "status":
                    break;
                default:
                    result.Add(player.Name, Loc.F(lang, "debug.god.usage",
                        Loc.T(lang, enabled ? "debug.god.on" : "debug.god.off")));
                    result.Ok = false;
                    return;
            }

            if (enabled)
            {
                _godModePlayers.Add(player.Name);
                RestoreGod(player);
            }
            else
            {
                _godModePlayers.Remove(player.Name);
            }

            var message = Loc.T(lang, enabled ? "debug.god.on" : "debug.god.off");
            result.Add(player.Name, enabled ? ColorMarkup.Wrap("anomalySkill", message) : message);
        }

        private void HandleRiftInfo(CommandResult result, PlayerState player)
        {
            var lang = Lang(player);
            var c = player.Character;
            if (c.Area == AreaKind.Town)
            {
                HandleTownRiftInfo(result, player);
                return;
            }

            if (c.Area != AreaKind.Dungeon || !Map.InBounds(c.X, c.Y))
            {
                result.Add(player.Name, Loc.T(lang, "debug.riftinfo.town"));
                result.Ok = false;
                return;
            }

            var cfg = _state.Content.World?.SpatialRift ?? new SpatialRiftConfig();
            var now = _state.Clock.NowMs;
            var cutoff = now - cfg.RollingWindowMs;
            var total = _tileDamageLog.TryGetValue(DungeonMap.Key(c.X, c.Y), out var samples)
                ? samples.Where(s => s.AtMs >= cutoff).Sum(s => (long)s.Amount)
                : 0;
            var depth = Map[c.X, c.Y].Depth;
            var threshold = GetRiftThreshold(c.X, c.Y, cfg);

            var sb = new StringBuilder();
            sb.Append(Loc.F(lang, "debug.riftinfo.summary", c.X, c.Y, depth, total, threshold, cfg.RollingWindowMs / 1000.0));
            sb.AppendLine();
            sb.Append(Loc.F(lang, "debug.riftinfo.threshold", threshold, Math.Max(0L, threshold - total),
                cfg.BaseOverloadThreshold, cfg.PerDepthThreshold));
            AppendRiftContributors(sb, c.X, c.Y, cutoff, lang);
            var count = 0;
            foreach (var rift in _rifts.Values
                .OrderBy(r => Math.Abs(r.CenterX - c.X) + Math.Abs(r.CenterY - c.Y)))
            {
                if (rift.ExpiresAtMs <= now || rift.Size <= 0) continue;
                var radius = rift.Radius(cfg);
                var distance = Math.Abs(rift.CenterX - c.X) + Math.Abs(rift.CenterY - c.Y);
                if (distance > radius) continue;
                sb.AppendLine();
                sb.Append(Loc.F(lang, "debug.riftinfo.active", rift.CenterX, rift.CenterY, rift.Size, radius, distance));
                count++;
            }

            if (count == 0)
            {
                sb.AppendLine();
                sb.Append(Loc.T(lang, "debug.riftinfo.none"));
            }

            result.Add(player.Name, ColorMarkup.Wrap("map.rift", sb.ToString()));
        }

        private string GodTag(PlayerState player, string lang)
        {
            return IsGod(player) ? ColorMarkup.Wrap("anomalySkill", Loc.T(lang, "debug.god.tag")) : "";
        }

        private string RenderPlayerScore(PlayerState player)
        {
            var lang = Lang(player);
            return TextRenderer.Status(player.Character, player.Character.Mode, lang, GodTag(player, lang));
        }
    }
}
