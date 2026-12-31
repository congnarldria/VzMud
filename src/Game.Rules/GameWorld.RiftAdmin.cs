using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private sealed class RiftContributorSample
        {
            public long AtMs;
            public string Id = "";
            public string En = "";
            public string Zh = "";
            public bool Environment;
            public int Damage;
            public int Power;
        }

        private readonly Dictionary<string, List<RiftContributorSample>> _riftContributors =
            new Dictionary<string, List<RiftContributorSample>>(StringComparer.Ordinal);

        private int GetRiftThreshold(int x, int y, SpatialRiftConfig cfg)
        {
            var value = (long)cfg.BaseOverloadThreshold + (long)Map[x, y].Depth * cfg.PerDepthThreshold;
            return (int)Math.Max(1L, Math.Min((long)int.MaxValue, value));
        }

        private void RecordEnvironmentDamage(CommandResult result, int x, int y, int damage, string? caster)
        {
            var p = string.IsNullOrEmpty(caster) ? null : Find(caster!);
            if (p != null)
            {
                RecordAttributedDamage(result, x, y, damage, "player:" + p.Name, p.Name, p.Name);
            }
            else
            {
                RecordAttributedDamage(result, x, y, damage, "environment", "", "", true);
            }
        }

        private void RecordAttributedDamage(CommandResult result, int x, int y, int damage,
            string id, string en, string zh, bool environment = false)
        {
            if (damage <= 0 || !Map.InBounds(x, y)) return;

            var cfg = _state.Content.World?.SpatialRift ?? new SpatialRiftConfig();
            var now = _state.Clock.NowMs;
            var key = DungeonMap.Key(x, y);
            if (!_riftContributors.TryGetValue(key, out var list))
            {
                list = new List<RiftContributorSample>();
                _riftContributors[key] = list;
            }

            list.RemoveAll(s => s.AtMs < now - cfg.RollingWindowMs);
            var power = ContributorPower(id);
            list.Add(new RiftContributorSample
            {
                AtMs = now, Id = id, En = en, Zh = zh, Environment = environment, Damage = damage,
                Power = power
            });
            _attributedRiftPower = power;
            try
            {
                RecordTileDamage(result, x, y, damage);
            }
            finally
            {
                _attributedRiftPower = 0;
            }
        }

        private void AppendRiftContributors(StringBuilder sb, int x, int y, long cutoff, string lang)
        {
            if (!_riftContributors.TryGetValue(DungeonMap.Key(x, y), out var list)) return;
            var groups = list.Where(s => s.AtMs >= cutoff)
                .GroupBy(s => s.Id)
                .Select(g => new { First = g.First(), Damage = g.Sum(s => (long)s.Damage), Hits = g.Count() })
                .OrderByDescending(g => g.Damage)
                .ToList();
            if (groups.Count == 0) return;

            sb.AppendLine();
            sb.Append(Loc.T(lang, "debug.riftinfo.contributors"));
            foreach (var g in groups)
            {
                var name = g.First.Environment
                    ? Loc.T(lang, "debug.riftinfo.environment")
                    : (Loc.IsChinese(lang) ? g.First.Zh : g.First.En);
                sb.AppendLine();
                sb.Append(Loc.F(lang, "debug.riftinfo.contributor", name, g.Damage, g.Hits));
            }
        }

        private void HandleAdminSpawn(CommandResult result, PlayerState player, string argument)
        {
            if (!RequireAdmin(result, player)) return;
            var lang = Lang(player);
            void Fail(string key, params object[] args)
            {
                result.Add(player.Name, Loc.F(lang, key, args));
                result.Ok = false;
            }

            var args = argument.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (args.Length < 1 || args.Length > 2)
            {
                Fail("debug.spawn.usage");
                return;
            }

            var c = player.Character;
            if (c.Area != AreaKind.Town && (c.Area != AreaKind.Dungeon || !Map.InBounds(c.X, c.Y)))
            {
                Fail("debug.spawn.town");
                return;
            }

            var template = _state.Content.FindTemplate(args[0]);
            if (template == null || !template.IsMonster)
            {
                var ids = _state.Content.Templates.Where(t => t.IsMonster).Select(t => t.Id);
                Fail("debug.spawn.unknown", args[0], string.Join(", ", ids));
                return;
            }

            var inTown = c.Area == AreaKind.Town;
            var tile = inTown ? TownState(c.TownRoom).Tile : Map[c.X, c.Y];
            var level = Math.Max(1, Math.Min(99, tile.Depth));
            if (args.Length == 2 &&
                (!int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out level) || level < 1 || level > 99))
            {
                Fail("debug.spawn.level");
                return;
            }

            if (player.BattleId != null || _state.Battles.Values.Any(b =>
                    !b.IsArena && b.Phase != BattlePhase.Ended &&
                    (inTown ? b.TownLocation == c.TownRoom :
                        b.TownLocation == null && b.TileX == c.X && b.TileY == c.Y)))
            {
                Fail("debug.spawn.battle");
                return;
            }

            const int maxMonsters = 4;
            if (tile.Monsters.Count >= maxMonsters)
            {
                Fail("debug.spawn.full", maxMonsters);
                return;
            }

            var monster = _state.Content.Spawn(new NpcPlacement
            {
                TemplateId = template.Id,
                MapId = inTown ? MapIds.Town : MapIds.Dungeon(1),
                X = inTown ? 0 : c.X,
                Y = inTown ? 0 : c.Y
            }, level);

            // Admin test monsters are not persistent placements and do not respawn.
            monster.PlacementId = "";
            monster.Level = level;
            monster.Depth = Math.Max(1, tile.Depth);
            if (level > 1)
            {
                monster.MaxHp = monster.MaxHp + 25 * (level - 1);
                monster.Hp = monster.MaxHp;
                monster.Atk += (int)Math.Round(0.09 * (level * level - 1));
                monster.Def += (level - 1) / 3;
            }

            if (inTown)
            {
                // Separate town storage keeps these one-off monsters out of dungeon wandering and respawns.
                monster.Aggressive = false;
            }

            tile.Monsters.Add(monster);
            var localized = Loc.MonsterName(lang, template.Id);
            if (localized == template.Id)
            {
                localized = Loc.IsChinese(lang) && !string.IsNullOrWhiteSpace(template.Zh) ? template.Zh : template.Name;
            }

            if (inTown)
            {
                result.Add(player.Name, ColorMarkup.Wrap("system", Loc.F(lang, "debug.spawn.townOk",
                    localized, template.Id, level, TownName(player, c.TownRoom), monster.Hp, monster.Atk, monster.Def)));
                return;
            }

            result.Add(player.Name, ColorMarkup.Wrap("system", Loc.F(lang, "debug.spawn.ok",
                localized, template.Id, level, c.X, c.Y, monster.Hp, monster.Atk, monster.Def)));
        }
    }
}
