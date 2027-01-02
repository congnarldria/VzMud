using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        public PlayContext BuildPlayContext(string name)
        {
            lock (_state.Sync)
            {
                var ctx = new PlayContext();
                var player = Find(name);
                if (player == null)
                {
                    return ctx;
                }

                var c = player.Character;
                var lang = Lang(player);
                ctx.Lang = lang;
                ctx.LastTarget = player.LastTarget ?? "";
                ctx.Hp = c.Hp;
                ctx.MaxHp = c.MaxHp + c.GearHpBonus;
                ctx.Gold = c.Gold;
                ctx.InCombat = player.BattleId != null;
                ctx.InvitePending = !string.IsNullOrWhiteSpace(player.PendingInvitePartyId);
                ctx.Score = RenderPlayerScore(player);
                ctx.Buttons = c.Buttons ?? new List<CustomButton>();
                ctx.Phrases = Loc.IsChinese(lang)
                    ? new List<string> { "你好", "謝謝", "等等我", "救命", "跟著我" }
                    : new List<string> { "Hello", "Thanks", "Wait for me", "Help", "Follow me" };
                SyncMapPosition(player);
                Reveal(player);
                if (c.Area == AreaKind.Town)
                {
                    GetTownTileTitleAndDescription(player, out var townTitle, out _);
                    ctx.Room = townTitle;
                }
                else
                {
                    ctx.Room = Loc.F(lang, "look.dungeon", c.X, c.Y, Map[c.X, c.Y].Depth, Loc.DirectionName(lang, c.Facing));
                }
                AddExits(ctx, player);
                AddEntities(ctx, player);
                AddInventory(ctx, player);
                AddShop(ctx, player);
                AddTrainers(ctx, player);
                AddBuilding(ctx, player);
                return ctx;
            }
        }

        private void AddExits(PlayContext ctx, PlayerState player)
        {
            if (player.Character.Area == AreaKind.Town)
            {
                foreach (var exit in TownExitsAt(player))
                {
                    ctx.Exits.Add(new PlayExit { Dir = exit.Dir, Label = string.IsNullOrEmpty(exit.Label) ? exit.Dir : exit.Label });
                }

                return;
            }

            foreach (var dir in Map.Exits(player.Character.X, player.Character.Y))
            {
                ctx.Exits.Add(new PlayExit { Dir = DirToken(dir), Label = Loc.DirectionName(Lang(player), dir) });
            }

            var tile = Map[player.Character.X, player.Character.Y];
            if (tile.Kind == TileKind.Start || tile.Kind == TileKind.Exit)
            {
                ctx.Exits.Add(new PlayExit { Dir = "u", Label = "u" });
            }
        }

        private void AddEntities(PlayContext ctx, PlayerState player)
        {
            var lang = Lang(player);
            if (player.Character.Area == AreaKind.Dungeon)
            {
                var tile = Map[player.Character.X, player.Character.Y];
                foreach (var monster in tile.Monsters)
                {
                    ctx.Entities.Add(CreatureEntity(monster, "monster", "monster", lang, player));
                }

                foreach (var npc in tile.Npcs)
                {
                    ctx.Entities.Add(CreatureEntity(npc, "npc", "npc", lang, player));
                }

                foreach (var chest in ChestsHere(player))
                {
                    var entity = new PlayEntity
                    {
                        Id = string.IsNullOrWhiteSpace(chest.Id) ? "chest" : chest.Id,
                        Name = ColorMarkup.Strip(EntityLabel.Chest(chest, lang, 1, 1)),
                        Kind = "chest",
                        Color = "container",
                        Status = chest.Opened ? "open" : "closed"
                    };
                    entity.Actions.Add(Act("look", "Look", "查看", "look " + entity.Id));
                    if (!chest.Opened) entity.Actions.Add(Act("open", "Open", "打開", "open " + entity.Id));
                    if (!chest.Unlocked) entity.Actions.Add(Act("unlock", "Unlock", "開鎖", "unlock " + entity.Id));
                    if (chest.Opened) entity.Actions.Add(Act("getfrom", "Get all", "全部拿取", "get all from " + entity.Id));
                    ctx.Entities.Add(entity);
                }

                if (tile.Corpses != null)
                {
                    foreach (var corpse in tile.Corpses)
                    {
                        var corpseId = string.IsNullOrWhiteSpace(corpse.TemplateId) ? "corpse" : corpse.TemplateId;
                        var entity = new PlayEntity
                        {
                            Id = corpseId,
                            Name = string.IsNullOrWhiteSpace(corpse.Name) ? corpseId : corpse.Name,
                            Kind = "corpse",
                            Color = "dim"
                        };
                        entity.Actions.Add(Act("look", "Look", "查看", "look " + corpseId));
                        entity.Actions.Add(Act("get", "Get all", "全部撿取", "get all"));
                        ctx.Entities.Add(entity);
                    }
                }
            }
            else
            {
                foreach (var monster in TownMonsters(player.Character.TownRoom))
                {
                    ctx.Entities.Add(CreatureEntity(monster, "monster", "monster", lang, player));
                }

                foreach (var chest in ChestsHere(player))
                {
                    var entity = new PlayEntity
                    {
                        Id = EntityLabel.ChestId(chest),
                        Name = ColorMarkup.Strip(EntityLabel.Chest(chest, lang, 1, 1)),
                        Kind = "chest",
                        Color = "container",
                        Status = chest.Opened ? "open" : "closed"
                    };
                    entity.Actions.Add(Act("look", "Look", "查看", "look " + entity.Id));
                    if (!chest.Opened) entity.Actions.Add(Act("open", "Open", "打開", "open " + entity.Id));
                    if (!chest.Unlocked) entity.Actions.Add(Act("unlock", "Unlock", "開鎖", "unlock " + entity.Id));
                    if (chest.Opened) entity.Actions.Add(Act("getfrom", "Get all", "全部拿取", "get all from " + entity.Id));
                    ctx.Entities.Add(entity);
                }

                foreach (var npc in NpcsHere(player))
                {
                    ctx.Entities.Add(CreatureEntity(npc, "npc", "npc", lang, player));
                }
            }

            List<Item> ground;
            int gold;
            if (TryGround(player, out ground, out gold))
            {
                foreach (var item in ground)
                {
                    var entity = new PlayEntity
                    {
                        Ref = WebRef(item),
                        Id = EntityLabel.ItemId(item),
                        Name = ColorMarkup.Strip(EntityLabel.Item(item, lang, 1, 1)),
                        Kind = "item",
                        Color = "item"
                    };
                    entity.Actions.Add(Act("look", "Look", "查看", "look " + entity.Id));
                    entity.Actions.Add(Act("get", "Get", "撿取", "get " + entity.Id));
                    ctx.Entities.Add(entity);
                }
            }

            foreach (var otherName in PeopleHere(player))
            {
                var entity = new PlayEntity
                {
                    Id = otherName,
                    Name = otherName,
                    Kind = "player",
                    Color = "player"
                };
                entity.Actions.Add(Act("look", "Look", "查看", "look " + otherName));
                entity.Actions.Add(Act("invite", "Invite", "邀請", "party invite " + otherName));
                entity.Actions.Add(Need("give", "Give", "給予", "", "item"));
                ctx.Entities.Add(entity);
                ctx.People.Add(entity);
            }

            if (ctx.InvitePending)
            {
                var invite = new PlayEntity { Id = "invite", Name = Loc.IsChinese(lang) ? "隊伍邀請" : "Party invite", Kind = "invite", Color = "system" };
                invite.Actions.Add(Act("accept", "Accept", "接受", "accept"));
                invite.Actions.Add(Act("decline", "Decline", "拒絕", "decline"));
                ctx.Entities.Add(invite);
            }
        }

        private PlayEntity CreatureEntity(MonsterSpawn spawn, string kind, string color, string lang, PlayerState player)
        {
            var entity = new PlayEntity
            {
                Ref = WebRef(spawn),
                Id = EntityLabel.CreatureId(spawn),
                Name = ColorMarkup.Strip(EntityLabel.Creature(spawn, lang, 1, 1)),
                Kind = kind,
                Color = color
            };
            entity.Actions.Add(Act("look", "Look", "查看", "look " + entity.Id));
            if (kind == "monster")
            {
                entity.Actions.Add(Act("kill", "Kill", "攻擊", "kill " + entity.Id));
            }
            else
            {
                entity.Actions.Add(Act("talk", "Talk", "交談", "talk " + entity.Id));
                var template = Content.FindTemplate(spawn.TemplateId);
                if (template != null && !string.IsNullOrWhiteSpace(template.ClassId))
                {
                    entity.Actions.Add(Act("ask", "Ask class", "詢問職業", "ask " + entity.Id + " class"));
                    entity.Actions.Add(Act("join", "Join", "加入", "join " + entity.Id));
                    entity.Actions.Add(Act("specialist", "Specialist", "專精", "join " + entity.Id + " specialist"));
                    entity.Actions.Add(Act("balanced", "Balanced", "均衡", "join " + entity.Id + " balanced"));
                }
            }

            return entity;
        }

        private void AddInventory(PlayContext ctx, PlayerState player)
        {
            var lang = Lang(player);
            var inTavern = player.Character.Area == AreaKind.Town && player.Character.TownRoom == TownRoom.Tavern;
            foreach (var item in player.Character.Inventory)
            {
                ctx.Inventory.Add(ItemPlay(item, lang, false, inTavern));
                if (item.Kind == ItemKind.Weapon || item.Kind == ItemKind.Armor)
                {
                    ctx.GearTargets.Add(ItemPlay(item, lang, false, inTavern));
                }
            }

            if (player.Character.Weapon != null)
            {
                ctx.Inventory.Add(ItemPlay(player.Character.Weapon, lang, true, inTavern));
            }

            if (player.Character.Armor != null)
            {
                ctx.Inventory.Add(ItemPlay(player.Character.Armor, lang, true, inTavern));
            }
        }

        private static PlayItem ItemPlay(Item item, string lang, bool equipped, bool inTavern)
        {
            var play = new PlayItem
            {
                Ref = item.Id + (equipped ? ":equipped" : ""),
                Id = EntityLabel.ItemId(item),
                Name = ColorMarkup.Strip(EntityLabel.Item(item, lang, 1, 1)),
                Kind = item.Kind.ToString().ToLowerInvariant(),
                Equipped = equipped
            };
            play.Actions.Add(Act("look", "Look", "查看", "look " + play.Id));
            if (equipped && item.Kind == ItemKind.Weapon) play.Actions.Add(Act("unwield", "Unwield", "卸下", "unwield"));
            if (equipped && item.Kind == ItemKind.Armor) play.Actions.Add(Act("remove", "Remove", "脫下", "remove " + play.Id));
            if (!equipped && item.Kind == ItemKind.Weapon) play.Actions.Add(Act("wield", "Wield", "裝備", "wield " + play.Id));
            if (!equipped && item.Kind == ItemKind.Armor) play.Actions.Add(Act("wear", "Wear", "穿上", "wear " + play.Id));
            if (!equipped && item.Kind == ItemKind.Potion) play.Actions.Add(Act("use", "Use", "使用", "use " + play.Id));
            if (!equipped && inTavern) play.Actions.Add(Act("sell", "Sell", "出售", "sell #" + item.Id));
            if (!equipped) play.Actions.Add(Act("drop", "Drop", "丟下", "drop " + play.Id));
            if (!equipped) play.Actions.Add(Need("give", "Give to", "給予", "give " + play.Id + " to", "player"));
            if (!string.IsNullOrWhiteSpace(item.GemId)) play.Actions.Add(Need("socket", "Socket into", "鑲嵌", "socket " + play.Id, "gear"));
            if (!string.IsNullOrWhiteSpace(item.ScrollKind)) play.Actions.Add(Need("read", "Read on", "閱讀", "read " + play.Id, "gear"));
            if (item.Anomaly && inTavern) play.Actions.Add(Act("rescue", "Rescue", "修復", "rescue " + play.Id));
            if (item.SocketCount > 0) play.Actions.Add(Act("unsocket", "Unsocket", "卸寶石", "unsocket " + play.Id));
            return play;
        }

        private void AddShop(PlayContext ctx, PlayerState player)
        {
            if (!AtShop(player)) return;
            ctx.InShop = true;
            foreach (var offer in GetShopOffers(player))
            {
                var marked = ColoredItemText(offer.Item, Lang(player), true);
                ctx.Shop.Add(new PlayShopGood
                {
                    Id = offer.Id,
                    Name = ColorMarkup.Strip(marked),
                    Markup = ColorMarkup.ToAnsi(marked, true),
                    Price = offer.Price
                });
            }
            AddSellOffers(ctx, player);
        }

        private void AddTrainers(PlayContext ctx, PlayerState player)
        {
            foreach (var npc in NpcsHere(player))
            {
                var template = Content.FindTemplate(npc.TemplateId);
                if (template == null || string.IsNullOrWhiteSpace(template.ClassId))
                {
                    continue;
                }

                var cls = ClassCatalogLive.Current.FindClass(template.ClassId);
                ctx.Trainers.Add(new PlayTrainer
                {
                    Id = npc.TemplateId,
                    Name = Loc.IsChinese(Lang(player)) && !string.IsNullOrWhiteSpace(template.Zh) ? template.Zh : npc.Name,
                    ClassId = template.ClassId,
                    Summary = cls == null ? template.ClassId : TrainerSummary(player, npc, cls)
                });
            }
        }

        private static PlayAction Act(string id, string en, string zh, string command)
        {
            return new PlayAction { Id = id, En = en, Zh = zh, Command = command };
        }

        private static PlayAction Need(string id, string en, string zh, string prefix, string targetKind)
        {
            return new PlayAction { Id = id, En = en, Zh = zh, NeedsTarget = true, TargetKind = targetKind, CommandPrefix = prefix };
        }

        private static string DirToken(Direction dir)
        {
            switch (dir)
            {
                case Direction.North: return "n";
                case Direction.South: return "s";
                case Direction.East: return "e";
                case Direction.West: return "w";
                default: return "n";
            }
        }

        private static IEnumerable<KeyValuePair<string, TownRoom>> TownMoves(TownRoom room)
        {
            switch (room)
            {
                case TownRoom.Square:
                    yield return Pair("n", TownRoom.Tavern);
                    yield return Pair("e", TownRoom.DungeonGate);
                    yield return Pair("s", TownRoom.Arena);
                    yield return Pair("w", TownRoom.Hall);
                    break;
                case TownRoom.Tavern:
                    yield return Pair("s", TownRoom.Square);
                    yield return Pair("e", TownRoom.Temple);
                    break;
                case TownRoom.DungeonGate:
                    yield return Pair("w", TownRoom.Square);
                    yield return Pair("s", TownRoom.Tower);
                    break;
                case TownRoom.Arena:
                    yield return Pair("n", TownRoom.Square);
                    yield return Pair("w", TownRoom.Alley);
                    yield return Pair("e", TownRoom.Lodge);
                    break;
                case TownRoom.Hall:
                    yield return Pair("e", TownRoom.Square);
                    break;
                case TownRoom.Tower:
                    yield return Pair("n", TownRoom.DungeonGate);
                    break;
                case TownRoom.Alley:
                    yield return Pair("e", TownRoom.Arena);
                    break;
                case TownRoom.Lodge:
                    yield return Pair("w", TownRoom.Arena);
                    break;
                case TownRoom.Temple:
                    yield return Pair("w", TownRoom.Tavern);
                    yield return Pair("e", TownRoom.Stage);
                    break;
                case TownRoom.Stage:
                    yield return Pair("w", TownRoom.Temple);
                    break;
            }
        }

        private static KeyValuePair<string, TownRoom> Pair(string dir, TownRoom room)
        {
            return new KeyValuePair<string, TownRoom>(dir, room);
        }
    }
}
