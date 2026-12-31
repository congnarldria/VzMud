using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game.Core;
using Game.Server;
using Xunit;

namespace Game.Tests
{
    public sealed class SkillsCompanionsAndNpcClassesTests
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
        public void Every_class_has_unique_reachable_skills_with_zero_orphans_and_qualitative_bilingual_descriptions()
        {
            var pack = new ContentFolderStore(RepoContentDir()).Load();
            Assert.True(pack.Classes.Classes.Count >= 69); // 61 tree + 8 permanent NPC classes
            Assert.True(pack.ClassSkills.Skills.Count >= 35);

            var seenSets = new HashSet<string>();
            var usedSkills = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var c in pack.Classes.Classes)
            {
                Assert.NotEmpty(c.LearnableSkills);
                var sig = string.Join(",", c.LearnableSkills.Select(s => s.SkillId).OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
                Assert.True(seenSets.Add(sig), $"Duplicate skill allocation found on class {c.Id}");
                foreach (var slot in c.LearnableSkills)
                {
                    var def = pack.ClassSkills.Find(slot.SkillId);
                    Assert.NotNull(def);
                    Assert.InRange(slot.UnlockLevel, 1, 99);
                    Assert.InRange(slot.MaxLevel, 1, 10);
                    usedSkills.Add(def!.Id);
                }
            }

            foreach (var s in pack.ClassSkills.Skills)
            {
                Assert.Contains(s.Id, usedSkills); // zero orphans
                Assert.False(string.IsNullOrWhiteSpace(s.En));
                Assert.False(string.IsNullOrWhiteSpace(s.Zh));
                Assert.DoesNotContain("%", s.DescEn);
                Assert.DoesNotContain("%", s.DescZh);
            }
        }

        [Fact]
        public void Xp_based_skill_training_spends_current_level_xp_never_delevels_and_respects_caps()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(1101, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            var ch = Character.CreateNew("Trainee");
            ch.Exp = 100;
            ch.Gold = 100;
            world.Join(ch);

            // Passerby can train read-tracks up to cap 2 using XP
            var t1 = world.ExecuteText("Trainee", "train read-tracks");
            Assert.True(t1.Ok);
            Assert.Equal(1, ch.SkillLevels["read-tracks"]);
            Assert.True(ch.Exp < 100);
            Assert.Equal(1, ch.Level); // never de-levels

            var t2 = world.ExecuteText("Trainee", "train read-tracks");
            Assert.True(t2.Ok);
            Assert.Equal(2, ch.SkillLevels["read-tracks"]);

            // Cap reached (Passerby maxLevel = 2)
            ch.Exp = 500;
            var t3 = world.ExecuteText("Trainee", "train read-tracks");
            Assert.False(t3.Ok);
        }

        [Fact]
        public void Upgrade_skills_boost_chance_clamped_5_to_95_and_mystery_skills_reveal_per_player()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(1102, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            var ch = Character.CreateNew("Crafter");
            ch.SkillLevels["blessed-hands"] = 3;
            ch.SkillLevels["steady-ritual"] = 2;
            ch.SkillLevels["rift-resonance"] = 1;
            world.Join(ch);

            var p = world.GetPlayer("Crafter")!;
            var baseCh = 0.50;
            var withPassive = world.ComputeFinalUpgradeChance(p, baseCh);
            Assert.True(withPassive > baseCh);

            world.TryActivateSteadyRitual(new CommandResult(), p);
            var withRitual = world.ComputeFinalUpgradeChance(p, baseCh);
            Assert.True(withRitual > withPassive);
            Assert.Equal(0.95, world.ComputeFinalUpgradeChance(p, 0.99)); // clamped at 95%

            // Mystery skill hidden until triggered
            Assert.DoesNotContain("rift-resonance", ch.RevealedMysterySkills);
            var revRes = new CommandResult();
            world.TryRevealMysterySkill(revRes, p, "large-rift");
            Assert.Contains("rift-resonance", ch.RevealedMysterySkills);
            Assert.Contains("awakens", string.Join(" ", revRes.Messages.Select(m => m.Text)), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Permanent_npc_class_requires_confirm_delevel_unequips_gear_and_companions_desummon_on_logout()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(1103, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            var ch = Character.CreateNew("ApprenticeA");
            ch.Level = 20;
            ch.Gold = 500;
            ch.SkillLevels["summon-spirit"] = 2;
            world.Join(ch);

            // First call asks for confirmation
            var ask = world.ExecuteText("ApprenticeA", "apprentice npc-smith");
            Assert.True(ask.Ok);
            Assert.False(ch.PermanentClass);

            // Confirm applies permanent NPC class
            var conf = world.ExecuteText("ApprenticeA", "apprentice confirm");
            Assert.True(conf.Ok);
            Assert.Equal("npc-smith", ch.ClassId);
            Assert.True(ch.PermanentClass);

            // Cannot change again
            Assert.False(world.ExecuteText("ApprenticeA", "apprentice npc-trapper").Ok);

            // De-level keeps class but unequips unmet gear
            ch.Weapon = new Item { Id = "high-blade", Name = "High Blade", Kind = ItemKind.Weapon, RequiredLevel = 20 };
            ch.Level = 19;
            var uRes = new CommandResult();
            world.UnequipUnmetGear(uRes, world.GetPlayer("ApprenticeA")!);
            Assert.Null(ch.Weapon);
            Assert.Equal("npc-smith", ch.ClassId);

            // Summon companion and verify de-summon on logout
            var sum = world.ExecuteText("ApprenticeA", "summon");
            Assert.True(sum.Ok);
            Assert.Single(world.GetPlayer("ApprenticeA")!.Companions);
            world.Leave("ApprenticeA");
            Assert.Empty(world.GetPlayer("ApprenticeA")!.Companions);

            // Deterministic seeded Nation/Region distributor guarantees all nations, ranks, and NPC classes
            var d1 = world.DistributeNpcPlacements(4242);
            var d2 = world.DistributeNpcPlacements(4242);
            Assert.Equal(d1.Count, d2.Count);
            Assert.Contains(d1, p => p.RankId == "grandmaster" && p.GrantsClassId == "npc-smith");
            Assert.Contains(d1, p => p.NationId == "valen");
            Assert.Contains(d1, p => p.NationId == "kaldor");
            Assert.Contains(d1, p => p.NationId == "sable-coast");
        }

        [Fact]
        public void Per_class_skill_affinity_gives_home_classes_high_success_and_foreign_classes_clumsy_success()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(1105, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            var summoner = Character.CreateNew("HomeSum");
            summoner.ClassId = "summoner";
            summoner.SkillLevels["summon-spirit"] = 2;

            var elem = Character.CreateNew("OffSum");
            elem.ClassId = "elementalist";
            elem.SkillLevels["summon-spirit"] = 2;

            Assert.Equal("home", world.GetSkillAffinity(summoner, "summon-spirit"));
            Assert.Equal("foreign", world.GetSkillAffinity(elem, "summon-spirit"));
            Assert.True(world.ComputeSkillSuccessChance(summoner, "summon-spirit") > world.ComputeSkillSuccessChance(elem, "summon-spirit") + 0.30);
            Assert.Equal("Natural Talent", GameWorld.QualitativeAffinityLabel("en", "home"));
            Assert.Equal("Clumsy", GameWorld.QualitativeAffinityLabel("en", "foreign"));
            Assert.Equal("天賦專精", GameWorld.QualitativeAffinityLabel("zh-TW", "home"));
            Assert.Equal("生疏", GameWorld.QualitativeAffinityLabel("zh-TW", "foreign"));
        }
    }
}
