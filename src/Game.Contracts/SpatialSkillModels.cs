using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>One data-driven tile-targeted spatial skill.</summary>
    public sealed class SpatialSkillDef
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string DescriptionEn { get; set; } = "";
        public string DescriptionZh { get; set; } = "";
        public string TileLineEn { get; set; } = "";
        public string TileLineZh { get; set; } = "";
        public string MapGlyph { get; set; } = "*";
        public string Color { get; set; } = "anomaly";
        public string Effect { get; set; } = "burn";
        public int ManaCost { get; set; } = 6;
        public int CooldownMs { get; set; } = 8000;
        public int DurationMs { get; set; } = 15000;
        public int Range { get; set; } = 2;
        public double Magnitude { get; set; } = 4;
        public bool Stackable { get; set; } = true;
        public bool FriendlyFire { get; set; } = true;
        public List<string> Classes { get; set; } = new List<string>();
        public List<string> Tags { get; set; } = new List<string>();
        public SkillCastFlavour Flavour { get; set; } = new SkillCastFlavour();
    }

    /// <summary>An active persistent effect sitting on a dungeon tile.</summary>
    public sealed class ActiveTileEffect
    {
        public string SkillId { get; set; } = "";
        public string Caster { get; set; } = "";
        public int CasterLevel { get; set; }
        public int CasterAttack { get; set; }
        public long CreatedAtMs { get; set; }
        public long ExpiresAtMs { get; set; }
        public long LastTickMs { get; set; }
        public int LinkedX { get; set; } = -1;
        public int LinkedY { get; set; } = -1;
    }

    /// <summary>Catalog of spatial skills loaded from content/spatial_skills.json.</summary>
    public sealed class SpatialSkillCatalog
    {
        public int MaxEffectsPerTile { get; set; } = 3;
        public List<SpatialSkillDef> Skills { get; set; } = new List<SpatialSkillDef>();

        public SpatialSkillDef? Find(string id)
        {
            if (Skills == null || string.IsNullOrWhiteSpace(id)) return null;
            var key = id.Trim();
            for (var i = 0; i < Skills.Count; i++)
            {
                var s = Skills[i];
                if (string.Equals(s.Id, key, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(s.En, key, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(s.Id.Replace("-", ""), key.Replace("-", "").Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
                {
                    return s;
                }
            }
            return null;
        }

        public bool CanUse(SpatialSkillDef skill, string classId)
        {
            if (skill == null || skill.Classes == null || skill.Classes.Count == 0) return true;
            for (var i = 0; i < skill.Classes.Count; i++)
            {
                if (string.Equals(skill.Classes[i], classId, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public string? Validate()
        {
            if (Skills == null) Skills = new List<SpatialSkillDef>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in Skills)
            {
                if (string.IsNullOrWhiteSpace(s.Id) || string.IsNullOrWhiteSpace(s.En) || string.IsNullOrWhiteSpace(s.Zh))
                    return "Each spatial skill needs id, en, and zh.";
                if (!ids.Add(s.Id))
                    return "Duplicate spatial skill id: " + s.Id;
                if (string.IsNullOrWhiteSpace(s.TileLineEn) || string.IsNullOrWhiteSpace(s.TileLineZh))
                    return "Spatial skill " + s.Id + " needs bilingual tile lines.";
                if (s.DurationMs < 0 || s.Range < 0 || s.ManaCost < 0)
                    return "Spatial skill " + s.Id + " has invalid cost/range/duration.";
            }
            return null;
        }

        public static SpatialSkillCatalog CreateDefault()
        {
            var c = new SpatialSkillCatalog();
            c.Skills.AddRange(new[]
            {
                Make("flame-field", "Flame Field", "烈焰領域", "burn", "The ground here burns.", "地面燃起熊熊烈焰。", "F", "negative", 6, 8000, 15000, 2, 4, true, true,
                    "Ignites a tile, burning all occupants each tick.", "點燃指定格子，每次心跳灼燒格內所有目標。",
                    "elementalist", "star-weaver", "prismatic-sage", "runeblade", "aether-knight"),
                Make("frost-ground", "Frost Ground", "寒霜地面", "slow", "Rime and jagged frost coat the floor here.", "地面覆滿刺骨寒霜，步伐沉重。", "I", "positive", 5, 8000, 16000, 2, 0.35, true, true,
                    "Coats a tile in ice, slowing actions and movement.", "凍結指定格子，減緩行動與移動速度。",
                    "elementalist", "chronomancer", "rift-walker", "astral-scholar"),
                Make("sanctuary", "Sanctuary", "聖域", "sanctuary", "Warm golden light shelters this ground.", "溫暖的金色聖光庇護著這片地面。", "+", "positive", 8, 12000, 18000, 2, 4, false, false,
                    "Heals occupants over time and halts PvP.", "持續治療格內生物並禁止玩家對戰。",
                    "oracle", "seraphic-voice", "dawn-prophet", "warden", "aegis-saint", "harmony-keeper"),
                Make("trap-rune", "Trap Rune", "陷阱符文", "trap", "A faint glowing rune hums beneath the dust.", "灰塵下隱約泛著嗡鳴的陷阱符文。", "^", "anomaly", 5, 6000, 30000, 2, 12, true, true,
                    "Triggers burst damage on the next enemy that enters.", "下一個踏入的敵人會觸發爆發傷害。",
                    "nightblade", "phantom-reaper", "eclipse-stalker", "poisoner", "plague-fang"),
                Make("stone-wall", "Stone Wall", "石牆術", "wall", "A jagged wall of summoned stone seals this passage.", "拔地而起的粗糙石牆封鎖了此處通道。", "W", "dim", 7, 12000, 12000, 2, 1, false, true,
                    "Raises a temporary stone barrier blocking entry.", "喚出暫時性的石牆阻擋通行。",
                    "vanguard", "bastion-lord", "oathkeeper", "warlord", "titan-breaker", "spellwarden"),
                Make("gravity-well", "Gravity Well", "重力井", "pull", "Air spirals inward around a heavy gravity well.", "扭曲的重力漩渦將四周氣流向內拉扯。", "G", "anomaly", 8, 10000, 12000, 2, 1, true, true,
                    "Pulls creatures from adjacent tiles inward (respecting the 4-per-tile limit).", "將相鄰格子的生物拉入此格（遵守單格 4 隻上限）。",
                    "chronomancer", "rift-walker", "star-weaver", "warlord", "titan-breaker"),
                Make("fog", "Fog", "迷霧障壁", "fog", "Thick silver fog shrouds everything on this tile.", "濃厚的銀白迷霧籠罩了整片區域。", "~", "dim", 5, 10000, 18000, 2, 1, true, false,
                    "Hides occupants from look and the minimap.", "遮蔽格內生物，使其不易被察看與偵測。",
                    "nightblade", "phantom-reaper", "gambler", "fate-spinner", "scout", "windrunner"),
                Make("teleport-mark", "Teleport Mark", "傳送印記", "mark", "A shimmering recall sigil hovers above the floor.", "一枚閃爍微光的召回印記懸浮於地面之上。", "M", "positive", 6, 15000, 60000, 0, 1, true, false,
                    "Marks this tile as your recall destination.", "將此格標記為你的空間召回點。",
                    "chronomancer", "rift-walker", "astral-scholar"),
                Make("recall", "Recall", "空間召回", "recall", "Residual spatial sparks crackle in the air.", "殘留的空間火花在空氣中劈啪閃爍。", "R", "positive", 8, 15000, 2000, 0, 1, true, false,
                    "Teleports you back to your active Teleport Mark.", "將你瞬間傳送回先前標記的傳送印記。",
                    "chronomancer", "rift-walker", "astral-scholar"),
                Make("paired-portal", "Paired Portal", "雙向傳送門", "portal", "A humming rift links this tile to a distant stone.", "一道嗡鳴的空間裂隙連結著遠方另一處石地。", "O", "anomaly", 9, 12000, 30000, 2, 1, false, false,
                    "Places one end of a linked portal; casting a second links the two tiles.", "開啟傳送門的一端；再次施放可將兩格相連。",
                    "rift-walker", "star-weaver", "grand-artificer"),
                Make("consecrated-ground", "Consecrated Ground", "祝聖之地", "consecrate", "Sacred silver fire shimmers across the stone.", "聖潔的銀色光焰在石面上微微跳動。", "H", "positive", 7, 9000, 16000, 2, 5, true, true,
                    "Sears foes each tick, dealing double damage to undead.", "每次心跳灼燒敵人，對不死族造成雙倍傷害。",
                    "exorcist", "inquisitor", "lightbringer", "seraphic-voice"),
                Make("quagmire", "Quagmire", "泥沼術", "quagmire", "Thick, sucking mud churns across the floor here.", "黏稠翻湧的泥沼吞沒了腳下地面。", "Q", "negative", 5, 9000, 16000, 2, 0.5, true, true,
                    "Bogs down occupants and adds a 50% chance to fail flee.", "困住格內生物並使逃跑有 50% 機率失敗。",
                    "poisoner", "plague-fang", "venom-broker", "scout", "pathfinder"),
                Make("echo-bell", "Echo Bell", "回音鐘", "reveal", "A clear bronze chime ripples through the nearby dark.", "清越的青銅鐘聲在周圍黑暗中層層盪開。", "B", "positive", 4, 8000, 15000, 2, 1, true, false,
                    "Reveals hidden modifiers and traps on this tile and adjacent tiles.", "揭露此格與鄰格上隱藏的詞綴與陷阱。",
                    "oracle", "dawn-prophet", "scout", "pathfinder", "silver-tongue"),
            });
            return c;
        }

        private static SpatialSkillDef Make(string id, string en, string zh, string effect, string lineEn, string lineZh,
            string glyph, string color, int mana, int cd, int dur, int range, double mag, bool stackable, bool ff,
            string descEn, string descZh, params string[] classes)
        {
            return new SpatialSkillDef
            {
                Id = id, En = en, Zh = zh, Effect = effect, TileLineEn = lineEn, TileLineZh = lineZh,
                MapGlyph = glyph, Color = color, ManaCost = mana, CooldownMs = cd, DurationMs = dur,
                Range = range, Magnitude = mag, Stackable = stackable, FriendlyFire = ff,
                DescriptionEn = descEn, DescriptionZh = descZh, Classes = new List<string>(classes)
            };
        }
    }
}
