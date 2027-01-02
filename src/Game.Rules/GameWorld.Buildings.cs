using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private sealed class BuildingStep
        {
            public string Dir = "";
            public TownRoom Next;
            public bool Outside;
        }

        // Rooms with the same building id belong to one building.
        private string? BuildingOf(TownRoom room)
        {
            var key = TownRoomKey(room);
            foreach (var data in Content.Rooms)
            {
                if (data.Building == null) continue;
                var town = string.Equals(data.MapId, "town", StringComparison.OrdinalIgnoreCase);
                var arena = room == TownRoom.Arena && string.Equals(data.MapId, "arena", StringComparison.OrdinalIgnoreCase);
                if ((!town && !arena)) continue;
                var matches = !string.IsNullOrWhiteSpace(data.Room)
                    ? string.Equals(data.Room, key, StringComparison.OrdinalIgnoreCase)
                    : arena;
                if (matches)
                    return string.IsNullOrWhiteSpace(data.Building) ? null : data.Building!.Trim().ToLowerInvariant();
            }

            switch (room)
            {
                case TownRoom.Tavern:
                case TownRoom.Arena:
                case TownRoom.Hall:
                case TownRoom.Tower:
                case TownRoom.Temple:
                case TownRoom.Lodge:
                case TownRoom.Stage:
                    return key;
                default:
                    return null;
            }
        }

        private string? BuildingHere(PlayerState player) =>
            TownGridBuildingHere(player);

        private void RecordBuildingMove(Character c, TownRoom next)
        {
            var from = BuildingOf(c.TownRoom);
            var to = BuildingOf(next);
            c.BuildingHistory ??= new List<BuildingVisit>();
            if (to == null)
            {
                c.BuildingEntrance = null;
                c.BuildingEnteredFrom = null;
                c.BuildingHistory.Clear();
                return;
            }
            if (from != null && from == to) return;

            // Returning through the same door restores the previous building's entrance.
            if (from != null && c.BuildingEntrance.HasValue && c.BuildingEnteredFrom.HasValue &&
                BuildingOf(c.BuildingEntrance.Value) == from &&
                BuildingOf(c.BuildingEnteredFrom.Value) == to)
            {
                var previous = c.BuildingHistory.Count > 0 ? c.BuildingHistory[c.BuildingHistory.Count - 1] : null;
                if (previous != null)
                {
                    c.BuildingHistory.RemoveAt(c.BuildingHistory.Count - 1);
                    if (BuildingOf(previous.Entrance) == to)
                    {
                        c.BuildingEntrance = previous.Entrance;
                        c.BuildingEnteredFrom = previous.EnteredFrom;
                        return;
                    }
                }
                else
                {
                    // Unknown previous entrance: use the nearest route toward an outdoor room.
                    c.BuildingEntrance = null;
                    c.BuildingEnteredFrom = null;
                    return;
                }
            }

            if (from != null && c.BuildingEntrance.HasValue && c.BuildingEnteredFrom.HasValue &&
                BuildingOf(c.BuildingEntrance.Value) == from)
            {
                c.BuildingHistory.Add(new BuildingVisit
                {
                    Entrance = c.BuildingEntrance.Value,
                    EnteredFrom = c.BuildingEnteredFrom.Value
                });
                if (c.BuildingHistory.Count > 20) c.BuildingHistory.RemoveAt(0);
            }
            else c.BuildingHistory.Clear();

            c.BuildingEntrance = next;
            c.BuildingEnteredFrom = c.TownRoom;
        }

        private BuildingStep? NextBuildingExitStep(PlayerState player)
        {
            var c = player.Character;
            var building = BuildingHere(player);
            if (building == null) return null;

            var interior = TownGrid.FindInteriorByMapId(c.TownMapId);
            if (interior != null)
            {
                return new BuildingStep { Dir = "leave", Next = TownRoom.Square, Outside = true };
            }

            TownRoom? entrance = null;
            var validDoor = false;
            if (c.BuildingEntrance.HasValue && c.BuildingEnteredFrom.HasValue &&
                BuildingOf(c.BuildingEntrance.Value) == building)
            {
                validDoor = BuildingOf(c.BuildingEnteredFrom.Value) != building &&
                    TownMoves(c.BuildingEntrance.Value).Any(m => m.Value == c.BuildingEnteredFrom.Value);
                if (validDoor) entrance = c.BuildingEntrance.Value;
            }

            var queue = new Queue<TownRoom>();
            var first = new Dictionary<TownRoom, BuildingStep?>();
            queue.Enqueue(c.TownRoom);
            first[c.TownRoom] = null;

            while (queue.Count > 0)
            {
                var room = queue.Dequeue();
                var path = first[room];
                var considerDoors = !entrance.HasValue || room == entrance.Value;
                var moves = TownMoves(room).ToList();
                if (considerDoors)
                {
                    foreach (var move in moves)
                    {
                        if (BuildingOf(move.Value) == building) continue;
                        if (entrance.HasValue && move.Value != c.BuildingEnteredFrom!.Value) continue;
                        return path ?? new BuildingStep { Dir = move.Key, Next = move.Value, Outside = true };
                    }
                }
                foreach (var move in moves)
                {
                    if (BuildingOf(move.Value) != building || first.ContainsKey(move.Value)) continue;
                    first[move.Value] = path ?? new BuildingStep { Dir = move.Key, Next = move.Value, Outside = false };
                    queue.Enqueue(move.Value);
                }
            }
            return null;
        }

        private void LeaveBuilding(CommandResult result, PlayerState player)
        {
            if (RefuseIfFightingMove(result, player)) return;
            if (TryHandleTownGridLeave(result, player)) return;
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            if (BuildingHere(player) == null)
            {
                result.Ok = false;
                result.Add(player.Name, zh ? "你不在建築物內。" : "You are not inside a building.");
                return;
            }

            var step = NextBuildingExitStep(player);
            if (step == null || !Directions.TryParse(step.Dir, out var direction))
            {
                result.Ok = false;
                result.Add(player.Name, zh ? "找不到離開這棟建築的路。" : "There is no way out of this building from here.");
                return;
            }

            var start = result.Messages.Count;
            var before = player.Character.TownRoom;
            HandleMove(result, player, direction, true);
            if (player.Character.TownRoom != before)
            {
                string text;
                if (step.Outside) text = zh ? "你離開了建築。" : "You leave the building.";
                else text = zh ? "你往建築物出口走了一步。" : "You take a step toward the building's exit.";
                var temp = new CommandResult();
                temp.Add(player.Name, text);
                result.Messages.Insert(start, temp.Messages[0]);
            }
        }

        private static PlayBuildingAction BuildingAction(string id, string en, string zh, string command, string usage = "", string panel = "")
        {
            return new PlayBuildingAction
            {
                Id = id, En = en, Zh = zh, Command = command,
                Usage = string.IsNullOrEmpty(usage) ? command : usage,
                Panel = panel
            };
        }

        private void AddBuilding(PlayContext ctx, PlayerState player)
        {
            var building = BuildingHere(player);
            if (building == null) return;
            var c = player.Character;
            var lang = Lang(player);
            GetTownTileTitleAndDescription(player, out var buildingTitle, out _);
            var view = new PlayBuilding { Id = building, Room = building, Name = buildingTitle };
            ctx.Building = view;
            var actions = view.Actions;

            if (c.TownRoom == TownRoom.Tavern)
                actions.Add(BuildingAction("rest", "Rest", "休息", "rest"));

            if (AtShop(player))
            {
                if (c.TownRoom == TownRoom.Tavern)
                {
                    var food = BuildingAction("food", "Buy food", "購買食物", "", "buy <food>");
                    foreach (var offer in GetShopOffers(player).Where(o => EffectCatalog.Foods != null && (EffectCatalog.Foods.Find(o.Item.ShortId) ?? EffectCatalog.Foods.Find(o.Item.Name)) != null))
                    {
                        food.Choices.Add(BuildingAction("food-" + offer.Id,
                            ItemText(offer.Item, "en") + " - " + offer.Price + "G",
                            ItemText(offer.Item, "zh-TW") + " - " + offer.Price + "G",
                            "buy " + offer.Id));
                    }
                    if (food.Choices.Count > 0) actions.Add(food);
                }
                actions.Add(BuildingAction("list", "Browse goods", "瀏覽商品", "list"));
                if (ctx.Shop.Count > 0)
                    actions.Add(BuildingAction("buy", "Buy", "購買", "", "buy <id>", "shop"));
                if (ctx.Sell.Count > 0)
                    actions.Add(BuildingAction("sell", "Sell", "出售", "", "sell <id>", "sell"));

                var rescue = BuildingAction("rescue", "Rescue item", "修復物品", "", "rescue <id>");
                foreach (var item in ctx.Inventory)
                {
                    var act = item.Actions.FirstOrDefault(a => a.Id == "rescue");
                    if (act != null)
                        rescue.Choices.Add(BuildingAction("rescue-" + item.Ref, item.Name, item.Name, act.Command));
                }
                if (rescue.Choices.Count > 0) actions.Add(rescue);
            }

            var npcs = NpcsHere(player);
            var talkOthers = new List<PlayBuildingAction>();
            var classChoices = new List<PlayBuildingAction>();
            var hasTrainer = false;
            var canPromote = false;
            var catalog = ClassCatalogLive.Current;
            var current = catalog.FindClass(c.ClassId) ?? catalog.Default();

            foreach (var npc in npcs)
            {
                var id = EntityLabel.CreatureId(npc);
                var template = Content.FindTemplate(npc.TemplateId);
                var enName = template != null && !string.IsNullOrWhiteSpace(template.Name) ? template.Name : npc.Name;
                var zhName = template != null && !string.IsNullOrWhiteSpace(template.Zh) ? template.Zh : enName;
                enName = EntityLabel.BaseName(ColorMarkup.Strip(enName), id) + "(" + id + ")";
                zhName = EntityLabel.BaseName(ColorMarkup.Strip(zhName), id) + "(" + id + ")";
                var talk = BuildingAction("talk-" + id, "Talk: " + EntityLabel.BaseName(ColorMarkup.Strip(template != null && !string.IsNullOrWhiteSpace(template.Name) ? template.Name : npc.Name), id), "交談：" + EntityLabel.BaseName(ColorMarkup.Strip(template != null && !string.IsNullOrWhiteSpace(template.Zh) ? template.Zh : npc.Name), id), "talk " + id);
                if (string.Equals(npc.TemplateId, "barkeep", StringComparison.OrdinalIgnoreCase))
                {
                    if (!actions.Any(a => a.Command == talk.Command)) actions.Add(talk);
                }
                else if (!talkOthers.Any(a => a.Command == talk.Command))
                    talkOthers.Add(talk);

                if (template == null || string.IsNullOrWhiteSpace(template.ClassId)) continue;
                var cls = catalog.FindClass(template.ClassId);
                if (cls == null) continue;
                hasTrainer = true;

                void AddClass(string en, string zh, string command)
                {
                    if (!classChoices.Any(a => a.Command == command))
                        classChoices.Add(BuildingAction(command, en, zh, command));
                }

                var isDefault = string.Equals(current.Id, catalog.DefaultClass, StringComparison.OrdinalIgnoreCase);
                var sameRoot = !isDefault && !string.IsNullOrEmpty(current.RootId) &&
                    string.Equals(current.RootId, cls.RootId, StringComparison.OrdinalIgnoreCase);
                if (sameRoot)
                {
                    var spec = catalog.FindClass(current.AdvanceSpecialist);
                    var bal = catalog.FindClass(current.AdvanceBalanced);
                    var tier = spec != null ? spec.Tier : bal != null ? bal.Tier : 30;
                    if (c.Level >= tier && c.Gold >= Math.Max(0, catalog.AdvanceGold))
                    {
                        if (spec != null)
                        {
                            AddClass(spec.En, spec.Zh, "join " + id + " specialist");
                            canPromote = true;
                        }
                        if (bal != null)
                        {
                            AddClass(bal.En, bal.Zh, "join " + id + " balanced");
                            canPromote = true;
                        }
                    }
                }
                else if (!string.Equals(c.ClassId, cls.Id, StringComparison.OrdinalIgnoreCase))
                {
                    var first = !c.ClassJoined || string.Equals(c.ClassId, catalog.DefaultClass, StringComparison.OrdinalIgnoreCase);
                    if ((first && catalog.FirstJoinFree) ||
                        (c.Level >= catalog.ChangeMinLevel && c.Gold >= catalog.ChangeGold))
                        AddClass("Join " + cls.En, "加入" + cls.Zh, "join " + id);
                }
            }

            if (hasTrainer)
            {
                var train = BuildingAction("train", "Train", "訓練", "", "train <skill>");
                var cls = _state.Content.Classes?.Classes.FirstOrDefault(x => string.Equals(x.Id, c.ClassId, StringComparison.OrdinalIgnoreCase));
                var skills = _state.Content.ClassSkills ?? ClassSkillCatalog.CreateDefault();
                if (cls != null)
                {
                    foreach (var slot in cls.LearnableSkills)
                    {
                        var def = skills.Find(slot.SkillId);
                        if (def == null || c.Level < slot.UnlockLevel) continue;
                        c.SkillLevels.TryGetValue(slot.SkillId, out var level);
                        if (level >= slot.MaxLevel) continue;
                        var xp = SkillXpCost(def, level + 1);
                        var gold = level == 0 ? def.GoldCost : 0;
                        if (c.Exp < xp || c.Gold < gold) continue;
                        train.Choices.Add(BuildingAction("train-" + slot.SkillId,
                            def.En + " - " + xp + " XP" + (gold > 0 ? ", " + gold + "G" : ""),
                            (string.IsNullOrWhiteSpace(def.Zh) ? def.En : def.Zh) + " - " + xp + " XP" + (gold > 0 ? "，" + gold + "G" : ""),
                            "train " + slot.SkillId));
                    }
                }
                if (train.Choices.Count > 0) actions.Add(train);

                if (classChoices.Count > 0)
                {
                    var change = BuildingAction("class", canPromote ? "Promote / join class" : "Join class",
                        canPromote ? "晉升／加入職業" : "加入職業", "", "join <trainer>");
                    // Keep the existing trainer panel available for advancement and class changes.
                    change.Panel = "trainers";
                    actions.Add(change);
                }
            }

            if (c.TownRoom == TownRoom.Arena && player.BattleId == null)
            {
                var challenge = BuildingAction("challenge", "Challenge", "挑戰", "", "challenge <player>");
                foreach (var other in OnlinePlayers())
                {
                    if (string.Equals(other.Name, player.Name, StringComparison.OrdinalIgnoreCase) ||
                        !SamePlace(player, other) || other.BattleId != null) continue;
                    if (player.PartyId != null && player.PartyId == other.PartyId) continue;
                    challenge.Choices.Add(BuildingAction("challenge-" + other.Name, other.Name, other.Name, "challenge " + other.Name));
                }
                if (challenge.Choices.Count > 0) actions.Add(challenge);
            }

            if (talkOthers.Count == 1) actions.Add(talkOthers[0]);
            else if (talkOthers.Count > 1)
            {
                var talk = BuildingAction("talk", "Talk", "交談", "", "talk <npc>");
                talk.Choices.AddRange(talkOthers);
                actions.Add(talk);
            }

            var step = NextBuildingExitStep(player);
            if (step != null)
            {
                // The destination shown is the next room reached by this tap.
                var destination = step.Next;
                var interior = TownGrid.FindInteriorByMapId(c.TownMapId);
                var en = interior != null ? "the street" : Loc.T("en", "town." + TownRoomKey(destination));
                var zhName = interior != null ? "街道" : Loc.T("zh-TW", "town." + TownRoomKey(destination));
                view.Leave = BuildingAction("leave",
                    step.Outside ? "Leave" : "Toward exit",
                    step.Outside ? "離開" : "前往出口",
                    "leave");
                view.Leave.DetailEn = (step.Outside ? "Exit to " : "Next: ") + en;
                view.Leave.DetailZh = (step.Outside ? "離開前往" : "下一步：") + zhName;
            }
        }

    }
}
