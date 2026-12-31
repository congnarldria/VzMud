using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private readonly Dictionary<string, PlayerGuild> _guilds = new Dictionary<string, PlayerGuild>(StringComparer.OrdinalIgnoreCase);

        // =====================================================================
        // Affiliations (Faction / Nation / Guild) + Profile / Finger + Describe
        // (NEVER shown in room lists or name tags — only in profile!)
        // =====================================================================

        private void HandleDescribe(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            var bio = (arg ?? "").Trim();
            if (bio.Length > 200) bio = bio.Substring(0, 200);
            player.Character.Bio = bio;
            result.Add(player.Name, Loc.IsChinese(lang)
                ? (string.IsNullOrEmpty(bio) ? "已清除你的個人簡介。" : $"已更新個人簡介：{bio}")
                : (string.IsNullOrEmpty(bio) ? "Profile bio cleared." : $"Profile bio updated: {bio}"));
        }

        private void HandleProfile(CommandResult result, PlayerState viewer, string arg)
        {
            var lang = Lang(viewer);
            var zh = Loc.IsChinese(lang);
            var targetName = string.IsNullOrWhiteSpace(arg) ? viewer.Name : arg.Trim();

            // Works from anywhere for any known player (online or offline in _state.Players)
            var target = _state.Players.Values.FirstOrDefault(p =>
                string.Equals(p.Name, targetName, StringComparison.OrdinalIgnoreCase));
            if (target == null)
            {
                result.Add(viewer.Name, zh ? $"找不到玩家「{targetName}」的檔案。" : $"No profile found for '{targetName}'.");
                result.Ok = false;
                return;
            }

            var ch = target.Character;
            var cls = _state.Content.Classes?.Classes.FirstOrDefault(c => string.Equals(c.Id, ch.ClassId, StringComparison.OrdinalIgnoreCase));
            var clsName = cls != null ? (zh ? cls.Zh : cls.En) : ch.ClassId;

            var factionDef = _state.Content.World?.Factions?.FirstOrDefault(f => string.Equals(f.Id, ch.FactionId, StringComparison.OrdinalIgnoreCase));
            var nationDef = _state.Content.World?.Nations?.FirstOrDefault(n => string.Equals(n.Id, ch.NationId, StringComparison.OrdinalIgnoreCase));
            var factionLabel = factionDef != null ? (zh ? factionDef.Zh : factionDef.En) : (zh ? "無" : "None");
            var nationLabel = nationDef != null ? (zh ? nationDef.Zh : nationDef.En) : (zh ? "無" : "None");
            var guildLabel = !string.IsNullOrWhiteSpace(ch.GuildId) && _guilds.TryGetValue(ch.GuildId, out var g) ? g.Name : (zh ? "無" : "None");

            var sb = new StringBuilder();
            sb.AppendLine(ColorMarkup.Wrap("title", zh ? $"=== 玩家檔案：{ch.Name} ===" : $"=== Profile: {ch.Name} ==="));
            if (!string.IsNullOrWhiteSpace(ch.Title))
                sb.AppendLine((zh ? "稱號：" : "Title: ") + ch.Title);
            sb.AppendLine((zh ? $"職業：{clsName}  等級：{ch.Level}" : $"Class: {clsName}  Level: {ch.Level}"));
            sb.AppendLine((zh ? $"陣營：{factionLabel}  公會：{guildLabel}  國家：{nationLabel}" : $"Faction: {factionLabel}  Guild: {guildLabel}  Nation: {nationLabel}"));
            if (!string.IsNullOrWhiteSpace(ch.Bio))
                sb.AppendLine((zh ? "簡介：" : "Bio: ") + ch.Bio);
            var status = target.Online
                ? (target.IsLinkDead ? (zh ? "斷線中" : "Linkdead") : (zh ? "在線" : "Online"))
                : (zh ? "離線" : "Offline");
            sb.Append((zh ? "狀態：" : "Status: ") + status);
            // Explicitly NO HP, NO location, NO raw stats!
            result.Add(viewer.Name, sb.ToString());
        }

        private void HandleAffiliation(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var parts = (arg ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return;
            var kind = parts[0].ToLowerInvariant(); // "faction" or "nation"
            var defs = kind == "faction" ? _state.Content.World?.Factions : _state.Content.World?.Nations;
            if (defs == null || defs.Count == 0)
            {
                result.Add(player.Name, zh ? "目前沒有可加入的組織。" : "No affiliations available.");
                result.Ok = false;
                return;
            }

            if (parts.Length == 1 || parts[1].Equals("list", StringComparison.OrdinalIgnoreCase))
            {
                var lines = defs.Select(d => $"{d.Id}: {(zh ? d.Zh : d.En)} — {(zh ? d.DescZh : d.DescEn)}");
                result.Add(player.Name, string.Join("\n", lines));
                return;
            }

            if (parts[1].Equals("leave", StringComparison.OrdinalIgnoreCase))
            {
                if (kind == "faction") player.Character.FactionId = "";
                else player.Character.NationId = "";
                result.Add(player.Name, zh ? $"你已退出{(kind == "faction" ? "陣營" : "國家")}。" : $"You have left your {kind}.");
                return;
            }

            if (player.Character.Area != AreaKind.Town)
            {
                result.Add(player.Name, zh ? "請回到城鎮找對應特使加入組織。" : "Return to town to speak with the envoy to join.");
                result.Ok = false;
                return;
            }

            var targetId = parts[1].Equals("join", StringComparison.OrdinalIgnoreCase) && parts.Length >= 3 ? parts[2] : parts[1];
            var def = defs.FirstOrDefault(d =>
                string.Equals(d.Id, targetId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(d.En, targetId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(d.Zh, targetId, StringComparison.OrdinalIgnoreCase));
            if (def == null)
            {
                result.Add(player.Name, zh ? $"找不到該{(kind == "faction" ? "陣營" : "國家")}：{targetId}" : $"Unknown {kind}: {targetId}");
                result.Ok = false;
                return;
            }

            if (kind == "faction") player.Character.FactionId = def.Id;
            else player.Character.NationId = def.Id;
            result.Add(player.Name, zh
                ? $"你已加入{(kind == "faction" ? "陣營" : "國家")}「{def.Zh}」。"
                : $"You have joined the {kind} '{def.En}'.");
        }

        private void HandleGuild(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var parts = (arg ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                if (string.IsNullOrWhiteSpace(player.Character.GuildId) || !_guilds.TryGetValue(player.Character.GuildId, out var cur))
                {
                    result.Add(player.Name, zh ? "你目前沒有加入任何公會。用法：guild create <名稱> | invite <玩家> | join <名稱> | leave | disband" : "You are not in a guild. Usage: guild create <name> | invite <player> | join <name> | leave | disband");
                    return;
                }
                result.Add(player.Name, zh
                    ? $"公會：{cur.Name}（會長：{cur.LeaderName}，成員 {cur.Members.Count} 人：{string.Join("、", cur.Members)}）"
                    : $"Guild: {cur.Name} (Leader: {cur.LeaderName}, Members ({cur.Members.Count}): {string.Join(", ", cur.Members)})");
                return;
            }

            var sub = parts[0].ToLowerInvariant();
            var rest = parts.Length > 1 ? string.Join(" ", parts.Skip(1)).Trim() : "";

            if (sub == "create")
            {
                if (!string.IsNullOrWhiteSpace(player.Character.GuildId))
                {
                    result.Add(player.Name, zh ? "你已經在一個公會中了。" : "You are already in a guild.");
                    result.Ok = false;
                    return;
                }
                if (string.IsNullOrWhiteSpace(rest))
                {
                    result.Add(player.Name, zh ? "請指定公會名稱。" : "Specify a guild name.");
                    result.Ok = false;
                    return;
                }
                var id = rest.ToLowerInvariant().Replace(' ', '-');
                if (_guilds.ContainsKey(id))
                {
                    result.Add(player.Name, zh ? "該公會名稱已存在。" : "A guild with that name already exists.");
                    result.Ok = false;
                    return;
                }
                var g = new PlayerGuild { Id = id, Name = rest, LeaderName = player.Name };
                g.Members.Add(player.Name);
                _guilds[id] = g;
                player.Character.GuildId = id;
                result.Add(player.Name, zh ? $"已創立公會「{g.Name}」！" : $"Created guild '{g.Name}'!");
                return;
            }

            if (sub == "invite")
            {
                if (string.IsNullOrWhiteSpace(player.Character.GuildId) || !_guilds.TryGetValue(player.Character.GuildId, out var g))
                {
                    result.Add(player.Name, zh ? "你不在任何公會中。" : "You are not in a guild.");
                    result.Ok = false;
                    return;
                }
                if (!string.Equals(g.LeaderName, player.Name, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(player.Name, zh ? "只有會長可以邀請新成員。" : "Only the guild leader can invite members.");
                    result.Ok = false;
                    return;
                }
                var target = Find(rest);
                if (target == null)
                {
                    result.Add(player.Name, zh ? $"找不到玩家 {rest}。" : $"Player '{rest}' not found.");
                    result.Ok = false;
                    return;
                }
                if (!g.PendingInvites.Contains(target.Name, StringComparer.OrdinalIgnoreCase))
                    g.PendingInvites.Add(target.Name);
                result.Add(player.Name, zh ? $"已邀請 {target.Name} 加入公會「{g.Name}」。" : $"Invited {target.Name} to guild '{g.Name}'.");
                result.Add(target.Name, zh ? $"{player.Name} 邀請你加入公會「{g.Name}」。輸入 'guild join {g.Name}' 接受。" : $"{player.Name} invited you to guild '{g.Name}'. Type 'guild join {g.Name}' to accept.");
                return;
            }

            if (sub == "join")
            {
                if (!string.IsNullOrWhiteSpace(player.Character.GuildId))
                {
                    result.Add(player.Name, zh ? "請先退出目前公會。" : "Leave your current guild first.");
                    result.Ok = false;
                    return;
                }
                var g = _guilds.Values.FirstOrDefault(x =>
                    string.Equals(x.Name, rest, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(x.Id, rest, StringComparison.OrdinalIgnoreCase));
                if (g == null || !g.PendingInvites.Any(n => string.Equals(n, player.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    result.Add(player.Name, zh ? "你沒有收到該公會的邀請。" : "You do not have an invite to that guild.");
                    result.Ok = false;
                    return;
                }
                g.PendingInvites.RemoveAll(n => string.Equals(n, player.Name, StringComparison.OrdinalIgnoreCase));
                if (!g.Members.Contains(player.Name, StringComparer.OrdinalIgnoreCase)) g.Members.Add(player.Name);
                player.Character.GuildId = g.Id;
                result.Add(player.Name, zh ? $"你加入了公會「{g.Name}」！" : $"You joined guild '{g.Name}'!");
                return;
            }

            if (sub == "leave")
            {
                if (string.IsNullOrWhiteSpace(player.Character.GuildId) || !_guilds.TryGetValue(player.Character.GuildId, out var g))
                {
                    result.Add(player.Name, zh ? "你不在任何公會中。" : "You are not in a guild.");
                    result.Ok = false;
                    return;
                }
                g.Members.RemoveAll(n => string.Equals(n, player.Name, StringComparison.OrdinalIgnoreCase));
                player.Character.GuildId = "";
                if (g.Members.Count == 0) _guilds.Remove(g.Id);
                else if (string.Equals(g.LeaderName, player.Name, StringComparison.OrdinalIgnoreCase)) g.LeaderName = g.Members[0];
                result.Add(player.Name, zh ? $"你已退出公會「{g.Name}」。" : $"You left guild '{g.Name}'.");
                return;
            }

            if (sub == "disband")
            {
                if (string.IsNullOrWhiteSpace(player.Character.GuildId) || !_guilds.TryGetValue(player.Character.GuildId, out var g))
                {
                    result.Add(player.Name, zh ? "你不在任何公會中。" : "You are not in a guild.");
                    result.Ok = false;
                    return;
                }
                if (!string.Equals(g.LeaderName, player.Name, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(player.Name, zh ? "只有會長可以解散公會。" : "Only the guild leader can disband the guild.");
                    result.Ok = false;
                    return;
                }
                foreach (var p in _state.Players.Values)
                {
                    if (string.Equals(p.Character.GuildId, g.Id, StringComparison.OrdinalIgnoreCase))
                        p.Character.GuildId = "";
                }
                _guilds.Remove(g.Id);
                result.Add(player.Name, zh ? $"公會「{g.Name}」已解散。" : $"Guild '{g.Name}' has been disbanded.");
            }
        }

        // =====================================================================
        // Dynamic Tile Traces + Tiered Read Tracks (NEVER stored in map memory)
        // =====================================================================

        private void RecordTileTrace(int x, int y, string actorKind, string speciesOrClass, Direction dir, int count, bool wounded, int level, string factionId)
        {
            if (!Map.InBounds(x, y)) return;
            var tile = Map[x, y];
            PruneExpiredTraces(tile);
            tile.Traces.Add(new TileTrace
            {
                AtMs = _state.Clock.NowMs,
                ActorKind = actorKind,
                ClassOrSpecies = speciesOrClass,
                Direction = dir.ToString().ToLowerInvariant(),
                Count = Math.Max(1, count),
                Wounded = wounded,
                Level = Math.Max(1, level),
                FactionId = factionId ?? ""
            });
            if (tile.Traces.Count > 16) tile.Traces.RemoveRange(0, tile.Traces.Count - 16);
        }

        private void PruneExpiredTraces(DungeonTile tile)
        {
            var decayMs = Math.Max(10, _state.Content.World?.TraceDecaySeconds ?? 600) * 1000L;
            var cutoff = _state.Clock.NowMs - decayMs;
            tile.Traces.RemoveAll(t => t.AtMs < cutoff);
        }

        public int EffectiveSkillLevel(Character ch, string skillId)
        {
            if (ch.SkillLevels != null && ch.SkillLevels.TryGetValue(skillId, out var lv) && lv > 0)
                return lv;
            // Innate class fallback for core sensing skills if not explicitly trained yet
            var cls = _state.Content.Classes?.Classes.FirstOrDefault(c => string.Equals(c.Id, ch.ClassId, StringComparison.OrdinalIgnoreCase));
            if (cls != null && cls.Sights != null)
            {
                if (skillId == "far-sense" && cls.Sights.Any(s => s.Kind == SightKinds.SecretSight || s.Kind == SightKinds.TrapSight))
                    return 1;
            }
            return 0;
        }

        private HashSet<string> GetRevealedFields(string skillId, int skillLevel)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (skillLevel <= 0) return set;
            var def = _state.Content.World?.SensingSkills?.FirstOrDefault(s => string.Equals(s.Id, skillId, StringComparison.OrdinalIgnoreCase));
            if (def == null || def.Tiers == null) return set;
            foreach (var t in def.Tiers)
            {
                if (skillLevel >= t.MinLevel && t.Reveals != null)
                {
                    foreach (var r in t.Reveals) set.Add(r);
                }
            }
            return set;
        }

        private void HandleTracks(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            if (player.Character.Area != AreaKind.Dungeon)
            {
                result.Add(player.Name, zh ? "城鎮石板路上人來人往，看不出個別足跡。" : "The busy town flagstones are too trodden to read individual tracks.");
                return;
            }

            var skillLv = EffectiveSkillLevel(player.Character, "read-tracks");
            var fields = GetRevealedFields("read-tracks", skillLv);
            var tx = player.Character.X;
            var ty = player.Character.Y;

            if (!string.IsNullOrWhiteSpace(arg) && Directions.TryParse(arg.Trim(), out var dir))
            {
                if (!fields.Contains("adjacent"))
                {
                    result.Add(player.Name, zh ? "你的追蹤痕跡熟練度尚不足以判讀相鄰格的痕跡。" : "Your Read Tracks mastery is not high enough to inspect adjacent tiles.");
                    result.Ok = false;
                    return;
                }
                Directions.Offset(dir, out var dx, out var dy);
                tx += dx;
                ty += dy;
            }

            if (!Map.InBounds(tx, ty))
            {
                result.Add(player.Name, zh ? "那裡沒有可判讀的地面。" : "There is no floor to inspect there.");
                result.Ok = false;
                return;
            }

            var tile = Map[tx, ty];
            PruneExpiredTraces(tile);
            if (tile.Traces.Count == 0)
            {
                result.Add(player.Name, zh ? "地面塵土平靜，沒有發現近期經過的痕跡。" : "The dust lies undisturbed; no recent tracks are visible.");
                return;
            }

            // Without the skill: only a vague flavour line on heavy traffic
            if (skillLv <= 0)
            {
                if (tile.Traces.Count >= 3)
                    result.Add(player.Name, zh ? "地面的塵土明顯被頻繁踩踏過，似乎不久前有不少動靜。" : "The dust here is heavily scuffed — there seems to have been plenty of traffic recently.");
                else
                    result.Add(player.Name, zh ? "你看不出什麼明顯的線索（學習「追蹤痕跡」可判讀細節）。" : "You cannot make out any clear signs (learn Read Tracks to examine trails).");
                return;
            }

            var latest = tile.Traces[tile.Traces.Count - 1];
            var ageSec = Math.Max(0, (_state.Clock.NowMs - latest.AtMs) / 1000L);
            var agePhrase = ageSec < 60
                ? (zh ? "剛才不久" : "just moments ago")
                : ageSec < 300 ? (zh ? "幾分鐘前" : "a few minutes ago")
                : (zh ? "一陣子前" : "a while ago");

            var sb = new StringBuilder();
            sb.Append(zh ? "痕跡判讀：" : "Tracks: ");
            sb.Append(zh ? "有人近期經過此處" : "someone passed recently");
            if (fields.Contains("time"))
                sb.Append(zh ? $"（{agePhrase}）" : $" ({agePhrase})");
            if (fields.Contains("direction"))
                sb.Append(zh ? $"，朝向 {latest.Direction}" : $", heading {latest.Direction}");
            if (fields.Contains("count"))
                sb.Append(zh ? $"，約 {latest.Count} 個身影" : $", roughly {latest.Count}");
            if (fields.Contains("actorKind"))
                sb.Append(zh ? (latest.ActorKind == "monster" ? "（怪物）" : "（冒險者）") : $" ({latest.ActorKind})");
            if (fields.Contains("species") && !string.IsNullOrWhiteSpace(latest.ClassOrSpecies))
                sb.Append(zh ? $"，輪廓近似 {latest.ClassOrSpecies}" : $", silhouette of {latest.ClassOrSpecies}");
            if (fields.Contains("wounded") && latest.Wounded)
                sb.Append(zh ? "，地上留有血滴（負傷）" : ", with drops of blood (wounded)");
            if (fields.Contains("levelBand"))
            {
                var band = latest.Level < 15 ? (zh ? "初階" : "novice") : latest.Level < 45 ? (zh ? "中階" : "seasoned") : (zh ? "高階" : "veteran");
                sb.Append(zh ? $"，實力約為{band}" : $", seeming {band}");
            }
            if (fields.Contains("faction") && !string.IsNullOrWhiteSpace(latest.FactionId))
                sb.Append(zh ? $"，殘留著 {latest.FactionId} 的徽記痕跡" : $", bearing a faint {latest.FactionId} insignia");
            sb.Append(zh ? "。" : ".");
            result.Add(player.Name, sb.ToString());
        }

        // =====================================================================
        // Dungeon Map-Visibility & Map Memory Rules + Remote Sensing (Scry / Reveal)
        // =====================================================================

        public bool IsMapRevealEnabled(string mapId)
        {
            var list = _state.Content.World?.MapRevealMaps;
            if (list == null) return mapId == MapIds.Town || mapId == MapIds.Arena;
            return list.Any(m => string.Equals(m, mapId, StringComparison.OrdinalIgnoreCase));
        }

        public bool HasActiveRevealMap(PlayerState viewer)
        {
            var now = _state.Clock.NowMs;
            return viewer.ActiveSenses.Any(s => string.Equals(s.SkillId, "reveal-map", StringComparison.OrdinalIgnoreCase) && s.ExpiresAtMs > now);
        }

        public bool CanSenseDynamicOnTile(PlayerState viewer, int x, int y, string category, out string sensedBy)
        {
            sensedBy = "";
            var mapId = CurrentMapId(viewer);
            if (IsMapRevealEnabled(mapId)) return true;

            // Current tile is always directly perceived
            if (viewer.Character.X == x && viewer.Character.Y == y) return true;

            var dist = Math.Abs(viewer.Character.X - x) + Math.Abs(viewer.Character.Y - y);

            if (category == "monster")
            {
                var lv = EffectiveSkillLevel(viewer.Character, "beast-sense");
                if (lv > 0 && dist <= 1 + lv)
                {
                    sensedBy = "beast-sense";
                    return true;
                }
                return false;
            }

            if (category == "chest")
            {
                var lv = EffectiveSkillLevel(viewer.Character, "treasure-nose");
                if (lv > 0 && dist <= 1 + lv)
                {
                    sensedBy = "treasure-nose";
                    return true;
                }
                return false;
            }

            if (category == "player")
            {
                var lv = EffectiveSkillLevel(viewer.Character, "far-sense");
                if (lv > 0 && dist <= 1 + lv)
                {
                    sensedBy = "far-sense";
                    return true;
                }
                return false;
            }

            return false;
        }

        private void HandleScry(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var parts = (arg ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "scry";
            var rest = parts.Length > 1 ? string.Join(" ", parts.Skip(1)).Trim() : "";

            if (verb == "reveal")
            {
                var lv = EffectiveSkillLevel(player.Character, "reveal-map");
                var def = _state.Content.World?.SensingSkills?.FirstOrDefault(s => s.Id == "reveal-map");
                if (lv <= 0)
                {
                    result.Add(player.Name, zh ? "你尚未學會「顯現全圖」。" : "You have not learned Reveal Map.");
                    result.Ok = false;
                    return;
                }
                var mana = def?.ManaCost ?? 12;
                if (player.Character.Mana < mana)
                {
                    result.Add(player.Name, zh ? "魔力不足。" : "Not enough mana.");
                    result.Ok = false;
                    return;
                }
                player.Character.Mana -= mana;
                var dur = def?.DurationMs ?? 30000;
                player.ActiveSenses.RemoveAll(s => s.SkillId == "reveal-map");
                player.ActiveSenses.Add(new ActiveSenseBuff { SkillId = "reveal-map", SkillLevel = lv, ExpiresAtMs = _state.Clock.NowMs + dur });
                result.Add(player.Name, zh ? "奧術之光短暫映照出整層地城的靜態地形！" : "Arcane light briefly illuminates the static layout of this dungeon floor!");
                return;
            }

            // Active Scry / Clairvoyance on a target player
            var scryLv = EffectiveSkillLevel(player.Character, "scry");
            var scryDef = _state.Content.World?.SensingSkills?.FirstOrDefault(s => s.Id == "scry");
            if (scryLv <= 0)
            {
                result.Add(player.Name, zh ? "你尚未學會「遠視占卜」。" : "You have not learned Scry.");
                result.Ok = false;
                return;
            }
            if (string.IsNullOrWhiteSpace(rest))
            {
                result.Add(player.Name, zh ? "用法：scry <玩家名稱>" : "Usage: scry <player>");
                result.Ok = false;
                return;
            }
            var now = _state.Clock.NowMs;
            if (player.SenseCooldowns.TryGetValue("scry", out var cdUntil) && cdUntil > now)
            {
                result.Add(player.Name, zh ? "遠視占卜尚在冷卻中。" : "Scry is still cooling down.");
                result.Ok = false;
                return;
            }
            var target = Find(rest);
            if (target == null || !target.Online)
            {
                result.Add(player.Name, zh ? $"無法感應到「{rest}」。" : $"Cannot sense '{rest}'.");
                result.Ok = false;
                return;
            }
            var manaCost = scryDef?.ManaCost ?? 10;
            if (player.Character.Mana < manaCost)
            {
                result.Add(player.Name, zh ? "魔力不足。" : "Not enough mana.");
                result.Ok = false;
                return;
            }

            player.Character.Mana -= manaCost;
            player.SenseCooldowns["scry"] = now + (scryDef?.CooldownMs ?? 30000);

            // Resist check (deterministic-friendly via _state.Rng)
            var resistChance = Math.Max(0.05, (scryDef?.ResistChance ?? 0.25) - (scryLv - 1) * 0.04);
            if (_state.Rng.NextDouble() < resistChance)
            {
                result.Add(player.Name, zh ? $"你的遠視占卜被 {target.Name} 抵抗了！" : $"Your scrying was resisted by {target.Name}!");
                if (scryDef?.NotifyTargetWatched ?? true)
                    result.Add(target.Name, Loc.IsChinese(Lang(target)) ? "你感到一陣窺視的寒意，但你將它擋下了。" : "You feel watched for a moment, and brush it off.");
                result.Ok = false;
                return;
            }

            if (scryDef?.NotifyTargetWatched ?? true)
                result.Add(target.Name, Loc.IsChinese(Lang(target)) ? "你隱約感到有人正在遠處注視著你……" : "You feel watched...");

            var fields = GetRevealedFields("scry", scryLv);
            var hpRatio = target.Character.MaxHp > 0 ? (double)target.Character.Hp / target.Character.MaxHp : 1.0;
            var hpBand = hpRatio > 0.75 ? (zh ? "狀態良好" : "healthy") : hpRatio > 0.35 ? (zh ? "負傷" : "wounded") : (zh ? "瀕危" : "critical");
            var areaLabel = target.Character.Area == AreaKind.Dungeon ? (zh ? "地城" : "Dungeon") : (zh ? "城鎮" : "Town");

            var sb = new StringBuilder();
            sb.Append(zh ? $"[遠視] {target.Name} — 區域：{areaLabel}，氣色：{hpBand}" : $"[Scry] {target.Name} — Area: {areaLabel}, Condition: {hpBand}");
            if (fields.Contains("depth") && target.Character.Area == AreaKind.Dungeon)
                sb.Append(zh ? $"，深度 {Map.LevelDepth}" : $", depth {Map.LevelDepth}");
            if (fields.Contains("statuses") && target.Character.Statuses.Count > 0)
                sb.Append(" " + EffectText.TagsForStatuses(target.Character.Statuses, lang));
            if (fields.Contains("roomGlance"))
                sb.Append(zh ? $"（座標約 ({target.Character.X},{target.Character.Y})）" : $" (near ({target.Character.X},{target.Character.Y}))");
            result.Add(player.Name, sb.ToString());
        }

        // =====================================================================
        // Admin SkillInfo (raw numbers for admins only; player descriptions stay qualitative!)
        // =====================================================================

        private void HandleSkillInfo(CommandResult result, PlayerState player, string arg)
        {
            var id = (arg ?? "").Trim();
            var sdef = _state.Content.World?.SensingSkills?.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
            if (sdef != null)
            {
                result.Add(player.Name, $"[Admin SkillInfo] {sdef.Id} ({sdef.En}/{sdef.Zh}) mana={sdef.ManaCost} cd={sdef.CooldownMs}ms dur={sdef.DurationMs}ms radius={sdef.BaseRadius} resist={sdef.ResistChance:P0} tiers={sdef.Tiers.Count}");
                return;
            }
            var sp = EffectCatalog.SpatialSkills.Find(id);
            if (sp != null)
            {
                result.Add(player.Name, $"[Admin SkillInfo] {sp.Id} ({sp.En}/{sp.Zh}) mana={sp.ManaCost} cd={sp.CooldownMs}ms dur={sp.DurationMs}ms range={sp.Range}");
                return;
            }
            result.Add(player.Name, $"No skill found for '{id}'.");
            result.Ok = false;
        }
    }
}
