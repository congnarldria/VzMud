#!/usr/bin/env python3
"""Generate content/skills.json with exactly 399 distinct, executable Anomaly skills."""
import json
import os
import re

RARITIES = [
    {"id": "common",     "rank": 1,  "en": "Common",     "zh": "常見", "weight": 512, "scoreMin": 5.0,  "scoreMax": 6.0,  "count": 140},
    {"id": "uncommon",   "rank": 2,  "en": "Uncommon",   "zh": "少見", "weight": 256, "scoreMin": 5.2,  "scoreMax": 6.4,  "count": 88},
    {"id": "rare",       "rank": 3,  "en": "Rare",       "zh": "稀有", "weight": 128, "scoreMin": 5.5,  "scoreMax": 7.0,  "count": 56},
    {"id": "scarce",     "rank": 4,  "en": "Scarce",     "zh": "稀缺", "weight": 64,  "scoreMin": 8.0,  "scoreMax": 11.0, "count": 38},
    {"id": "precious",   "rank": 5,  "en": "Precious",   "zh": "珍貴", "weight": 32,  "scoreMin": 12.0, "scoreMax": 16.0, "count": 26},
    {"id": "arcane",     "rank": 6,  "en": "Arcane",     "zh": "奧秘", "weight": 16,  "scoreMin": 17.0, "scoreMax": 23.0, "count": 18},
    {"id": "forbidden",  "rank": 7,  "en": "Forbidden",  "zh": "禁忌", "weight": 8,   "scoreMin": 24.0, "scoreMax": 32.0, "count": 13},
    {"id": "primordial", "rank": 8,  "en": "Primordial", "zh": "太古", "weight": 4,   "scoreMin": 33.0, "scoreMax": 44.0, "count": 9},
    {"id": "cosmic",     "rank": 9,  "en": "Cosmic",     "zh": "宇宙", "weight": 2,   "scoreMin": 45.0, "scoreMax": 60.0, "count": 6},
    {"id": "singular",   "rank": 10, "en": "Singular",   "zh": "唯一", "weight": 1,   "scoreMin": 62.0, "scoreMax": 90.0, "count": 5},
]

assert sum(r["count"] for r in RARITIES) == 399

TRIGGER_UPTIME = {
    "onHit": 8, "onHurt": 8, "onKill": 1, "onCrit": 2,
    "onLowHp": 2, "onRoomEnter": 3, "onHeartbeat": 10, "onUse": 2,
}

EFFECT_WEIGHT = {
    "damage": 1.0, "heal": 0.9, "lifesteal": 1.0, "shield": 0.8, "buff": 0.7,
    "debuff": 0.7, "status": 0.7, "gold": 0.5, "loot": 0.6, "xp": 0.5,
    "summon": 1.1, "teleport": 0.6, "extraAttack": 1.2, "reflect": 0.9, "dodge": 0.8,
    "mana": 0.4, "cosmetic": 0.3, "chain": 1.1, "area": 1.15,
}

TRIGGER_DESC = {
    "onHit":       ("when you land a hit",         "命中敵人時"),
    "onHurt":      ("when you take a hit",         "受到攻擊時"),
    "onKill":      ("when you defeat a foe",       "擊倒敵人時"),
    "onCrit":      ("when you score a critical hit", "觸發暴擊時"),
    "onLowHp":     ("when your HP drops low",      "生命值偏低時"),
    "onRoomEnter": ("when you step into a room",   "踏入房間時"),
    "onHeartbeat": ("during each combat pulse",    "每次戰鬥心跳時"),
    "onUse":       ("when activated",              "主動觸發時"),
}

EFFECT_DESC = {
    "damage":      ("deals bonus damage",                 "造成額外傷害"),
    "heal":        ("restores your HP",                   "回復你的生命值"),
    "lifesteal":   ("drains life from the target",        "吸取目標生命"),
    "shield":      ("grants a protective barrier",        "賦予護盾屏障"),
    "buff":        ("bolsters your combat prowess",       "強化你的戰鬥能力"),
    "debuff":      ("saps the target's strength",         "削弱目標的戰力"),
    "status":      ("inflicts an unusual status",         "施加異常狀態"),
    "gold":        ("conjures extra gold coins",          "變出額外金幣"),
    "loot":        ("improves treasure fortune",          "提升尋寶運勢"),
    "xp":          ("grants bonus experience",            "獲得額外經驗值"),
    "summon":      ("calls forth a phantom helper",       "召喚幻影助戰"),
    "teleport":    ("blinks you through space",           "發動短距瞬移"),
    "extraAttack": ("triggers an extra strike",           "追加一次攻擊"),
    "reflect":     ("bounces damage back at attackers",   "反彈傷害給攻擊者"),
    "dodge":       ("helps you slip past blows",          "協助閃避攻擊"),
    "mana":        ("replenishes your mana",              "回復你的魔力"),
    "cosmetic":    ("unleashes a bizarre spectacle",      "引發奇異的視覺異象"),
    "chain":       ("arcs across nearby enemies",         "連鎖彈跳周圍敵人"),
    "area":        ("sweeps the entire room",             "橫掃整個房間"),
}

DAMAGE_TYPES = ["physical", "fire", "ice", "lightning", "arcane", "shadow", "holy", "poison", "chaos"]

# Hand-crafted weird/funny/memorable signature skills (used first, especially in high rarities and sprinkled throughout)
HANDCRAFTED = [
    # Singular (5)
    ("singular", "Banana Peel Paradox", "香蕉皮悖論", "onHit", "area", "chaos", 0.35),
    ("singular", "Universe-Class Sneeze", "宇宙級大噴嚏", "onCrit", "chain", "lightning", 0.55),
    ("singular", "Tax Auditor's Final Notice", "查稅員的最終通牒", "onHit", "lifesteal", "shadow", 0.40),
    ("singular", "Divide By Zero", "除以零", "onKill", "extraAttack", "arcane", 0.70),
    ("singular", "Grand Unifying Slap", "大統一理論巴掌", "onHit", "damage", "physical", 0.45),
    # Cosmic (6)
    ("cosmic", "Cosmic Burp", "宇宙打嗝", "onHeartbeat", "area", "chaos", 0.30),
    ("cosmic", "Gravity Optional", "重力選配", "onHurt", "reflect", "arcane", 0.45),
    ("cosmic", "Starlight Espresso", "星光濃縮咖啡", "onHit", "extraAttack", "holy", 0.38),
    ("cosmic", "Black Hole Pocket", "黑洞口袋", "onKill", "gold", "shadow", 0.65),
    ("cosmic", "Quantum Duck Swarm", "量子鴨群", "onHit", "summon", "chaos", 0.35),
    ("cosmic", "Nebula Bellyflop", "星雲肚皮砸擊", "onCrit", "damage", "fire", 0.50),
    # Primordial (9)
    ("primordial", "Ancient Soup Spill", "太古熱湯打翻", "onHit", "area", "fire", 0.32),
    ("primordial", "Fossilized Pun", "化石冷笑話", "onHurt", "debuff", "ice", 0.40),
    ("primordial", "Tectonic Stubbed Toe", "板塊級踢到腳趾", "onHit", "damage", "physical", 0.36),
    ("primordial", "First Tuesday's Wrath", "第一個星期二的憤怒", "onCrit", "chain", "lightning", 0.48),
    ("primordial", "Mammoth's Naptime", "長毛象午睡", "onLowHp", "heal", "holy", 0.55),
    ("primordial", "Primordial Paperclip", "太古迴紋針", "onHit", "lifesteal", "arcane", 0.34),
    ("primordial", "Meteorite Tax Refund", "隕石退稅", "onKill", "loot", "fire", 0.60),
    ("primordial", "Epoch-Ending Yawn", "終結紀元的哈欠", "onRoomEnter", "shield", "shadow", 0.50),
    ("primordial", "Continental Drift Kick", "大陸漂移飛踢", "onHit", "extraAttack", "physical", 0.30),
    # Forbidden (13)
    ("forbidden", "Soggy Sock Slap", "濕襪子巴掌", "onHit", "debuff", "poison", 0.35),
    ("forbidden", "Spontaneous Kazoo", "突發卡祖笛", "onHeartbeat", "status", "chaos", 0.30),
    ("forbidden", "Caffeinated Squirrel", "喝過咖啡的松鼠", "onHit", "extraAttack", "physical", 0.32),
    ("forbidden", "Reply-All Curse", "全部回覆詛咒", "onHit", "chain", "shadow", 0.34),
    ("forbidden", "Forbidden Microwaved Fish", "禁忌微波魚", "onRoomEnter", "area", "poison", 0.45),
    ("forbidden", "Unsolicited Advice", "沒人問的建議", "onHurt", "reflect", "arcane", 0.38),
    ("forbidden", "Phantom Speed Bump", "幽靈減速帶", "onHurt", "dodge", "shadow", 0.42),
    ("forbidden", "Infinite Loop Stare", "無窮迴圈凝視", "onCrit", "damage", "arcane", 0.50),
    ("forbidden", "Curse of Missing Screws", "螺絲少一顆詛咒", "onHit", "debuff", "chaos", 0.36),
    ("forbidden", "Overdue Library Fine", "圖書館逾期罰款", "onKill", "gold", "shadow", 0.55),
    ("forbidden", "Midnight Fridge Raid", "半夜偷襲冰箱", "onLowHp", "heal", "holy", 0.50),
    ("forbidden", "Existential Dread Honk", "存在危機喇叭聲", "onHit", "damage", "shadow", 0.35),
    ("forbidden", "Illegal Double-Park", "違規併排停車", "onRoomEnter", "buff", "physical", 0.48),
]

# Rich bilingual adjective + noun pools for natural, varied, slightly quirky Anomaly skill names
ADJECTIVES = [
    ("Ashen", "灰燼"), ("Wobbly", "搖晃"), ("Velvet", "絲絨"), ("Sizzling", "滋滋作響的"),
    ("Grumpy", "暴躁"), ("Misty", "薄霧"), ("Sparkling", "閃亮"), ("Rusty", "生鏽"),
    ("Bouncing", "彈跳"), ("Whispering", "低語"), ("Cinder", "餘燼"), ("Frosty", "寒霜"),
    ("Static", "靜電"), ("Gilded", "鍍金"), ("Hollow", "空洞"), ("Salty", "鹹味"),
    ("Dizzy", "暈眩"), ("Jagged", "鋸齒"), ("Phantom", "幻影"), ("Cranky", "古怪"),
    ("Gleaming", "微光"), ("Crooked", "歪斜"), ("Breezy", "微風"), ("Sooty", "煙灰"),
    ("Bitter", "苦澀"), ("Tangled", "糾結"), ("Lumpy", "疙瘩"), ("Smoky", "煙燻"),
    ("Prickly", "帶刺"), ("Zesty", "辛香"), ("Drowsy", "昏沉"), ("Shivering", "顫抖"),
    ("Jittery", "亢奮"), ("Mossy", "青苔"), ("Brittle", "脆弱"), ("Humming", "嗡鳴"),
    ("Glassy", "琉璃"), ("Oddly Polite", "莫名禮貌的"), ("Lukewarm", "微溫"), ("Hyper", "過動"),
    ("Chaotic", "混沌"), ("Baffling", "令人困惑的"), ("Sneaky", "鬼祟"), ("Dramatic", "戲劇化"),
    ("Squeaky", "吱吱叫的"), ("Twisted", "扭曲"), ("Radiant", "耀眼"), ("Runic", "符文"),
    ("Feral", "野性"), ("Spectral", "幽靈"), ("Volatile", "不穩定"), ("Magnetic", "磁力"),
    ("Clockwork", "發條"), ("Alchemical", "煉金"), ("Astral", "星界"), ("Molten", "熔岩"),
    ("Glacial", "冰川"), ("Thunderous", "雷鳴"), ("Venomous", "劇毒"), ("Luminous", "發光"),
]

NOUNS = [
    ("Spark", "火花", "onHit", "damage", "fire"),
    ("Nudge", "輕推", "onHit", "extraAttack", "physical"),
    ("Hiccup", "打嗝", "onHeartbeat", "cosmetic", "chaos"),
    ("Pocket Change", "零錢", "onKill", "gold", "physical"),
    ("Static Shock", "靜電電擊", "onHit", "chain", "lightning"),
    ("Tea Sip", "啜茶", "onHeartbeat", "heal", "holy"),
    ("Side-Eye", "白眼", "onHurt", "debuff", "shadow"),
    ("Paper Cut", "紙割傷", "onHit", "damage", "physical"),
    ("Echo", "回音", "onCrit", "extraAttack", "arcane"),
    ("Bubble Wrap", "氣泡紙", "onHurt", "shield", "arcane"),
    ("Sneeze", "噴嚏", "onHit", "area", "ice"),
    ("Tingle", "酥麻", "onHit", "mana", "lightning"),
    ("Pep Talk", "打氣", "onRoomEnter", "buff", "holy"),
    ("Vampire Bite", "吸血咬擊", "onHit", "lifesteal", "shadow"),
    ("Mirror Flinch", "鏡面反射", "onHurt", "reflect", "arcane"),
    ("Sidestep", "側步閃避", "onHurt", "dodge", "physical"),
    ("Lucky Penny", "幸運硬幣", "onKill", "loot", "holy"),
    ("Epiphany", "頓悟", "onKill", "xp", "arcane"),
    ("Imp Helper", "小鬼幫手", "onHit", "summon", "fire"),
    ("Blink", "閃現", "onLowHp", "teleport", "arcane"),
    ("Hex", "厄運咒", "onHit", "status", "shadow"),
    ("Flare", "閃焰", "onCrit", "damage", "fire"),
    ("Chill", "寒意", "onHit", "debuff", "ice"),
    ("Pulse", "脈衝", "onHeartbeat", "damage", "lightning"),
    ("Barrier", "障壁", "onLowHp", "shield", "holy"),
    ("Leech", "汲取", "onCrit", "lifesteal", "poison"),
    ("Gale", "疾風", "onRoomEnter", "buff", "physical"),
    ("Sparkle", "閃粉", "onUse", "cosmetic", "holy"),
    ("Jolt", "震盪", "onHurt", "damage", "lightning"),
    ("Boon", "恩賜", "onKill", "heal", "holy"),
]

def slugify(text: str) -> str:
    s = re.sub(r"[^a-z0-9]+", "-", text.lower()).strip("-")
    return s

def build_skill(skill_id, en, zh, rarity_obj, trigger, effect, damage_type, chance, idx):
    uptime = TRIGGER_UPTIME[trigger]
    ew = EFFECT_WEIGHT[effect]
    # Spread target score cleanly inside [scoreMin, scoreMax]
    frac = 0.2 + 0.6 * ((idx * 37) % 100) / 100.0
    target = rarity_obj["scoreMin"] + frac * (rarity_obj["scoreMax"] - rarity_obj["scoreMin"])
    magnitude = round(target / (chance * uptime * ew), 4)
    # Clamp magnitude if rounding pushed score outside band
    score = chance * magnitude * uptime * ew
    if score < rarity_obj["scoreMin"]:
        magnitude = round((rarity_obj["scoreMin"] + 0.05) / (chance * uptime * ew), 4)
    elif score > rarity_obj["scoreMax"]:
        magnitude = round((rarity_obj["scoreMax"] - 0.05) / (chance * uptime * ew), 4)

    t_en, t_zh = TRIGGER_DESC[trigger]
    e_en, e_zh = EFFECT_DESC[effect]
    pct = int(round(chance * 100))
    return {
        "id": skill_id,
        "en": en,
        "zh": zh,
        "descriptionEn": f"{en}: {pct}% chance {t_en} that {e_en}.",
        "descriptionZh": f"{zh}：{t_zh}有 {pct}% 機率{e_zh}。",
        "rarity": rarity_obj["id"],
        "trigger": trigger,
        "effect": effect,
        "damageType": damage_type,
        "chance": chance,
        "magnitude": magnitude,
        "durationMs": 8000 if effect in ("buff", "debuff", "status", "shield") else 0,
        "cooldownMs": 2000 if trigger in ("onHeartbeat", "onLowHp") else 0,
        "statusId": "weaken" if effect == "debuff" else ("bless" if effect == "buff" else ""),
        "weight": 10,
    }

def main():
    rarity_by_id = {r["id"]: r for r in RARITIES}
    counts = {r["id"]: 0 for r in RARITIES}
    skills = []
    used_ids = set()
    used_en = set()
    used_zh = set()

    # 1. Add handcrafted skills
    for idx, (rid, en, zh, trig, eff, dtype, ch) in enumerate(HANDCRAFTED):
        sid = slugify(en)
        assert sid not in used_ids and en not in used_en and zh not in used_zh, f"Duplicate handcrafted {en}"
        used_ids.add(sid); used_en.add(en); used_zh.add(zh)
        skills.append(build_skill(sid, en, zh, rarity_by_id[rid], trig, eff, dtype, ch, idx))
        counts[rid] += 1

    # 2. Fill remaining slots per rarity in order from common to arcane
    combo_idx = 0
    total_combos = len(ADJECTIVES) * len(NOUNS)
    chances = [0.15, 0.20, 0.25, 0.30, 0.35, 0.40, 0.45, 0.50]

    for r in RARITIES:
        rid = r["id"]
        need = r["count"] - counts[rid]
        while need > 0:
            # Deterministic spread across adjectives and nouns
            a_i = (combo_idx * 7 + r["rank"] * 3) % len(ADJECTIVES)
            n_i = (combo_idx * 11 + combo_idx // len(ADJECTIVES)) % len(NOUNS)
            combo_idx += 1
            assert combo_idx < total_combos * 3, "Ran out of combinations"

            adj_en, adj_zh = ADJECTIVES[a_i]
            noun_en, noun_zh, trig, eff, dtype = NOUNS[n_i]
            en = f"{adj_en} {noun_en}"
            zh = f"{adj_zh}{noun_zh}"
            sid = slugify(en)
            if sid in used_ids or en in used_en or zh in used_zh:
                continue

            used_ids.add(sid); used_en.add(en); used_zh.add(zh)
            ch = chances[(combo_idx + r["rank"]) % len(chances)]
            skills.append(build_skill(sid, en, zh, r, trig, eff, dtype, ch, combo_idx))
            counts[rid] += 1
            need -= 1

    assert len(skills) == 399, f"Expected 399 skills, got {len(skills)}"

    # Verify every skill's score is inside its rarity band
    for s in skills:
        r = rarity_by_id[s["rarity"]]
        sc = s["chance"] * s["magnitude"] * TRIGGER_UPTIME[s["trigger"]] * EFFECT_WEIGHT[s["effect"]]
        assert r["scoreMin"] - 1e-4 <= sc <= r["scoreMax"] + 1e-4, f"{s['id']} score {sc} out of [{r['scoreMin']}, {r['scoreMax']}]"

    catalog = {
        "powerFormula": "chance * magnitude * triggerUptime * effectWeight",
        "rarities": [
            {k: v for k, v in r.items() if k != "count"}
            for r in RARITIES
        ],
        "triggerUptime": TRIGGER_UPTIME,
        "effectWeight": EFFECT_WEIGHT,
        "skills": skills,
    }

    out_path = os.path.join(os.path.dirname(__file__), "..", "content", "skills.json")
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(catalog, f, ensure_ascii=False, indent=2)
    print(f"Wrote {len(skills)} Anomaly skills to {out_path}")
    print("Counts by rarity:", counts)

if __name__ == "__main__":
    main()
