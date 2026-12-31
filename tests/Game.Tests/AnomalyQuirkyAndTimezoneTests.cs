using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Server;
using Xunit;

namespace Game.Tests
{
    public sealed class AnomalyQuirkyAndTimezoneTests
    {
        private static string RepoContentDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "content");
                if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "world.json")))
                    return candidate;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate content/ folder.");
        }

        [Fact]
        public void Quirky_statuses_use_dedicated_quirky_colour_and_order_after_normal_and_before_food()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(1401, clock, 1000);
            var pack = new ContentFolderStore(RepoContentDir()).Load();
            Assert.Null(world.ApplyContent(pack));

            // Every quirky status uses the dedicated "quirky" colour category (neither positive nor negative)
            Assert.Equal(20, pack.QuirkyStatuses.Statuses.Count);
            Assert.True(pack.Colors.Codes.ContainsKey("quirky"));
            foreach (var q in pack.QuirkyStatuses.Statuses)
            {
                Assert.Equal("quirky", q.ColorKey);
                Assert.True(q.DefaultDurationMs > 0, $"Quirky status {q.Id} must have a positive duration.");
            }

            // Display order: normal positive/negative -> quirky -> food (ALWAYS last!)
            var now = clock.NowMs;
            var mixed = new List<ActiveStatus>
            {
                new ActiveStatus { Id = "food-guava", ExpiresAtMs = now + 60_000 },
                new ActiveStatus { Id = "echoing", ExpiresAtMs = now + 45_000 },
                new ActiveStatus { Id = "haste", ExpiresAtMs = now + 20_000 },
            };
            var ordered = EffectText.OrderStatusesForDisplay(mixed, pack.QuirkyStatuses, now);
            Assert.Equal("haste", ordered[0].Id);
            Assert.Equal("echoing", ordered[1].Id);
            Assert.Equal("food-guava", ordered[2].Id);

            // Qualitative remaining time contains ZERO numbers
            var tagLineEn = EffectText.FormatOrderedStatusTags(mixed, pack.QuirkyStatuses, "en", now);
            var tagLineZh = EffectText.FormatOrderedStatusTags(mixed, pack.QuirkyStatuses, "zh-TW", now);
            Assert.Contains("\u001equirky\u001f", tagLineEn);
            Assert.DoesNotMatch(@"\d", tagLineEn);
            Assert.DoesNotMatch(@"\d", tagLineZh);
            Assert.Equal("fading", EffectText.FormatRemainingTimeQualitative(5_000, "en"));
            Assert.Equal("waning", EffectText.FormatRemainingTimeQualitative(20_000, "en"));
            Assert.Equal("lingering", EffectText.FormatRemainingTimeQualitative(60_000, "en"));
            Assert.Equal("steady", EffectText.FormatRemainingTimeQualitative(120_000, "en"));
        }

        [Fact]
        public void Anomaly_item_quirky_property_displays_qualitatively_triggers_invokes_and_clears_on_rescue()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(1402, clock, 1000);
            var pack = new ContentFolderStore(RepoContentDir()).Load();
            Assert.Null(world.ApplyContent(pack));

            var ch = Character.CreateNew("Wielder");
            ch.Gold = 5000;
            ch.Area = AreaKind.Town;
            ch.TownRoom = TownRoom.Tavern;
            ch.Mana = 30; ch.MaxMana = 30;
            ch.Hp = 60; ch.MaxHp = 60;
            world.Join(ch);
            var p = world.GetPlayer("Wielder")!;

            // Triggered passive Anomaly weapon
            var sword = new Item
            {
                Id = "anom-blade",
                Name = "Oddblade",
                Kind = ItemKind.Weapon,
                Anomaly = true,
                QuirkyProperty = new ItemQuirkyProperty
                {
                    StatusId = "echoing",
                    Mode = "triggered",
                    Trigger = "on-crit"
                }
            };
            ch.Weapon = sword;
            var descEn = EffectText.DescribeEffects(sword, "en", ch);
            var descZh = EffectText.DescribeEffects(sword, "zh-TW", ch);
            Assert.Contains("\u001equirky\u001f", descEn);
            Assert.Contains("Echoing", descEn);
            Assert.DoesNotMatch(@"\d", EffectText.FormatItemQuirkyLine(sword.QuirkyProperty, pack.QuirkyStatuses, "en"));
            Assert.DoesNotMatch(@"\d", EffectText.FormatItemQuirkyLine(sword.QuirkyProperty, pack.QuirkyStatuses, "zh-TW"));
            Assert.Contains("迴響", descZh);

            var trigRes = new CommandResult();
            Assert.True(world.TriggerEquippedQuirkyPassives(trigRes, p, "on-crit"));
            Assert.True(world.HasQuirkyStatus(ch, "echoing"));

            // Active invoke item + cooldown + failure backlash on evil/mighty
            var wand = new Item
            {
                Id = "anom-wand",
                Name = "Riftwand",
                Kind = ItemKind.Weapon,
                Anomaly = true,
                QuirkyProperty = new ItemQuirkyProperty
                {
                    StatusId = "cursed-luck",
                    Mode = "active",
                    CooldownMs = 30_000,
                    IsEvilOrMighty = true
                }
            };
            ch.Inventory.Add(wand);

            var invOk = new CommandResult();
            Assert.True(world.HandleInvokeItem(invOk, p, "Riftwand", forceSuccess: true));
            Assert.True(world.HasQuirkyStatus(ch, "cursed-luck"));

            // Immediate second invoke blocked by cooldown
            var invCd = new CommandResult();
            Assert.False(world.HandleInvokeItem(invCd, p, "Riftwand", forceSuccess: true));

            // Advance past cooldown -> evil/mighty failure triggers backlash!
            clock.Advance(35_000);
            var hpBefore = ch.Hp;
            var invFail = new CommandResult();
            Assert.False(world.HandleInvokeItem(invFail, p, "Riftwand", forceSuccess: false));
            Assert.True(ch.Hp < hpBefore);

            // Rescue removes QuirkyProperty along with Anomaly grade!
            var rescueRes = world.ExecuteText("Wielder", "rescue Riftwand");
            Assert.True(rescueRes.Ok);
            Assert.False(wand.Anomaly);
            Assert.Null(wand.QuirkyProperty);
        }

        [Fact]
        public void Per_player_timezone_command_and_realtime_windows_evaluate_independently()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(1403, clock, 1000);
            var pack = new ContentFolderStore(RepoContentDir()).Load();
            Assert.Null(world.ApplyContent(pack));

            // Verify timed class skills have positive durations
            var timedSkills = pack.ClassSkills.Skills.Where(sk => sk.Id.Contains("summon") || sk.Id.Contains("tame") || sk.Id.Contains("raise") || sk.Id.Contains("ward") || sk.Id.Contains("curse")).ToList();
            Assert.NotEmpty(timedSkills);
            foreach (var s in timedSkills)
            {
                Assert.True(s.DurationMs > 0, $"Timed class skill {s.Id} must have a positive durationMs.");
            }

            var taipei = Character.CreateNew("TaipeiPlayer");
            var newYork = Character.CreateNew("NyPlayer");
            world.Join(taipei);
            world.Join(newYork);

            Assert.Equal("Asia/Taipei", taipei.TimeZoneId);
            var showRes = world.ExecuteText("TaipeiPlayer", "timezone");
            Assert.Contains("Asia/Taipei", string.Join(" ", showRes.Messages.Select(m => m.Text)));

            var setRes = world.ExecuteText("NyPlayer", "timezone America/New_York");
            Assert.True(setRes.Ok);
            Assert.Equal("America/New_York", newYork.TimeZoneId);

            var badRes = world.ExecuteText("NyPlayer", "timezone Mars/Olympus_Mons");
            Assert.False(badRes.Ok);

            // At 15:00 UTC: Taipei (UTC+8) is 23:00 (night!), while New York (UTC-5 in winter) is 10:00 (day!)
            var utcInstant = new DateTimeOffset(2026, 12, 31, 15, 0, 0, TimeSpan.Zero);
            Assert.Equal("night", GameWorld.GetPlayerTimeOfDay(taipei, utcInstant));
            Assert.Equal("day", GameWorld.GetPlayerTimeOfDay(newYork, utcInstant));
            Assert.True(GameWorld.IsPlayerAtNight(taipei, utcInstant));
            Assert.False(GameWorld.IsPlayerAtNight(newYork, utcInstant));

            // Night-only skill is usable by TaipeiPlayer at 15:00 UTC, NOT by NyPlayer!
            var nightWindow = new List<string> { "night" };
            Assert.True(GameWorld.IsSkillAllowedInTimeWindow(taipei, nightWindow, utcInstant));
            Assert.False(GameWorld.IsSkillAllowedInTimeWindow(newYork, nightWindow, utcInstant));

            // Triggered passive with "at-night" fires for TaipeiPlayer, not NyPlayer at 15:00 UTC
            taipei.Weapon = new Item { Id = "nw1", Name = "Moonblade", Kind = ItemKind.Weapon, Anomaly = true, QuirkyProperty = new ItemQuirkyProperty { StatusId = "ghostly", Mode = "triggered", Trigger = "at-night" } };
            newYork.Weapon = new Item { Id = "nw2", Name = "Moonblade", Kind = ItemKind.Weapon, Anomaly = true, QuirkyProperty = new ItemQuirkyProperty { StatusId = "ghostly", Mode = "triggered", Trigger = "at-night" } };
            Assert.True(world.TriggerEquippedQuirkyPassives(new CommandResult(), world.GetPlayer("TaipeiPlayer")!, "at-night", utcInstant));
            Assert.False(world.TriggerEquippedQuirkyPassives(new CommandResult(), world.GetPlayer("NyPlayer")!, "at-night", utcInstant));
        }
    }
}
