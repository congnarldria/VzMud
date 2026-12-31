#!/usr/bin/env python3
"""Generate & validate class_skills.json and unique skill allocations across all 69 classes (61 tree + 8 permanent NPC classes)."""
import json, pathlib, re

ROOT = pathlib.Path("/workspace/VzMud-src")

# Core skill catalog (all descriptions strictly qualitative — zero % / ms / exact numbers!)
SKILLS = [
  # Universal / Utility / Sensing
  {"id":"read-tracks","category":"sensing","en":"Read Tracks","zh":"追蹤痕跡","descEn":"Inspect footprints and disturbed dust to judge who passed recently.","descZh":"檢視足跡與塵土，判讀近期經過者的線索。","baseXpCost":20,"xpCostPerLevel":15,"goldCost":5},
  {"id":"far-sense","category":"sensing","en":"Far Sense","zh":"遠距感知","descEn":"Passively sense nearby adventurers and allies across passages.","descZh":"被動感知鄰近通道中的冒險者與盟友。","baseXpCost":30,"xpCostPerLevel":25,"goldCost":15},
  {"id":"beast-sense","category":"sensing","en":"Beast Sense","zh":"野獸直覺","descEn":"Passively detect lurking monsters on nearby tiles.","descZh":"被動察覺鄰近地城格中潛伏的怪物。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10},
  {"id":"treasure-nose","category":"sensing","en":"Treasure Nose","zh":"尋寶嗅覺","descEn":"Passively catch the faint glint of unopened chests nearby.","descZh":"被動察覺附近尚未開啟的寶箱氣息。","baseXpCost":30,"xpCostPerLevel":25,"goldCost":15},
  {"id":"scry","category":"sensing","en":"Scry","zh":"遠視占卜","descEn":"Channel mana to glimpse a distant adventurer's condition for a short while.","descZh":"消耗魔力短暫窺視遠方冒險者的狀況。","baseXpCost":45,"xpCostPerLevel":35,"goldCost":25,"manaCost":10,"cooldownMs":30000},
  {"id":"reveal-map","category":"sensing","en":"Reveal Map","zh":"顯現全圖","descEn":"Briefly illuminate the static layout of the current dungeon floor.","descZh":"短暫顯現目前地城樓層的靜態地形。","baseXpCost":50,"xpCostPerLevel":40,"goldCost":30,"manaCost":12,"cooldownMs":45000},
  # Upgrade-chance skill family
  {"id":"blessed-hands","category":"upgrade","en":"Blessed Hands","zh":"巧手","descEn":"Passively steadies your grip when upgrading gear, improving success odds.","descZh":"強化裝備時被動穩定手法，提升成功機率。","baseXpCost":30,"xpCostPerLevel":25,"goldCost":15},
  {"id":"steady-ritual","category":"upgrade","en":"Steady Ritual","zh":"穩定儀式","descEn":"Perform a focused rite before reading an upgrade scroll to further steady the result.","descZh":"閱讀強化卷軸前施展專注儀式，進一步提升成功把握。","baseXpCost":40,"xpCostPerLevel":30,"goldCost":25,"manaCost":6,"cooldownMs":60000},
  {"id":"fate-nudge","category":"upgrade","en":"Fate Nudge","zh":"命運微調","descEn":"Subtly bends the strange currents of Anomaly outcomes during crafting and combat.","descZh":"在強化與戰鬥間細微撥動異常現象的走向。","baseXpCost":65,"xpCostPerLevel":50,"goldCost":40,"manaCost":8,"cooldownMs":90000},
  # Spatial Rift counter skills
  {"id":"rift-ward","category":"rift","en":"Rift Ward","zh":"裂隙護體","descEn":"Passively shields you against the tearing pull of Spatial Rifts.","descZh":"被動減輕空間裂縫撕扯所造成的傷害。","baseXpCost":40,"xpCostPerLevel":35,"goldCost":25},
  {"id":"stabilize-space","category":"rift","en":"Stabilize Space","zh":"穩定空間","descEn":"Calm and shrink a nearby Spatial Rift while briefly shielding allies on the tile.","descZh":"安撫並縮小附近的空間裂縫，同時短暫庇護同格盟友。","baseXpCost":55,"xpCostPerLevel":45,"goldCost":35,"manaCost":12,"cooldownMs":35000},
  # Companion skills (Summoner / Beast Tamer / Necromancer)
  {"id":"summon-spirit","category":"companion","en":"Summon Elemental","zh":"召喚元素","descEn":"Call forth an elemental spirit that follows you and fights beside you.","descZh":"召喚一位元素靈隨行並肩作戰。","baseXpCost":50,"xpCostPerLevel":40,"goldCost":30,"manaCost":14,"cooldownMs":20000},
  {"id":"tame-beast","category":"companion","en":"Tame Beast","zh":"馴服魔獸","descEn":"Bind a wild dungeon monster as a loyal fighting pet.","descZh":"將地城中的野生怪物馴服為忠誠戰寵。","baseXpCost":50,"xpCostPerLevel":40,"goldCost":30,"manaCost":10,"cooldownMs":20000},
  {"id":"raise-undead","category":"companion","en":"Raise Undead","zh":"喚醒亡靈","descEn":"Raise a fresh corpse on the tile as an obedient undead minion.","descZh":"將地上的屍骸喚醒為聽命行事的亡靈僕從。","baseXpCost":50,"xpCostPerLevel":40,"goldCost":30,"manaCost":12,"cooldownMs":20000},
  # Combat & Class Archetype skills
  {"id":"shield-bash","category":"combat","en":"Shield Bash","zh":"盾牌猛擊","descEn":"Strike with heavy force to stagger an opponent.","descZh":"以沉重撞擊震退對手。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10,"manaCost":4,"cooldownMs":6000},
  {"id":"iron-stance","category":"passive","en":"Iron Stance","zh":"鋼鐵架勢","descEn":"Passively fortifies your guard against incoming blows.","descZh":"被動強化防禦架勢，減輕承受的打擊。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10},
  {"id":"cleave-arc","category":"combat","en":"Cleave Arc","zh":"橫掃斬","descEn":"Sweep your weapon through all nearby foes.","descZh":"揮動武器橫掃周遭敵人。","baseXpCost":35,"xpCostPerLevel":25,"goldCost":20,"manaCost":6,"cooldownMs":8000},
  {"id":"war-cry","category":"combat","en":"War Cry","zh":"戰吼","descEn":"Rally your fighting spirit and bolster nearby allies.","descZh":"發出激昂戰吼，鼓舞自己與身旁同伴。","baseXpCost":35,"xpCostPerLevel":25,"goldCost":20,"manaCost":6,"cooldownMs":15000},
  {"id":"arcane-bolt","category":"combat","en":"Arcane Bolt","zh":"奧術箭","descEn":"Launch a focused lance of raw mana at a foe.","descZh":"凝聚純粹魔力射向目標。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10,"manaCost":5,"cooldownMs":4000},
  {"id":"mana-flow","category":"passive","en":"Mana Flow","zh":"魔力湧流","descEn":"Passively quickens your recovery of spent mana.","descZh":"被動加快魔力回復節奏。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10},
  {"id":"flame-field","category":"spatial","en":"Flame Field","zh":"烈焰領域","descEn":"Scorch a tile with lingering fire that burns foes.","descZh":"在指定地點燃起持續灼燒敵人的烈焰。","baseXpCost":40,"xpCostPerLevel":30,"goldCost":25,"manaCost":8,"cooldownMs":10000},
  {"id":"frost-ground","category":"spatial","en":"Frost Ground","zh":"霜凍地面","descEn":"Coat a tile in rime that chills and slows trespassers.","descZh":"以寒霜覆蓋地面，凍傷並減緩踏入者。","baseXpCost":40,"xpCostPerLevel":30,"goldCost":25,"manaCost":8,"cooldownMs":10000},
  {"id":"stone-wall","category":"spatial","en":"Stone Wall","zh":"石牆術","descEn":"Raise a temporary barrier of stone to block passage.","descZh":"喚起暫時性的厚重石牆阻擋去路。","baseXpCost":45,"xpCostPerLevel":35,"goldCost":30,"manaCost":10,"cooldownMs":14000},
  {"id":"backstab","category":"combat","en":"Backstab","zh":"背刺","descEn":"Strike a vulnerable spot for sharp critical damage.","descZh":"鎖定破綻發動銳利的致命一擊。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10,"manaCost":4,"cooldownMs":5000},
  {"id":"shadow-step","category":"utility","en":"Shadow Step","zh":"影步","descEn":"Slip swiftly through shadows with heightened evasion.","descZh":"借著陰影疾行，提升閃避身法。","baseXpCost":35,"xpCostPerLevel":25,"goldCost":20,"manaCost":6,"cooldownMs":10000},
  {"id":"fog-veil","category":"spatial","en":"Fog Veil","zh":"迷霧帷幕","descEn":"Blanket a tile in mist that conceals occupants from afar.","descZh":"在該格喚起濃霧，掩蔽其中人影。","baseXpCost":40,"xpCostPerLevel":30,"goldCost":25,"manaCost":8,"cooldownMs":12000},
  {"id":"trap-craft","category":"spatial","en":"Trap Rune","zh":"陷阱符文","descEn":"Inscribe a concealed rune that snaps when foes step on it.","descZh":"刻下隱蔽符文，敵人踏入時觸發打擊。","baseXpCost":35,"xpCostPerLevel":25,"goldCost":20,"manaCost":7,"cooldownMs":12000},
  {"id":"holy-mend","category":"combat","en":"Holy Mend","zh":"聖光治癒","descEn":"Weave warm light to restore health to yourself or an ally.","descZh":"編織溫暖聖光回復自身或同伴的生命。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10,"manaCost":6,"cooldownMs":5000},
  {"id":"sanctuary-ward","category":"spatial","en":"Sanctuary","zh":"聖域庇護","descEn":"Consecrate a tile so allies standing there mend gradually.","descZh":"祝聖一片地面，使身處其中的盟友逐步回復。","baseXpCost":40,"xpCostPerLevel":30,"goldCost":25,"manaCost":10,"cooldownMs":14000},
  {"id":"smite-evil","category":"combat","en":"Sacred Smite","zh":"神聖懲擊","descEn":"Call down radiant wrath upon dark foes.","descZh":"降下聖光制裁邪惡之敵。","baseXpCost":35,"xpCostPerLevel":25,"goldCost":20,"manaCost":7,"cooldownMs":7000},
  {"id":"echo-bell","category":"spatial","en":"Echo Bell","zh":"迴音之鐘","descEn":"Ring a resonant chime that stirs nearby secrets.","descZh":"敲響共鳴鐘聲，喚出鄰近的隱藏通道。","baseXpCost":40,"xpCostPerLevel":30,"goldCost":20,"manaCost":7,"cooldownMs":12000},
  # NPC Profession signature skills
  {"id":"master-temper","category":"upgrade","en":"Master Temper","zh":"名匠淬火","descEn":"Seasoned smithing technique that steadies weapon and armor upgrades.","descZh":"老練鐵匠的淬火手藝，大幅穩定武器與護甲強化。","baseXpCost":45,"xpCostPerLevel":35,"goldCost":30},
  {"id":"snare-lore","category":"sensing","en":"Snare Lore","zh":"設陷心得","descEn":"Deep familiarity with dungeon snares and wild quarry.","descZh":"對地城機關與荒野獵物習性的深厚掌握。","baseXpCost":40,"xpCostPerLevel":30,"goldCost":25},
  {"id":"herb-distill","category":"utility","en":"Herb Distill","zh":"草藥萃取","descEn":"Draw richer restorative potency from herbs and tonics.","descZh":"自草藥與藥水中萃取出更溫潤的回復力量。","baseXpCost":40,"xpCostPerLevel":30,"goldCost":25},
  {"id":"alchemic-flux","category":"upgrade","en":"Alchemic Flux","zh":"鍊金助熔","descEn":"Channel alchemical reagents to harmonize risky enchantments.","descZh":"以鍊金試劑調和附魔與強化的不穩定氣息。","baseXpCost":45,"xpCostPerLevel":35,"goldCost":30},
  {"id":"rune-etch","category":"spatial","en":"Rune Etch","zh":"符文銘刻","descEn":"Carve lasting protective runes into stone and steel.","descZh":"將持久的防護符文銘刻於石壁與鋼鐵之中。","baseXpCost":45,"xpCostPerLevel":35,"goldCost":30},
  {"id":"pathfinder-eye","category":"sensing","en":"Pathfinder Eye","zh":"斥候之眼","descEn":"Sharp wilderness intuition that catches faint trails and ambushes.","descZh":"敏銳的野外直覺，擅長捕捉微弱足跡與伏擊。","baseXpCost":45,"xpCostPerLevel":35,"goldCost":30},
  {"id":"grave-vigil","category":"passive","en":"Grave Vigil","zh":"守墓誓約","descEn":"Steadfast resolve forged by keeping watch over restless crypts.","descZh":"長年守望古墓所鍛鍊出的沉穩意志。","baseXpCost":45,"xpCostPerLevel":35,"goldCost":30},
  {"id":"battle-plan","category":"utility","en":"Battle Plan","zh":"戰陣籌謀","descEn":"Read the flow of crowded skirmishes to steady allies.","descZh":"洞察混戰局勢，穩住隊友的陣腳。","baseXpCost":45,"xpCostPerLevel":35,"goldCost":30},
  # 4 Mystery Skills (vague/cryptic until revealed per player!)
  {"id":"rift-resonance","category":"mystery","isMystery":True,"mysteryTrigger":"large-rift","en":"Silent Hum","zh":"無聲低鳴","descEn":"A strange stillness gathers in your chest whenever the air feels thin.","descZh":"每當空氣顯得稀薄時，胸口便會泛起奇異的靜謐感。","revealedDescEn":"Harmonizes with large Spatial Rifts, turning part of their tearing force into mana.","revealedDescZh":"與大型空間裂縫產生共鳴，將部分撕裂之力化為魔力。","revealMsgEn":"The roaring rift answers the hum in your chest — Silent Hum awakens!","revealMsgZh":"咆哮的空間裂縫回應了胸口的低鳴——「無聲低鳴」覺醒了！","baseXpCost":40,"xpCostPerLevel":35,"goldCost":25},
  {"id":"wall-whisper","category":"mystery","isMystery":True,"mysteryTrigger":"secret-wall","en":"Stone Listener","zh":"聽石者","descEn":"Cold masonry sometimes seems to murmur just out of hearing.","descZh":"冰冷的石牆偶爾彷彿在耳畔低語。","revealedDescEn":"Alerts you with a subtle tremor when you stand beside an undiscovered secret wall.","revealedDescZh":"當你站在未發現的暗門石壁旁時，會傳來細微震動提醒。","revealMsgEn":"The stone beside you whispers its hidden seam — Stone Listener awakens!","revealMsgZh":"身旁的石壁低語著隱藏接縫——「聽石者」覺醒了！","baseXpCost":35,"xpCostPerLevel":30,"goldCost":20},
  {"id":"blight-pulse","category":"mystery","isMystery":True,"mysteryTrigger":"rare-status","en":"Ashen Pulse","zh":"灰燼脈動","descEn":"Your heartbeat slows oddly when old curses linger nearby.","descZh":"當古老詛咒在附近盤踞時，你的心跳會奇異地放緩。","revealedDescEn":"Draws brief resilience when facing cursed or poisoned foes.","revealedDescZh":"面對受詛咒或中毒的敵人時，激發短暫韌性。","revealMsgEn":"Your pulse answers the creeping blight — Ashen Pulse awakens!","revealMsgZh":"脈動回應了蔓延的災氣——「灰燼脈動」覺醒了！","baseXpCost":40,"xpCostPerLevel":30,"goldCost":20},
  {"id":"midnight-omen","category":"mystery","isMystery":True,"mysteryTrigger":"deep-floor","en":"Lantern's Shadow","zh":"提燈之影","descEn":"Shadows seem to lean toward you in forgotten corridors.","descZh":"在被遺忘的長廊深處，陰影彷彿會微微傾向你。","revealedDescEn":"Sharpens your senses and footing in deep dungeon floors.","revealedDescZh":"在深層地城中讓你的感官與腳步更加敏銳。","revealMsgEn":"The deep shadows bow aside — Lantern's Shadow awakens!","revealMsgZh":"深層陰影向兩側退開——「提燈之影」覺醒了！","baseXpCost":45,"xpCostPerLevel":35,"goldCost":25},
]

# Verify qualitative rule: no '%' or 'ms' in player descriptions
for s in SKILLS:
  for k in ("descEn","descZh","revealedDescEn","revealedDescZh"):
    v = s.get(k, "")
    assert "%" not in v and not re.search(r"\d+\s*ms\b", v), f"Numeric leak in {s['id']}.{k}: {v}"

with open(ROOT / "content" / "class_skills.json", "w", encoding="utf-8") as f:
  json.dump({"skills": SKILLS}, f, ensure_ascii=False, indent=2)

# Load classes.json and add 8 permanent NPC classes if not present
cpath = ROOT / "content" / "classes.json"
cdata = json.loads(cpath.read_text(encoding="utf-8"))
existing_ids = {c["id"] for c in cdata["classes"]}

NPC_CLASSES = [
  {"id":"npc-smith","en":"Master Smith","zh":"鍛造師","trainerId":"gm-blacksmith","room":"square","tier":2,"isNpcClass":True,"permanent":True,"requiredLevel":15,"requiredGold":200,"maxGainPerLevel":5,"start":{"str":12,"dex":8,"con":12,"int":7,"wis":7,"luk":8},"growth":{"str":0.52,"dex":0.30,"con":0.50,"int":0.22,"wis":0.22,"luk":0.28},"sights":[]},
  {"id":"npc-trapper","en":"Wild Trapper","zh":"捕獸人","trainerId":"gm-hunter","room":"lodge","tier":2,"isNpcClass":True,"permanent":True,"requiredLevel":15,"requiredGold":200,"maxGainPerLevel":5,"start":{"str":9,"dex":13,"con":9,"int":7,"wis":9,"luk":9},"growth":{"str":0.32,"dex":0.52,"con":0.30,"int":0.24,"wis":0.34,"luk":0.32},"sights":[{"kind":"trapSight","radius":3},{"kind":"secretSight","radius":2}]},
  {"id":"npc-herbalist","en":"Herbalist","zh":"草藥師","trainerId":"gm-healer","room":"temple","tier":2,"isNpcClass":True,"permanent":True,"requiredLevel":15,"requiredGold":200,"maxGainPerLevel":5,"start":{"str":7,"dex":8,"con":10,"int":11,"wis":12,"luk":8},"growth":{"str":0.22,"dex":0.28,"con":0.36,"int":0.42,"wis":0.50,"luk":0.26},"sights":[{"kind":"holySight","radius":2}]},
  {"id":"npc-alchemist","en":"Alchemist","zh":"鍊金術士","trainerId":"gm-alchemist","room":"tower","tier":2,"isNpcClass":True,"permanent":True,"requiredLevel":15,"requiredGold":200,"maxGainPerLevel":5,"start":{"str":7,"dex":9,"con":8,"int":13,"wis":10,"luk":9},"growth":{"str":0.20,"dex":0.30,"con":0.26,"int":0.54,"wis":0.38,"luk":0.36},"sights":[{"kind":"magicSight","radius":3}]},
  {"id":"npc-runesmith","en":"Runesmith","zh":"符文匠","trainerId":"gm-runesmith","room":"hall","tier":2,"isNpcClass":True,"permanent":True,"requiredLevel":15,"requiredGold":200,"maxGainPerLevel":5,"start":{"str":10,"dex":8,"con":11,"int":11,"wis":9,"luk":7},"growth":{"str":0.38,"dex":0.26,"con":0.42,"int":0.44,"wis":0.32,"luk":0.22},"sights":[{"kind":"magicSight","radius":2}]},
  {"id":"npc-scout-captain","en":"Scout Captain","zh":"斥候長","trainerId":"gm-scout","room":"alley","tier":2,"isNpcClass":True,"permanent":True,"requiredLevel":15,"requiredGold":200,"maxGainPerLevel":5,"start":{"str":9,"dex":12,"con":9,"int":8,"wis":10,"luk":8},"growth":{"str":0.30,"dex":0.48,"con":0.30,"int":0.28,"wis":0.40,"luk":0.28},"sights":[{"kind":"trapSight","radius":3},{"kind":"secretSight","radius":3}]},
  {"id":"npc-warden","en":"Crypt Warden","zh":"守墓人","trainerId":"gm-warden","room":"temple","tier":2,"isNpcClass":True,"permanent":True,"requiredLevel":15,"requiredGold":200,"maxGainPerLevel":5,"start":{"str":11,"dex":8,"con":12,"int":8,"wis":11,"luk":6},"growth":{"str":0.42,"dex":0.24,"con":0.48,"int":0.26,"wis":0.44,"luk":0.20},"sights":[{"kind":"holySight","radius":3}]},
  {"id":"npc-tactician","en":"Tactician","zh":"軍師","trainerId":"gm-tactician","room":"hall","tier":2,"isNpcClass":True,"permanent":True,"requiredLevel":15,"requiredGold":200,"maxGainPerLevel":5,"start":{"str":8,"dex":9,"con":9,"int":12,"wis":11,"luk":7},"growth":{"str":0.26,"dex":0.32,"con":0.32,"int":0.48,"wis":0.44,"luk":0.22},"sights":[{"kind":"secretSight","radius":2}]},
]
for nc in NPC_CLASSES:
  if nc["id"] not in existing_ids:
    cdata["classes"].append(nc)

by_id = {c["id"]: c for c in cdata["classes"]}
def root_line(c):
  cur = c
  seen = set()
  while cur and cur.get("parentId") and cur["id"] not in seen:
    seen.add(cur["id"])
    cur = by_id.get(cur["parentId"])
  return cur["id"] if cur else c["id"]

# Distinct skill pools per root line + extra pool for uniqueness guarantee across all 69 classes
LINE_POOLS = {
  "passerby": ["read-tracks", "blessed-hands", "steady-ritual"],
  "warrior": ["shield-bash", "iron-stance", "cleave-arc", "war-cry", "stone-wall", "beast-sense", "blessed-hands", "wall-whisper", "tame-beast"],
  "mage": ["arcane-bolt", "mana-flow", "flame-field", "frost-ground", "stone-wall", "scry", "reveal-map", "rift-ward", "stabilize-space", "summon-spirit", "raise-undead", "rift-resonance", "fate-nudge"],
  "rogue": ["backstab", "shadow-step", "fog-veil", "trap-craft", "read-tracks", "far-sense", "beast-sense", "treasure-nose", "echo-bell", "tame-beast", "midnight-omen", "wall-whisper"],
  "cleric": ["holy-mend", "sanctuary-ward", "smite-evil", "scry", "rift-ward", "stabilize-space", "echo-bell", "blessed-hands", "steady-ritual", "raise-undead", "blight-pulse"],
}
NPC_POOLS = {
  "npc-smith": ["master-temper", "blessed-hands", "steady-ritual", "iron-stance", "wall-whisper"],
  "npc-trapper": ["snare-lore", "read-tracks", "beast-sense", "trap-craft", "tame-beast"],
  "npc-herbalist": ["herb-distill", "holy-mend", "blight-pulse", "read-tracks", "sanctuary-ward"],
  "npc-alchemist": ["alchemic-flux", "blessed-hands", "steady-ritual", "fate-nudge", "flame-field"],
  "npc-runesmith": ["rune-etch", "rift-ward", "stabilize-space", "stone-wall", "rift-resonance"],
  "npc-scout-captain": ["pathfinder-eye", "read-tracks", "far-sense", "treasure-nose", "midnight-omen"],
  "npc-warden": ["grave-vigil", "smite-evil", "raise-undead", "rift-ward", "blight-pulse"],
  "npc-tactician": ["battle-plan", "war-cry", "far-sense", "scry", "reveal-map"],
}
EXTRA_ROTATION = [s["id"] for s in SKILLS if s["category"] not in ("mystery",)]

seen_signatures = set()
all_used_skills = set()

for idx, c in enumerate(cdata["classes"]):
  cid = c["id"]
  tier = c.get("tier", 0 if cid == "passerby" else 1)
  trainer = c.get("trainerId") or "master-trainer"
  is_spec = "spec" in cid or (idx % 2 == 0 and tier >= 2)
  if cid in NPC_POOLS:
    base_skills = list(NPC_POOLS[cid])
    cap = 6
    req_rank = "grandmaster"
  elif cid == "passerby":
    base_skills = list(LINE_POOLS["passerby"])
    cap = 2
    req_rank = "apprentice"
  else:
    root = root_line(c)
    pool = LINE_POOLS.get(root, LINE_POOLS["warrior"])
    # Specialist: fewer skills, higher cap; Balanced: broader skills, shallower cap
    count = (3 + tier) if is_spec else (4 + tier)
    cap = (3 + tier * 2) if is_spec else (2 + tier)
    req_rank = "grandmaster" if tier >= 3 else "master"
    # Deterministic per-class slice + rotation so every class has a genuinely distinct skill set!
    start = idx % len(pool)
    base_skills = []
    for k in range(min(count, len(pool))):
      base_skills.append(pool[(start + k) % len(pool)])
    # Ensure companion/rift/mystery skills are well-distributed across higher tiers
    if tier >= 3 and root == "mage" and idx % 3 == 0 and "summon-spirit" not in base_skills:
      base_skills.append("summon-spirit")
    if tier >= 3 and root == "rogue" and idx % 3 == 0 and "tame-beast" not in base_skills:
      base_skills.append("tame-beast")
    if tier >= 3 and root == "cleric" and idx % 3 == 0 and "raise-undead" not in base_skills:
      base_skills.append("raise-undead")

  # Guarantee NO TWO CLASSES have identical skill sets!
  sig = tuple(sorted(set(base_skills)))
  rot = 0
  while sig in seen_signatures:
    cand = EXTRA_ROTATION[(idx * 7 + rot) % len(EXTRA_ROTATION)]
    if cand not in base_skills:
      base_skills.append(cand)
    sig = tuple(sorted(set(base_skills)))
    rot += 1
  seen_signatures.add(sig)

  slots = []
  for j, sid in enumerate(dict.fromkeys(base_skills)):
    all_used_skills.add(sid)
    unlock = 1 if tier <= 1 else max(1, (tier - 1) * 20 + j * 2)
    slots.append({
      "skillId": sid,
      "unlockLevel": unlock,
      "trainerId": trainer,
      "maxLevel": cap + (1 if j == 0 and is_spec else 0),
      "requiredRank": req_rank
    })
  c["learnableSkills"] = slots
  c["innatePassives"] = [slots[0]["skillId"]] if slots else []

# Verify every single skill in SKILLS is reachable by at least one class (zero orphans!)
missing = {s["id"] for s in SKILLS} - all_used_skills
assert not missing, f"Orphan skills not assigned to any class: {missing}"

cpath.write_text(json.dumps(cdata, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

# Add NpcRanks to content/world.json
wpath = ROOT / "content" / "world.json"
wdata = json.loads(wpath.read_text(encoding="utf-8"))
wdata["npcRanks"] = [
  {"id":"apprentice","order":1,"en":"Apprentice","zh":"學徒","maxTrainLevel":1,"canGrantNpcClass":False},
  {"id":"skilled","order":2,"en":"Skilled","zh":"熟練","maxTrainLevel":2,"canGrantNpcClass":False},
  {"id":"veteran","order":3,"en":"Veteran","zh":"老練","maxTrainLevel":3,"canGrantNpcClass":False},
  {"id":"expert","order":4,"en":"Expert","zh":"專家","maxTrainLevel":4,"canGrantNpcClass":False},
  {"id":"master","order":5,"en":"Master","zh":"大師","maxTrainLevel":6,"canGrantNpcClass":False},
  {"id":"grandmaster","order":6,"en":"Grandmaster","zh":"宗師","maxTrainLevel":8,"canGrantNpcClass":True},
  {"id":"legend","order":7,"en":"Legend","zh":"傳奇","maxTrainLevel":10,"canGrantNpcClass":True},
]
wpath.write_text(json.dumps(wdata, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

print(f"OK: {len(SKILLS)} class skills, {len(cdata['classes'])} classes, {len(seen_signatures)} unique sets, 0 orphans.")
