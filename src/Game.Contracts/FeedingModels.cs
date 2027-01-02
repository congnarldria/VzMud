using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed class NpcTaste
    {
        public double BaselineMood { get; set; }
        public List<string> Liked { get; set; } = new List<string>();
        public List<string> Disliked { get; set; } = new List<string>();
        public List<string> Neutral { get; set; } = new List<string>();
        public List<string> Allergies { get; set; } = new List<string>();
        public Dictionary<string, double> TimeOfDayMood { get; set; } = new Dictionary<string, double>();
    }

    public sealed class FeedingTimePeriod
    {
        public string Id { get; set; } = "";
        public int StartHour { get; set; }
        public int EndHour { get; set; }
        public double Mood { get; set; }
    }

    public sealed class FeedingMessage
    {
        public string FeederEn { get; set; } = "";
        public string FeederZh { get; set; } = "";
        public string RoomEn { get; set; } = "";
        public string RoomZh { get; set; } = "";
        public string TargetEn { get; set; } = "";
        public string TargetZh { get; set; } = "";
    }

    public sealed class NpcFoodBuff
    {
        public double AtkMul { get; set; } = 1;
        public double DefMul { get; set; } = 1;
        public double SpdMul { get; set; } = 1;
        public int RegenPerTick { get; set; }
        public string DescriptionEn { get; set; } = "";
        public string DescriptionZh { get; set; } = "";
    }

    public sealed class FeedingState
    {
        public double Mood { get; set; }
        public long LastDriftMs { get; set; }
        public long LastAttackMs { get; set; } = -1;
        public List<string> RandomAllergies { get; set; } = new List<string>();
        public List<string> KnownAllergies { get; set; } = new List<string>();
        public BilingualText LastTargetMessage { get; set; } = new BilingualText();
    }

    public sealed class FeedingConfig
    {
        public double BaseAcceptance { get; set; } = 0.60;
        public double MoodAcceptanceWeight { get; set; } = 0.55;
        public double LikedAcceptance { get; set; } = 0.30;
        public double NeutralAcceptance { get; set; } = 0;
        public double DislikedAcceptance { get; set; } = -0.40;
        public double FightingAcceptance { get; set; } = -0.25;
        public double MinAcceptance { get; set; } = 0.02;
        public double MaxAcceptance { get; set; } = 0.98;
        public double LikedMood { get; set; } = 25;
        public double NeutralMood { get; set; } = 8;
        public double DislikedMood { get; set; } = -5;
        public double AttackMood { get; set; } = -45;
        public double HitMood { get; set; } = -10;
        public int HitMoodCooldownMs { get; set; } = 30000;
        public double AllergyMood { get; set; } = -30;
        public int MoodDriftIntervalMs { get; set; } = 60000;
        public double MoodDrift { get; set; } = 8;
        public double MoodRecovery { get; set; } = 0.10;
        /// <summary>Chance rolled once per NPC and food for an additional hidden allergy.</summary>
        public double RandomAllergyChance { get; set; } = 0.02;
        public double KnownAllergyRefusalChance { get; set; } = 0.85;
        public int AllergyDurationMs { get; set; } = 90000;
        public double AllergyAtkMul { get; set; } = 0.95;
        public double AllergyDefMul { get; set; } = 0.95;
        public List<FeedingTimePeriod> TimePeriods { get; set; } = new List<FeedingTimePeriod>();
        public NpcTaste DefaultTaste { get; set; } = new NpcTaste();
        public Dictionary<string, NpcTaste> Npcs { get; set; } = new Dictionary<string, NpcTaste>();
        public Dictionary<string, NpcFoodBuff> Buffs { get; set; } = new Dictionary<string, NpcFoodBuff>();
        public Dictionary<string, FeedingMessage> Messages { get; set; } = new Dictionary<string, FeedingMessage>();
        public List<Dictionary<string, BilingualText>> AllergyReactions { get; set; } = new List<Dictionary<string, BilingualText>>();

        public NpcTaste TasteFor(string templateId)
        {
            if (Npcs != null)
                foreach (var pair in Npcs)
                    if (string.Equals(pair.Key, templateId, StringComparison.OrdinalIgnoreCase) && pair.Value != null)
                        return pair.Value;
            return DefaultTaste ?? new NpcTaste();
        }

        public string? Validate(List<FoodDef> foods)
        {
            bool Chance(double x) => x >= 0 && x <= 1;
            if (!Chance(BaseAcceptance) || !Chance(MinAcceptance) || !Chance(MaxAcceptance) ||
                MinAcceptance > MaxAcceptance || !Chance(RandomAllergyChance) || !Chance(KnownAllergyRefusalChance))
                return "Feeding probabilities must be between 0 and 1.";
            if (MoodDriftIntervalMs <= 0 || AllergyDurationMs <= 0 || HitMoodCooldownMs < 0 ||
                MoodDrift < 0 || !Chance(MoodRecovery))
                return "Feeding durations or mood drift are invalid.";
            if (TimePeriods == null || Npcs == null || DefaultTaste == null || Buffs == null || Messages == null || AllergyReactions == null)
                return "Feeding settings cannot be null.";
            foreach (var p in TimePeriods)
                if (p == null || string.IsNullOrWhiteSpace(p.Id) || p.StartHour < 0 || p.StartHour > 24 || p.EndHour < 0 || p.EndHour > 24)
                    return "Invalid feeding time period.";
            var ids = new HashSet<string>(foods.Select(f => f.Id), StringComparer.OrdinalIgnoreCase);
            foreach (var pair in Npcs.Concat(new[] { new KeyValuePair<string, NpcTaste>("default", DefaultTaste) }))
            {
                var t = pair.Value;
                if (t == null || t.Liked == null || t.Disliked == null || t.Neutral == null || t.Allergies == null || t.TimeOfDayMood == null)
                    return "Invalid feeding taste: " + pair.Key;
                foreach (var id in t.Liked.Concat(t.Disliked).Concat(t.Neutral).Concat(t.Allergies))
                    if (!ids.Contains(id)) return "Unknown food " + id + " in feeding taste " + pair.Key;
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var id in t.Liked.Concat(t.Disliked).Concat(t.Neutral))
                    if (!seen.Add(id)) return "Duplicate taste for " + id + " in " + pair.Key;
            }
            foreach (var pair in Buffs)
                if (!ids.Contains(pair.Key) || pair.Value == null) return "Invalid NPC food buff: " + pair.Key;
            foreach (var pair in Messages)
            {
                var m = pair.Value;
                if (m == null || new[] { m.FeederEn, m.FeederZh, m.RoomEn, m.RoomZh, m.TargetEn, m.TargetZh }.Any(string.IsNullOrWhiteSpace))
                    return "Feeding message " + pair.Key + " needs three perspectives in both languages.";
            }
            foreach (var reaction in AllergyReactions)
            {
                if (reaction == null) return "Invalid allergy reaction.";
                foreach (var p in new[] { "feeder", "room", "target" })
                    if (!reaction.TryGetValue(p, out var text) || text == null || string.IsNullOrWhiteSpace(text.En) || string.IsNullOrWhiteSpace(text.Zh))
                        return "Allergy reactions need three perspectives in both languages.";
            }
            return null;
        }
    }
}
