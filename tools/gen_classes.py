#!/usr/bin/env python3
"""Generate content/classes.json with Passerby + 4 base -> 8 (Lv30) -> 16 (Lv60) -> 32 (Lv90) classes."""
import json
import os

ATTRIBUTES = [
    {"id": "str", "en": "STR", "zh": "力量", "nameEn": "Strength",     "nameZh": "力量"},
    {"id": "dex", "en": "DEX", "zh": "敏捷", "nameEn": "Dexterity",    "nameZh": "敏捷"},
    {"id": "con", "en": "CON", "zh": "體質", "nameEn": "Constitution", "nameZh": "體質"},
    {"id": "intel", "en": "INT", "zh": "智力", "nameEn": "Intelligence", "nameZh": "智力"},
    {"id": "wis", "en": "WIS", "zh": "感知", "nameEn": "Wisdom",       "nameZh": "感知"},
    {"id": "luk", "en": "LUK", "zh": "幸運", "nameEn": "Luck",         "nameZh": "幸運"},
]

ATTR_IDS = ["str", "dex", "con", "intel", "wis", "luk"]
BASE_EXPECTED = 9.5  # expected total stat points per level for tier 1 (and Passerby)
TIER_MUL = {1: 1.0, 30: 1.05, 60: 1.05 ** 2, 90: 1.05 ** 3}

def scale_growth(weights: dict, target_expected: float, max_gain: int = 5) -> dict:
    """Scale relative weights into per-roll probabilities in [0.05, 0.92] summing to target_expected / max_gain."""
    target_sum = target_expected / max_gain
    w_sum = sum(weights[a] for a in ATTR_IDS)
    probs = {a: weights[a] / w_sum * target_sum for a in ATTR_IDS}
    # Clamp and re-normalize iteratively so no probability exceeds 0.92 or falls below 0.04
    for _ in range(10):
        clamped = {}
        fixed_sum = 0.0
        free = []
        for a in ATTR_IDS:
            if probs[a] > 0.92:
                clamped[a] = 0.92
                fixed_sum += 0.92
            elif probs[a] < 0.04:
                clamped[a] = 0.04
                fixed_sum += 0.04
            else:
                free.append(a)
        rem = target_sum - fixed_sum
        free_sum = sum(probs[a] for a in free)
        if not free or free_sum <= 0:
            probs = clamped
            break
        for a in free:
            clamped[a] = probs[a] * (rem / free_sum)
        probs = clamped
    return {a: round(probs[a], 4) for a in ATTR_IDS}

def make_weights(primary: str, secondary: str, path: str, depth: int) -> dict:
    """Create specialist (concentrated) or balanced (even) weight profile."""
    if path == "specialist":
        # More concentrated at higher tiers
        p_w = 5.5 + depth * 1.2
        s_w = 2.6 + depth * 0.3
        o_w = max(0.35, 0.8 - depth * 0.15)
        return {a: (p_w if a == primary else (s_w if a == secondary else o_w)) for a in ATTR_IDS}
    elif path == "balanced":
        # Even spread with a mild lean toward primary/secondary
        p_w = 2.2
        s_w = 1.8
        o_w = 1.45 + depth * 0.05
        return {a: (p_w if a == primary else (s_w if a == secondary else o_w)) for a in ATTR_IDS}
    else:
        # Base class
        return {a: (4.5 if a == primary else (2.5 if a == secondary else 1.0)) for a in ATTR_IDS}

# Tree definition: each base class branches at 30 -> 60 -> 90 into (specialist, balanced)
TREE = [
    {
        "id": "warrior", "en": "Warrior", "zh": "戰士", "trainerId": "warrior-trainer", "room": "hall",
        "primary": "str", "secondary": "con", "hp": 6, "mp": 1, "atk": 2, "def": 1,
        "start": {"str": 12, "dex": 8, "con": 11, "intel": 6, "wis": 7, "luk": 8},
        "t30": [
            ("berserker", "Berserker", "狂戰士", "specialist", "str", "dex", [
                ("warlord", "Warlord", "戰神", "specialist", "str", "con", [
                    ("titan-breaker", "Titan Breaker", "碎泰坦者", "specialist", "str", "con"),
                    ("crimson-marshal", "Crimson Marshal", "緋紅元帥", "balanced", "str", "con"),
                ]),
                ("blade-dancer", "Blade Dancer", "劍舞者", "balanced", "str", "dex", [
                    ("storm-reaver", "Storm Reaver", "風暴掠奪者", "specialist", "dex", "str"),
                    ("iron-duelist", "Iron Duelist", "鋼鐵決鬥家", "balanced", "str", "dex"),
                ]),
            ]),
            ("knight", "Knight", "騎士", "balanced", "con", "str", [
                ("vanguard", "Vanguard", "先鋒衛士", "specialist", "con", "str", [
                    ("bastion-lord", "Bastion Lord", "堡壘領主", "specialist", "con", "str"),
                    ("oathkeeper", "Oathkeeper", "誓言守護者", "balanced", "con", "wis"),
                ]),
                ("paladin", "Paladin", "聖騎士", "balanced", "str", "wis", [
                    ("sun-crusader", "Sun Crusader", "烈陽十字軍", "specialist", "str", "wis"),
                    ("sovereign-guard", "Sovereign Guard", "皇家禁衛", "balanced", "con", "str"),
                ]),
            ]),
        ],
    },
    {
        "id": "mage", "en": "Mage", "zh": "法師", "trainerId": "mage-trainer", "room": "tower",
        "primary": "intel", "secondary": "wis", "hp": 3, "mp": 4, "atk": 1, "def": 1,
        "start": {"str": 6, "dex": 8, "con": 7, "intel": 13, "wis": 10, "luk": 8},
        "t30": [
            ("archmage", "Archmage", "大法師", "specialist", "intel", "wis", [
                ("elementalist", "Elementalist", "元素使", "specialist", "intel", "luk", [
                    ("star-weaver", "Star Weaver", "織星者", "specialist", "intel", "luk"),
                    ("prismatic-sage", "Prismatic Sage", "稜鏡賢者", "balanced", "intel", "wis"),
                ]),
                ("chronomancer", "Chronomancer", "時空法師", "balanced", "intel", "dex", [
                    ("rift-walker", "Rift Walker", "裂隙行者", "specialist", "intel", "dex"),
                    ("astral-scholar", "Astral Scholar", "星界學者", "balanced", "intel", "wis"),
                ]),
            ]),
            ("battlemage", "Battlemage", "戰鬥法師", "balanced", "intel", "con", [
                ("runeblade", "Runeblade", "符文劍士", "specialist", "intel", "str", [
                    ("aether-knight", "Aether Knight", "乙太騎士", "specialist", "intel", "str"),
                    ("spellwarden", "Spellwarden", "魔導守衛", "balanced", "intel", "con"),
                ]),
                ("alchemist", "Alchemist", "煉金術士", "balanced", "intel", "luk", [
                    ("transmuter", "Transmuter", "嬗變大師", "specialist", "intel", "luk"),
                    ("grand-artificer", "Grand Artificer", "大工匠師", "balanced", "intel", "con"),
                ]),
            ]),
        ],
    },
    {
        "id": "rogue", "en": "Rogue", "zh": "盜賊", "trainerId": "rogue-trainer", "room": "alley",
        "primary": "dex", "secondary": "luk", "hp": 4, "mp": 2, "atk": 2, "def": 1,
        "start": {"str": 8, "dex": 13, "con": 8, "intel": 7, "wis": 6, "luk": 10},
        "t30": [
            ("assassin", "Assassin", "刺客", "specialist", "dex", "luk", [
                ("nightblade", "Nightblade", "夜刃", "specialist", "dex", "str", [
                    ("phantom-reaper", "Phantom Reaper", "幽影死神", "specialist", "dex", "luk"),
                    ("eclipse-stalker", "Eclipse Stalker", "蝕月潛行者", "balanced", "dex", "str"),
                ]),
                ("poisoner", "Poisoner", "用毒專家", "balanced", "dex", "intel", [
                    ("plague-fang", "Plague Fang", "瘟疫毒牙", "specialist", "dex", "intel"),
                    ("venom-broker", "Venom Broker", "毒霧仲介", "balanced", "dex", "luk"),
                ]),
            ]),
            ("trickster", "Trickster", "詭術師", "balanced", "luk", "dex", [
                ("gambler", "Gambler", "賭徒", "specialist", "luk", "dex", [
                    ("fate-spinner", "Fate Spinner", "命運紡織者", "specialist", "luk", "dex"),
                    ("silver-tongue", "Silver Tongue", "銀舌怪盜", "balanced", "luk", "wis"),
                ]),
                ("scout", "Scout", "斥候", "balanced", "dex", "con", [
                    ("windrunner", "Windrunner", "追風者", "specialist", "dex", "con"),
                    ("pathfinder", "Pathfinder", "拓荒旅人", "balanced", "dex", "wis"),
                ]),
            ]),
        ],
    },
    {
        "id": "cleric", "en": "Cleric", "zh": "牧師", "trainerId": "cleric-trainer", "room": "temple",
        "primary": "wis", "secondary": "con", "hp": 5, "mp": 3, "atk": 1, "def": 1,
        "start": {"str": 8, "dex": 7, "con": 10, "intel": 8, "wis": 12, "luk": 7},
        "t30": [
            ("priest", "Priest", "神官", "specialist", "wis", "intel", [
                ("oracle", "Oracle", "神諭者", "specialist", "wis", "intel", [
                    ("seraphic-voice", "Seraphic Voice", "熾天使之聲", "specialist", "wis", "intel"),
                    ("dawn-prophet", "Dawn Prophet", "黎明先知", "balanced", "wis", "luk"),
                ]),
                ("exorcist", "Exorcist", "驅魔師", "balanced", "wis", "str", [
                    ("inquisitor", "Inquisitor", "審判官", "specialist", "wis", "str"),
                    ("lightbringer", "Lightbringer", "持光者", "balanced", "wis", "con"),
                ]),
            ]),
            ("monk", "Monk", "武僧", "balanced", "wis", "con", [
                ("iron-fist", "Iron Fist", "鐵拳僧", "specialist", "str", "wis", [
                    ("asura-striker", "Asura Striker", "修羅武者", "specialist", "str", "dex"),
                    ("zen-master", "Zen Master", "禪宗大師", "balanced", "wis", "con"),
                ]),
                ("warden", "Warden", "聖殿守衛", "balanced", "con", "wis", [
                    ("aegis-saint", "Aegis Saint", "神盾聖徒", "specialist", "con", "wis"),
                    ("harmony-keeper", "Harmony Keeper", "調和守護者", "balanced", "wis", "con"),
                ]),
            ]),
        ],
    },
]

def main():
    classes = []

    # 1. Passerby (tier 0, maxGainPerLevel = 10, flat chance = BASE_EXPECTED / (6 * 10))
    flat_p = round(BASE_EXPECTED / (6.0 * 10.0), 4)
    classes.append({
        "id": "passerby",
        "en": "Passerby",
        "zh": "路人",
        "trainerId": "",
        "room": "",
        "start": {a: 8 for a in ATTR_IDS},
        "growth": {a: flat_p for a in ATTR_IDS},
        "maxGainPerLevel": 10,
        "hpPerLevel": 4,
        "manaPerLevel": 2,
        "atkPerLevel": 1,
        "defPerLevel": 1,
        "tier": 0,
        "parentId": "",
        "rootId": "passerby",
        "path": "passerby",
        "advanceSpecialist": "",
        "advanceBalanced": "",
    })

    # 2. Expand 4 base -> 8 (Lv30) -> 16 (Lv60) -> 32 (Lv90)
    for b in TREE:
        root_id = b["id"]
        spec30 = b["t30"][0][0]
        bal30 = b["t30"][1][0]
        classes.append({
            "id": root_id, "en": b["en"], "zh": b["zh"],
            "trainerId": b["trainerId"], "room": b["room"],
            "start": b["start"],
            "growth": scale_growth(make_weights(b["primary"], b["secondary"], "base", 0), BASE_EXPECTED * TIER_MUL[1], 5),
            "maxGainPerLevel": 5,
            "hpPerLevel": b["hp"], "manaPerLevel": b["mp"], "atkPerLevel": b["atk"], "defPerLevel": b["def"],
            "tier": 1, "parentId": "", "rootId": root_id, "path": "base",
            "advanceSpecialist": spec30, "advanceBalanced": bal30,
        })

        for (id30, en30, zh30, path30, p30, s30, children60) in b["t30"]:
            classes.append({
                "id": id30, "en": en30, "zh": zh30,
                "trainerId": b["trainerId"], "room": b["room"],
                "start": b["start"],
                "growth": scale_growth(make_weights(p30, s30, path30, 1), BASE_EXPECTED * TIER_MUL[30], 5),
                "maxGainPerLevel": 5,
                "hpPerLevel": b["hp"] + 1, "manaPerLevel": b["mp"] + 1, "atkPerLevel": b["atk"], "defPerLevel": b["def"],
                "tier": 30, "parentId": root_id, "rootId": root_id, "path": path30,
                "advanceSpecialist": children60[0][0], "advanceBalanced": children60[1][0],
            })

            for (id60, en60, zh60, path60, p60, s60, children90) in children60:
                classes.append({
                    "id": id60, "en": en60, "zh": zh60,
                    "trainerId": b["trainerId"], "room": b["room"],
                    "start": b["start"],
                    "growth": scale_growth(make_weights(p60, s60, path60, 2), BASE_EXPECTED * TIER_MUL[60], 5),
                    "maxGainPerLevel": 5,
                    "hpPerLevel": b["hp"] + 1, "manaPerLevel": b["mp"] + 1, "atkPerLevel": b["atk"] + 1, "defPerLevel": b["def"],
                    "tier": 60, "parentId": id30, "rootId": root_id, "path": path60,
                    "advanceSpecialist": children90[0][0], "advanceBalanced": children90[1][0],
                })

                for (id90, en90, zh90, path90, p90, s90) in children90:
                    classes.append({
                        "id": id90, "en": en90, "zh": zh90,
                        "trainerId": b["trainerId"], "room": b["room"],
                        "start": b["start"],
                        "growth": scale_growth(make_weights(p90, s90, path90, 3), BASE_EXPECTED * TIER_MUL[90], 5),
                        "maxGainPerLevel": 5,
                        "hpPerLevel": b["hp"] + 2, "manaPerLevel": b["mp"] + 2, "atkPerLevel": b["atk"] + 1, "defPerLevel": b["def"] + 1,
                        "tier": 90, "parentId": id60, "rootId": root_id, "path": path90,
                        "advanceSpecialist": "", "advanceBalanced": "",
                    })

    assert len(classes) == 61, f"Expected 61 classes, got {len(classes)}"
    catalog = {
        "levelCap": 99,
        "defaultClass": "passerby",
        "growthRolls": 5,
        "growthMax": 5,
        "changeMinLevel": 5,
        "changeGold": 50,
        "firstJoinFree": True,
        "advanceGold": 100,
        "advanceLevels": [30, 60, 90],
        "tierGainMul": 1.05,
        "deathLevelLoss": 1,
        "deathLevelPercent": 0,
        "deathMinLevel": 1,
        "attributes": ATTRIBUTES,
        "classes": classes,
        "requirements": {
            "weaponLevelBase": 1, "armorLevelBase": 1, "levelPerQuality": 1,
            "attrBase": 6, "attrPerQuality": 1, "attrPerBaseStat": 1,
            "upgradeChangesRequirements": False, "anomalyChangesRequirements": False,
            "gemMinLevel": 1, "scrollMinLevel": 1,
        },
    }
    out_path = os.path.join(os.path.dirname(__file__), "..", "content", "classes.json")
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(catalog, f, ensure_ascii=False, indent=2)
    print(f"Wrote {len(classes)} classes to {out_path}")

if __name__ == "__main__":
    main()
