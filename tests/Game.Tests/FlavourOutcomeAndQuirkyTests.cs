using System;
using System.IO;
using System.Linq;
using Game.Core;
using Game.Server;
using Xunit;

namespace Game.Tests
{
    public sealed class FlavourOutcomeAndQuirkyTests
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
        public void Every_skill_in_all_catalogs_has_all_six_bilingual_flavour_lines()
        {
            var pack = new ContentFolderStore(RepoContentDir()).Load();

            Assert.True(pack.ClassSkills.Skills.Count >= 170);
            foreach (var s in pack.ClassSkills.Skills)
                Assert.True(s.Flavour != null && s.Flavour.IsComplete(), $"Incomplete flavour on class skill {s.Id}");

            Assert.True(pack.SpatialSkills.Skills.Count >= 13);
            foreach (var s in pack.SpatialSkills.Skills)
                Assert.True(s.Flavour != null && s.Flavour.IsComplete(), $"Incomplete flavour on spatial skill {s.Id}");

            Assert.True(pack.Skills.Skills.Count >= 399);
            foreach (var s in pack.Skills.Skills)
                Assert.True(s.Flavour != null && s.Flavour.IsComplete(), $"Incomplete flavour on anomaly skill {s.Id}");
        }

        [Fact]
        public void Normal_failure_gives_mana_refund_and_insight_pity_stack_while_evil_or_mighty_triggers_backlash()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(1301, clock, 1000);
            var pack = new ContentFolderStore(RepoContentDir()).Load();
            Assert.Null(world.ApplyContent(pack));

            var ch = Character.CreateNew("Invoker");
            ch.ClassId = "elementalist";
            ch.SkillLevels["summon-spirit"] = 1;
            ch.Mana = 10; ch.MaxMana = 30;
            ch.Hp = 50; ch.MaxHp = 50;
            world.Join(ch);
            var p = world.GetPlayer("Invoker")!;

            var sumDef = pack.ClassSkills.Find("summon-spirit")!;
            var beforeRate = world.ComputeSkillSuccessWithInsight(ch, "summon-spirit");
            var failRes = new CommandResult();
            var ok = world.ResolveSkillCastOutcome(failRes, p, "summon-spirit", manaCost: 14, tags: sumDef.Tags, flavour: sumDef.Flavour, forceSuccess: false);
            Assert.False(ok);
            Assert.True(ch.Mana > 10); // partial mana refund!
            Assert.Equal(1, ch.SkillInsightStacks["summon-spirit"]);
            Assert.True(world.ComputeSkillSuccessWithInsight(ch, "summon-spirit") > beforeRate);
            Assert.Contains("chicken", string.Join(" ", failRes.Messages.Select(m => m.Text)), StringComparison.OrdinalIgnoreCase);

            // Success resets insight stack to 0
            world.ResolveSkillCastOutcome(new CommandResult(), p, "summon-spirit", manaCost: 14, tags: sumDef.Tags, flavour: sumDef.Flavour, forceSuccess: true);
            Assert.Equal(0, ch.SkillInsightStacks["summon-spirit"]);

            // Evil skill failure triggers backlash (self-damage + mana burn, no refund, never relocates or de-levels)
            var necroDef = pack.ClassSkills.Find("raise-undead")!;
            Assert.Contains("evil", necroDef.Tags);
            var hpBefore = ch.Hp;
            var manaBefore = ch.Mana;
            var lvBefore = ch.Level;
            var xBefore = ch.X;
            var backRes = new CommandResult();
            world.ResolveSkillCastOutcome(backRes, p, "raise-undead", manaCost: 12, tags: necroDef.Tags, flavour: necroDef.Flavour, forceSuccess: false);
            Assert.True(ch.Hp < hpBefore);
            Assert.True(ch.Mana < manaBefore);
            Assert.Equal(lvBefore, ch.Level);
            Assert.Equal(xBefore, ch.X);
            Assert.Contains("backlash", string.Join(" ", backRes.Messages.Select(m => m.Text)), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Twenty_bilingual_quirky_statuses_load_and_active_effects_work_without_relocating()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(1302, clock, 1000);
            var pack = new ContentFolderStore(RepoContentDir()).Load();
            Assert.Null(world.ApplyContent(pack));

            Assert.Equal(20, pack.QuirkyStatuses.Statuses.Count);
            foreach (var q in pack.QuirkyStatuses.Statuses)
            {
                Assert.False(string.IsNullOrWhiteSpace(q.En));
                Assert.False(string.IsNullOrWhiteSpace(q.Zh));
                Assert.DoesNotContain("%", q.DescEn);
                Assert.DoesNotContain("%", q.DescZh);
            }

            var a = Character.CreateNew("QuirkyA");
            var b = Character.CreateNew("QuirkyB");
            world.Join(a);
            world.Join(b);
            var pa = world.GetPlayer("QuirkyA")!;
            var pb = world.GetPlayer("QuirkyB")!;

            // Reversed flips direction
            world.ApplyQuirkyStatus(pa, "reversed");
            Assert.Equal(Direction.South, world.EffectiveMoveDirection(pa, Direction.North));

            // Chatterbox turns say into gibberish
            world.ApplyQuirkyStatus(pa, "chatterbox");
            Assert.NotEqual("Hello world", world.TransformSayForQuirky(pa, "Hello world"));

            // Hollow Name hides name as ??? to others
            world.ApplyQuirkyStatus(pa, "hollow-name");
            Assert.Equal("???", world.DisplayNameForViewer(pb, pa));
            Assert.Equal("QuirkyA", world.DisplayNameForViewer(pa, pa));

            // Ghostly blocks opening chests
            world.ApplyQuirkyStatus(pa, "ghostly");
            Assert.False(world.CanOpenChestWithQuirky(new CommandResult(), pa));

            // Rift-Touched heals inside a Spatial Rift
            world.ExecuteText("QuirkyA", "enter");
            a.Hp = 40; a.MaxHp = 100;
            world.ApplyQuirkyStatus(pa, "rift-touched");
            world.RecordTileDamage(new CommandResult(), 1, 1, 2000);
            clock.Advance(world.Content.World!.SpatialRift.RiftTickMs);
            world.TickCombat();
            Assert.True(a.Hp > 40);
        }
    }
}
