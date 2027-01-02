using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private sealed class ShopOffer
        {
            public string Id = "";
            public Item Item = new Item();
            public int Price;
        }

        private sealed class ShopStock
        {
            public ContentPack Content = null!;
            public int Depth;
            public TownRoom Room;
            public List<ShopOffer> Offers = new List<ShopOffer>();
            public int Count;
        }

        private sealed class PendingSale
        {
            public Item Item = null!;
            public int Price;
            public long ExpiresAtMs;
        }

        // Catalog preview is shared by the text command, web panel, and purchases.
        private readonly Dictionary<string, ShopStock> _shopStock = new Dictionary<string, ShopStock>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, PendingSale> _pendingSales = new Dictionary<string, PendingSale>(StringComparer.OrdinalIgnoreCase);

        private static bool AtShop(PlayerState player) =>
            player.Character.Area == AreaKind.Town && player.Character.TownRoom == TownRoom.Tavern;

        private List<ShopOffer> GetShopOffers(PlayerState player)
        {
            var depth = Math.Max(1, player.Character.DeepestDepth);
            if (_shopStock.TryGetValue(player.Name, out var cached) &&
                ReferenceEquals(cached.Content, Content) && cached.Depth == depth &&
                cached.Room == player.Character.TownRoom && cached.Count == Content.Shop.Count)
            {
                return cached.Offers;
            }

            var stock = new ShopStock
            {
                Content = Content, Depth = depth, Room = player.Character.TownRoom, Count = Content.Shop.Count
            };
            if (Content.Shop.Count > 0)
            {
                foreach (var entry in Content.Shop)
                {
                    stock.Offers.Add(new ShopOffer
                    {
                        Id = entry.ItemId,
                        Item = CreateShopItem(entry.ItemId, player),
                        Price = entry.Price
                    });
                }
            }
            else
            {
                var potion = LootGenerator.CreatePotion(depth);
                stock.Offers.Add(new ShopOffer { Id = EntityLabel.ItemId(potion), Item = potion, Price = PotionPrice });
            }

            _shopStock[player.Name] = stock;
            return stock.Offers;
        }

        private Item TakeShopItem(PlayerState player, string itemId)
        {
            var offer = GetShopOffers(player).FirstOrDefault(o => string.Equals(o.Id, itemId, StringComparison.OrdinalIgnoreCase));
            if (offer == null) return CreateShopItem(itemId, player);
            var item = offer.Item.Clone();
            item.Source = "shop";
            offer.Item = CreateShopItem(itemId, player);
            return item;
        }

        private string ItemText(Item item, string lang, bool stats = false)
        {
            var template = Content.FindItem(item.ShortId ?? "");
            string name;
            if (Loc.IsChinese(lang))
            {
                name = EffectText.ChineseItemName(item);
                if (string.IsNullOrWhiteSpace(item.ZhName))
                {
                    var translated = "";
                    if (template != null && !string.IsNullOrWhiteSpace(template.Zh) &&
                        (string.Equals(template.Name, item.Name, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(item.Name)))
                        translated = template.Zh;
                    if (translated.Length == 0)
                    {
                        var matches = Content.Items.FirstOrDefault(t => string.Equals(t.Name, item.Name, StringComparison.OrdinalIgnoreCase));
                        if (matches != null) translated = matches.Zh ?? "";
                    }
                    if (translated.Length == 0)
                    {
                        var food = EffectCatalog.Foods?.Find(item.ShortId ?? "");
                        if (food != null) translated = food.Zh;
                    }
                    if (translated.Length == 0)
                    {
                        if (item.Name == Loc.T("en", "item.potion")) translated = Loc.T("zh-TW", "item.potion");
                        else if (item.Name == Loc.T("en", "item.potionStrong")) translated = Loc.T("zh-TW", "item.potionStrong");
                        else if (item.Name == "Potion") translated = "藥水";
                        else if (item.Name == Loc.T("en", "item.starter")) translated = Loc.T("zh-TW", "item.starter");
                    }
                    if (translated.Length > 0)
                    {
                        var copy = item.Clone();
                        copy.ZhName = translated;
                        name = EffectText.ChineseItemName(copy);
                    }
                }
            }
            else
            {
                name = EffectText.EnglishItemName(item);
                if (string.IsNullOrWhiteSpace(name) && template != null) name = template.Name;
            }

            var cleaned = EntityLabel.BaseName(name, EntityLabel.ItemId(item), EffectText.EnglishItemName(item), item.Name, item.Kind.ToString());
            var result = EntityLabel.Format(ColorMarkup.Strip(cleaned), EntityLabel.ItemId(item), 1, 1);
            if (stats)
            {
                if (item.Kind == ItemKind.Weapon)
                    result += Loc.IsChinese(lang) ? "（武器 攻擊+" + item.AtkBonus + "）" : " (weapon ATK+" + item.AtkBonus + ")";
                else if (item.Kind == ItemKind.Armor)
                    result += Loc.IsChinese(lang) ? "（護甲 防禦+" + item.DefBonus + "）" : " (armor DEF+" + item.DefBonus + ")";
                else if (item.Kind == ItemKind.Potion)
                    result += Loc.IsChinese(lang) ? "（回復 " + item.HealAmount + " HP）" : " (restores " + item.HealAmount + " HP)";
                result += EffectText.SocketMark(item);
                result += ColorMarkup.Strip(EffectText.TagsForItem(item, lang));
            }

            return result;
        }

        private string ColoredItemText(Item item, string lang, bool stats = false) =>
            ColorMarkup.Wrap("item", ItemText(item, lang, stats));

        private int SellPrice(Item item)
        {
            var shop = Content.Shop.FirstOrDefault(e => string.Equals(e.ItemId, item.ShortId, StringComparison.OrdinalIgnoreCase));
            double value;
            if (shop != null)
            {
                value = Math.Max(1, shop.Price);
            }
            else
            {
                var food = EffectCatalog.Foods?.Find(item.ShortId ?? "");
                var gem = EffectCatalog.Gems?.FindGem(item.GemId ?? "");
                if (food != null && food.ShopPrice > 0) value = food.ShopPrice;
                else if (gem != null) value = 40;
                else
                {
                    switch (item.Kind)
                    {
                        case ItemKind.Weapon: value = 8 + Math.Max(0, item.BasesStored ? item.BaseAtkBonus : item.AtkBonus) * 4; break;
                        case ItemKind.Armor: value = 8 + Math.Max(0, item.BasesStored ? item.BaseDefBonus : item.DefBonus) * 4; break;
                        case ItemKind.Potion: value = 10; break;
                        case ItemKind.Food: value = 6; break;
                        default:
                            value = !string.IsNullOrEmpty(item.ScrollKind) ? 30 :
                                (new[] { "ruby", "sapphire", "emerald", "topaz", "diamond", "cloudy-emerald" }.Contains(item.ShortId) ? 30 : 6);
                            break;
                    }
                    value += Math.Max(0, Math.Min(20, item.Depth - 1));
                }
            }

            var rank = Math.Max(0, EffectCatalog.Quality.RankOf(item.QualityId));
            var multiplier = (1.0 + 0.20 * rank) * (1.0 + 0.25 * Math.Max(0, item.UpgradeLevel));
            if (item.Anomaly) multiplier *= 2.0;
            multiplier *= 1.0 + 0.15 * (item.Enchantments?.Count ?? 0) + 0.15 * (item.Sockets?.Count ?? 0);
            if (item.Modifiers != null && item.Modifiers.Count > 0 && item.ValueMul > 0)
                multiplier *= Math.Min(3.0, item.ValueMul);

            var price = Math.Max(1, (int)Math.Floor(Math.Min(10000000, value * multiplier * 0.4)));

            // Purchasing and immediately reselling shop goods must never create gold.
            if (shop != null && string.Equals(item.Source, "shop", StringComparison.OrdinalIgnoreCase))
            {
                var originalRank = Math.Max(0, EffectCatalog.Quality.RankOf(shop.QualityId));
                var original = Math.Max(1, shop.Price);
                var cap = Math.Max(1, original / 2);
                // Only improvements beyond a normal shop purchase add to the resale cap.
                var extra = 1.0 + 0.2 * Math.Max(0, rank - originalRank);
                extra *= 1.0 + 0.25 * Math.Max(0, item.UpgradeLevel);
                if (item.Anomaly) extra *= 2.0;
                extra *= 1.0 + 0.15 * (item.Enchantments?.Count ?? 0) + 0.15 * (item.Sockets?.Count ?? 0);
                var hasImprovements = item.UpgradeLevel > 0 || item.Anomaly ||
                                      (item.Enchantments?.Count ?? 0) > 0 || (item.Sockets?.Count ?? 0) > 0;
                if (hasImprovements)
                    cap = Math.Max(cap, (int)Math.Floor(Math.Min(10000000, original * 0.5 * extra)));
                else
                    cap = Math.Min(cap, Math.Max(1, original - 1));
                price = Math.Min(price, cap);
            }

            return Math.Max(1, price);
        }

        private bool NeedsSaleConfirmation(Item item)
        {
            return item.Anomaly || EffectCatalog.Quality.RankOf(item.QualityId) >= 2 ||
                   item.UpgradeLevel > 0 || (item.Enchantments?.Count ?? 0) > 0 ||
                   (item.Sockets?.Count ?? 0) > 0 || SellPrice(item) >= 25;
        }

        private static void ShopFail(CommandResult result, PlayerState player, string text)
        {
            result.Add(player.Name, text);
            result.Ok = false;
        }

        private void Sell(CommandResult result, PlayerState player, string argument)
        {
            var lang = Lang(player);
            var arg = (argument ?? "").Trim();
            if (!AtShop(player))
            {
                _pendingSales.Remove(player.Name);
                ShopFail(result, player, Loc.T(lang, "sell.shopOnly"));
                return;
            }

            if (arg.Length == 0)
            {
                _pendingSales.Remove(player.Name);
                var lines = player.Character.Inventory.Select((item, i) =>
                    ColoredItemText(item, lang) + "  " + Loc.F(lang, "sell.gold", SellPrice(item))).ToList();
                result.Add(player.Name, lines.Count == 0
                    ? Loc.T(lang, "sell.empty")
                    : Loc.T(lang, "sell.usage") + "\n" + string.Join("\n", lines));
                return;
            }

            if (string.Equals(arg, "cancel", StringComparison.OrdinalIgnoreCase))
            {
                _pendingSales.Remove(player.Name);
                result.Add(player.Name, Loc.T(lang, "sell.cancelled"));
                return;
            }

            if (player.BattleId != null)
            {
                ShopFail(result, player, Loc.T(lang, "sell.combat"));
                return;
            }

            if (string.Equals(arg, "confirm", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("confirm ", StringComparison.OrdinalIgnoreCase) ||
                arg.EndsWith(" confirm", StringComparison.OrdinalIgnoreCase))
            {
                var suffix = arg.StartsWith("confirm ", StringComparison.OrdinalIgnoreCase) ? arg.Substring(8).Trim() :
                    arg.EndsWith(" confirm", StringComparison.OrdinalIgnoreCase) ? arg.Substring(0, arg.Length - 8).Trim() : "";
                if (!_pendingSales.TryGetValue(player.Name, out var pending))
                {
                    ShopFail(result, player, Loc.T(lang, "sell.noPending"));
                    return;
                }

                _pendingSales.Remove(player.Name);
                if (pending.ExpiresAtMs < _state.Clock.NowMs || !player.Character.Inventory.Contains(pending.Item) ||
                    ReferenceEquals(player.Character.Weapon, pending.Item) || ReferenceEquals(player.Character.Armor, pending.Item))
                {
                    ShopFail(result, player, Loc.T(lang, "sell.expired"));
                    return;
                }

                if (suffix.Length > 0 &&
                    !string.Equals(suffix, "#" + pending.Item.Id, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(suffix, EntityLabel.ItemId(pending.Item), StringComparison.OrdinalIgnoreCase))
                {
                    ShopFail(result, player, Loc.T(lang, "sell.noPending"));
                    return;
                }

                if (SellPrice(pending.Item) != pending.Price)
                {
                    ShopFail(result, player, Loc.T(lang, "sell.expired"));
                    return;
                }

                CompleteSale(result, player, pending.Item);
                return;
            }

            _pendingSales.Remove(player.Name);
            var inventory = player.Character.Inventory;
            var equipped = new[] { player.Character.Weapon, player.Character.Armor }.Where(i => i != null).Select(i => i!).ToList();
            Item? selected = null;
            if (arg.StartsWith("#", StringComparison.Ordinal))
            {
                var id = arg.Substring(1);
                selected = inventory.FirstOrDefault(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase) && !equipped.Contains(i));
                if (selected == null)
                {
                    var worn = equipped.FirstOrDefault(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase));
                    ShopFail(result, player, worn != null
                        ? Loc.F(lang, "sell.equipped", ItemText(worn, lang))
                        : Loc.T(lang, "error.noItem"));
                    return;
                }
            }
            else
            {
                var available = inventory.Where(i => !equipped.Contains(i)).ToList();
                var wornExact = equipped.FirstOrDefault(i =>
                    string.Equals(arg, i.ShortId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, i.Name, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(i.ZhName) && string.Equals(arg, i.ZhName, StringComparison.OrdinalIgnoreCase)));
                if (string.Equals(arg, "equipped", StringComparison.OrdinalIgnoreCase) ||
                    (wornExact != null && !available.Any(i => string.Equals(i.ShortId, wornExact.ShortId, StringComparison.OrdinalIgnoreCase))))
                {
                    if (wornExact != null)
                    {
                        ShopFail(result, player, Loc.F(lang, "sell.equipped", ItemText(wornExact, lang)));
                        return;
                    }
                    if (string.Equals(arg, "equipped", StringComparison.OrdinalIgnoreCase))
                    {
                        ShopFail(result, player, Loc.T(lang, "sell.equippedGeneric"));
                        return;
                    }
                }

                var exact = available.Where(i =>
                    string.Equals(arg, i.ShortId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, i.Name, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(i.ZhName) && string.Equals(arg, i.ZhName, StringComparison.OrdinalIgnoreCase))).ToList();

                // An explicit exact id selects the first bag item; indexed ids remain supported.
                if (exact.Count > 0)
                {
                    selected = exact[0];
                }
                else
                {
                    var match = TargetResolver.Resolve(available, TargetResolver.ItemIds, arg, lang);
                    if (match.Success && match.Value != null) selected = match.Value;
                    else
                    {
                        var worn = TargetResolver.Resolve(equipped, TargetResolver.ItemIds, arg, lang);
                        if (worn.Success && worn.Value != null)
                        {
                            ShopFail(result, player, Loc.F(lang, "sell.equipped", ItemText(worn.Value, lang)));
                            return;
                        }

                        ShopFail(result, player, string.IsNullOrWhiteSpace(match.Error) ? Loc.T(lang, "error.noItem") : match.Error);
                        return;
                    }
                }
            }

            if (selected == null)
            {
                ShopFail(result, player, Loc.T(lang, "error.noItem"));
                return;
            }

            if (NeedsSaleConfirmation(selected))
            {
                var price = SellPrice(selected);
                _pendingSales[player.Name] = new PendingSale
                {
                    Item = selected, Price = price, ExpiresAtMs = _state.Clock.NowMs + 60000
                };
                result.Add(player.Name, Loc.F(lang, "sell.confirm", ColoredItemText(selected, lang), price));
                return;
            }

            CompleteSale(result, player, selected);
        }

        private void CompleteSale(CommandResult result, PlayerState player, Item item)
        {
            var lang = Lang(player);
            var price = SellPrice(item);
            if (!player.Character.Inventory.Remove(item))
            {
                ShopFail(result, player, Loc.T(lang, "sell.expired"));
                return;
            }

            player.Character.Gold = (int)Math.Min(int.MaxValue, (long)player.Character.Gold + price);
            var bonus = new List<string>();
            var zh = Loc.IsChinese(lang);
            if (EffectCatalog.Quality.RankOf(item.QualityId) > 0) bonus.Add(zh ? "品質良好" : "good quality");
            if (item.UpgradeLevel > 0) bonus.Add(zh ? "經過強化" : "upgraded");
            if (item.Anomaly) bonus.Add(zh ? "帶有異常力量" : "anomalous");
            result.Add(player.Name, Loc.F(lang, "sell.done", ColoredItemText(item, lang), price, player.Character.Gold) +
                (bonus.Count > 0 ? Loc.F(lang, "sell.bonus", string.Join(zh ? "、" : ", ", bonus)) : ""));
        }

        private void AddSellOffers(PlayContext ctx, PlayerState player)
        {
            foreach (var item in player.Character.Inventory)
            {
                if (ReferenceEquals(item, player.Character.Weapon) || ReferenceEquals(item, player.Character.Armor)) continue;
                var marked = ColoredItemText(item, Lang(player));
                var price = SellPrice(item);
                var confirm = NeedsSaleConfirmation(item);
                ctx.Sell.Add(new PlayShopGood
                {
                    Id = EntityLabel.ItemId(item),
                    Name = ColorMarkup.Strip(marked),
                    Markup = ColorMarkup.ToAnsi(marked, true),
                    Price = price,
                    Command = "sell #" + item.Id,
                    NeedsConfirmation = confirm,
                    ConfirmCommand = "sell confirm #" + item.Id
                });
            }
        }
    }
}
