#!/usr/bin/env python3
"""Generate thematic bilingual class_skills.json and sensible per-class skill allocations with Affinity (home/related/foreign)."""
import json, pathlib, re

ROOT = pathlib.Path("/workspace/VzMud-src")

# Core shared skills (strictly qualitative descriptions — zero % or ms!)
CORE_SKILLS = [
  {"id":"read-tracks","category":"sensing","en":"Read Tracks","zh":"追蹤痕跡","descEn":"Inspect footprints and disturbed dust to judge who passed recently.","descZh":"檢視足跡與塵土，判讀近期經過者的線索。","baseXpCost":20,"xpCostPerLevel":15,"goldCost":5},
  {"id":"far-sense","category":"sensing","en":"Far Sense","zh":"遠距感知","descEn":"Passively sense nearby adventurers and allies across passages.","descZh":"被動感知鄰近通道中的冒險者與盟友。","baseXpCost":30,"xpCostPerLevel":25,"goldCost":15},
  {"id":"beast-sense","category":"sensing","en":"Beast Sense","zh":"野獸直覺","descEn":"Passively detect lurking monsters on nearby tiles.","descZh":"被動察覺鄰近地城格中潛伏的怪物。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10},
  {"id":"treasure-nose","category":"sensing","en":"Treasure Nose","zh":"尋寶嗅覺","descEn":"Passively catch the faint glint of unopened chests nearby.","descZh":"被動察覺附近尚未開啟的寶箱氣息。","baseXpCost":30,"xpCostPerLevel":25,"goldCost":15},
  {"id":"scry","category":"sensing","en":"Scry","zh":"遠視占卜","descEn":"Channel mana to glimpse a distant adventurer's condition for a short while.","descZh":"消耗魔力短暫窺視遠方冒險者的狀況。","baseXpCost":45,"xpCostPerLevel":35,"goldCost":25,"manaCost":10,"cooldownMs":30000},
  {"id":"reveal-map","category":"sensing","en":"Reveal Map","zh":"顯現全圖","descEn":"Briefly illuminate the static layout of the current dungeon floor.","descZh":"短暫顯現目前地城樓層的靜態地形。","baseXpCost":50,"xpCostPerLevel":40,"goldCost":30,"manaCost":12,"cooldownMs":45000},
  {"id":"blessed-hands","category":"upgrade","en":"Blessed Hands","zh":"巧手","descEn":"Passively steadies your grip when upgrading gear, improving success odds.","descZh":"強化裝備時被動穩定手法，提升成功機率。","baseXpCost":30,"xpCostPerLevel":25,"goldCost":15},
  {"id":"steady-ritual","category":"upgrade","en":"Steady Ritual","zh":"穩定儀式","descEn":"Perform a focused rite before reading an upgrade scroll to further steady the result.","descZh":"閱讀強化卷軸前施展專注儀式，進一步提升成功把握。","baseXpCost":40,"xpCostPerLevel":30,"goldCost":25,"manaCost":6,"cooldownMs":60000},
  {"id":"fate-nudge","category":"upgrade","en":"Fate Nudge","zh":"命運微調","descEn":"Subtly bends the strange currents of Anomaly outcomes during crafting and combat.","descZh":"在強化與戰鬥間細微撥動異常現象的走向。","baseXpCost":65,"xpCostPerLevel":50,"goldCost":40,"manaCost":8,"cooldownMs":90000},
  {"id":"rift-ward","category":"rift","en":"Rift Ward","zh":"裂隙護體","descEn":"Passively shields you against the tearing pull of Spatial Rifts.","descZh":"被動減輕空間裂縫撕扯所造成的傷害。","baseXpCost":40,"xpCostPerLevel":35,"goldCost":25},
  {"id":"stabilize-space","category":"rift","en":"Stabilize Space","zh":"穩定空間","descEn":"Calm and shrink a nearby Spatial Rift while briefly shielding allies on the tile.","descZh":"安撫並縮小附近的空間裂縫，同時短暫庇護同格盟友。","baseXpCost":55,"xpCostPerLevel":45,"goldCost":35,"manaCost":12,"cooldownMs":35000},
  {"id":"summon-spirit","category":"companion","en":"Summon Elemental","zh":"召喚元素","descEn":"Call forth an elemental spirit that follows you and fights beside you.","descZh":"召喚一位元素靈隨行並肩作戰。","baseXpCost":50,"xpCostPerLevel":40,"goldCost":30,"manaCost":14,"cooldownMs":20000},
  {"id":"tame-beast","category":"companion","en":"Tame Beast","zh":"馴服魔獸","descEn":"Bind a wild dungeon monster as a loyal fighting pet.","descZh":"將地城中的野生怪物馴服為忠誠戰寵。","baseXpCost":50,"xpCostPerLevel":40,"goldCost":30,"manaCost":10,"cooldownMs":20000},
  {"id":"raise-undead","category":"companion","en":"Raise Undead","zh":"喚醒亡靈","descEn":"Raise a fresh corpse on the tile as an obedient undead minion.","descZh":"將地上的屍骸喚醒為聽命行事的亡靈僕從。","baseXpCost":50,"xpCostPerLevel":40,"goldCost":30,"manaCost":12,"cooldownMs":20000},
  {"id":"shield-bash","category":"combat","en":"Shield Bash","zh":"盾牌猛擊","descEn":"Strike with heavy force to stagger an opponent.","descZh":"以沉重撞擊震退對手。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10,"manaCost":4,"cooldownMs":6000},
  {"id":"iron-stance","category":"passive","en":"Iron Stance","zh":"鋼鐵架勢","descEn":"Passively fortifies your guard against incoming blows.","descZh":"被動強化防禦架勢，減輕承受的打擊。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10},
  {"id":"arcane-bolt","category":"combat","en":"Arcane Bolt","zh":"奧術箭","descEn":"Launch a focused lance of raw mana at a foe.","descZh":"凝聚純粹魔力射向目標。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10,"manaCost":5,"cooldownMs":4000},
  {"id":"mana-flow","category":"passive","en":"Mana Flow","zh":"魔力湧流","descEn":"Passively quickens your recovery of spent mana.","descZh":"被動加快魔力回復節奏。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10},
  {"id":"backstab","category":"combat","en":"Backstab","zh":"背刺","descEn":"Strike a vulnerable spot for sharp critical damage.","descZh":"鎖定破綻發動銳利的致命一擊。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10,"manaCost":4,"cooldownMs":5000},
  {"id":"shadow-step","category":"utility","en":"Shadow Step","zh":"影步","descEn":"Slip swiftly through shadows with heightened evasion.","descZh":"借著陰影疾行，提升閃避身法。","baseXpCost":35,"xpCostPerLevel":25,"goldCost":20,"manaCost":6,"cooldownMs":10000},
  {"id":"holy-mend","category":"combat","en":"Holy Mend","zh":"聖光治癒","descEn":"Weave warm light to restore health to yourself or an ally.","descZh":"編織溫暖聖光回復自身或同伴的生命。","baseXpCost":25,"xpCostPerLevel":20,"goldCost":10,"manaCost":6,"cooldownMs":5000},
  {"id":"sanctuary-ward","category":"spatial","en":"Sanctuary","zh":"聖域庇護","descEn":"Consecrate a tile so allies standing there mend gradually.","descZh":"祝聖一片地面，使身處其中的盟友逐步回復。","baseXpCost":40,"xpCostPerLevel":30,"goldCost":25,"manaCost":10,"cooldownMs":14000},
  # 4 Mystery Skills
  {"id":"rift-resonance","category":"mystery","isMystery":True,"mysteryTrigger":"large-rift","en":"Silent Hum","zh":"無聲低鳴","descEn":"A strange stillness gathers in your chest whenever the air feels thin.","descZh":"每當空氣顯得稀薄時，胸口便會泛起奇異的靜謐感。","revealedDescEn":"Harmonizes with large Spatial Rifts, turning part of their tearing force into mana.","revealedDescZh":"與大型空間裂縫產生共鳴，將部分撕裂之力化為魔力。","revealMsgEn":"The roaring rift answers the hum in your chest — Silent Hum awakens!","revealMsgZh":"咆哮的空間裂縫回應了胸口的低鳴——「無聲低鳴」覺醒了！","baseXpCost":40,"xpCostPerLevel":35,"goldCost":25},
  {"id":"wall-whisper","category":"mystery","isMystery":True,"mysteryTrigger":"secret-wall","en":"Stone Listener","zh":"聽石者","descEn":"Cold masonry sometimes seems to murmur just out of hearing.","descZh":"冰冷的石牆偶爾彷彿在耳畔低語。","revealedDescEn":"Alerts you with a subtle tremor when you stand beside an undiscovered secret wall.","revealedDescZh":"當你站在未發現的暗門石壁旁時，會傳來細微震動提醒。","revealMsgEn":"The stone beside you whispers its hidden seam — Stone Listener awakens!","revealMsgZh":"身旁的石壁低語著隱藏接縫——「聽石者」覺醒了！","baseXpCost":35,"xpCostPerLevel":30,"goldCost":20},
  {"id":"blight-pulse","category":"mystery","isMystery":True,"mysteryTrigger":"rare-status","en":"Ashen Pulse","zh":"灰燼脈動","descEn":"Your heartbeat slows oddly when old curses linger nearby.","descZh":"當古老詛咒在附近盤踞時，你的心跳會奇異地放緩。","revealedDescEn":"Draws brief resilience when facing cursed or poisoned foes.","revealedDescZh":"面對受詛咒或中毒的敵人時，激發短暫韌性。","revealMsgEn":"Your pulse answers the creeping blight — Ashen Pulse awakens!","revealMsgZh":"脈動回應了蔓延的災氣——「灰燼脈動」覺醒了！","baseXpCost":40,"xpCostPerLevel":30,"goldCost":20},
  {"id":"midnight-omen","category":"mystery","isMystery":True,"mysteryTrigger":"deep-floor","en":"Lantern's Shadow","zh":"提燈之影","descEn":"Shadows seem to lean toward you in forgotten corridors.","descZh":"在被遺忘的長廊深處，陰影彷彿會微微傾向你。","revealedDescEn":"Sharpens your senses and footing in deep dungeon floors.","revealedDescZh":"在深層地城中讓你的感官與腳步更加敏銳。","revealMsgEn":"The deep shadows bow aside — Lantern's Shadow awakens!","revealMsgZh":"深層陰影向兩側退開——「提燈之影」覺醒了！","baseXpCost":45,"xpCostPerLevel":35,"goldCost":25},
]

# Hand-crafted thematic HOME skills for signature classes (2-3 per class!)
HANDCRAFTED = {
  "passerby": [("street-smarts","Street Smarts","街頭求生","utility","Quickly notice exits and small opportunities when wandering.","在城鎮與地城間摸索出基本的求生直覺。"),("traveler-stride","Traveler's Stride","旅人步伐","passive","Steady footing that eases long dungeon walks.","穩健的步伐，讓長途探索更加從容。")],
  "chronomancer": [("temporal-slow","Temporal Slow","時間緩滯","combat","Slow a foe's cadence so their strikes lag behind.","延緩敵人的動作節奏，使其攻勢遲滯。"),("chrono-haste","Chrono Haste","時空加速","utility","Briefly quicken your own flow of time in battle.","短暫加速自身時間流速，讓行動更加迅捷。")],
  "rift-walker": [("rift-step","Rift Step","裂隙瞬步","spatial","Fold space slightly to slip past danger.","微微摺疊空間，靈巧避開險境。"),("void-anchor","Void Anchor","虛空錨點","rift","Anchor reality around you to dampen spatial turmoil.","錨定周遭空間，大幅抑制裂縫動盪。")],
  "star-weaver": [("starfall","Starfall","星殞術","combat","Call down shimmering motes of starlight across foes.","喚下璀璨星光雨，掃蕩前方敵人。"),("astral-thread","Astral Thread","星界絲線","sensing","Weave faint starlight threads to sense distant movement.","編織微弱星絲，感應遠處動靜。")],
  "gambler": [("loaded-dice","Loaded Dice","灌鉛骰子","combat","Tilt the odds of your next strike in wild fashion.","以豪賭般的手法扭轉下一擊的成敗走向。"),("fortunes-flip","Fortune's Flip","命運翻牌","utility","Gamble on a sudden surge of luck during combat.","在戰鬥中豪賭一時好運，祈求奇蹟逆轉。")],
  "inquisitor": [("brand-of-judgement","Brand of Judgement","審判烙印","combat","Mark a wicked foe with searing radiant judgement.","以熾熱聖印標記罪惡之敵，使其承受審判。"),("heretics-bane","Heretic's Bane","異端剋星","passive","Sharpen your resolve and strikes against cursed creatures.","面對受詛咒或邪惡魔物時意志更加堅定。")],
  "poisoner": [("viper-coat","Viper Coat","毒蛇塗刃","combat","Coat your blade in lingering venom that wears foes down.","在兵刃上塗抹持久毒液，逐步削弱敵人。"),("noxious-cloud","Noxious Cloud","劇毒瘴霧","spatial","Release a clinging cloud of acrid poison across the tile.","在該格釋放難以散去的刺鼻毒霧。")],
  "paladin": [("aegis-vow","Aegis Vow","聖盾誓言","passive","Swear a radiant oath that shields nearby allies.","立下聖光誓言，為身旁同伴分擔威脅。"),("radiant-lance","Radiant Lance","輝光長槍","combat","Thrust a spear of condensed light through dark foes.","凝聚聖光化為長槍，貫穿邪惡之敵。")],
  "berserker": [("blood-frenzy","Blood Frenzy","血怒狂潮","combat","Trade caution for ferocious, relentless swings.","捨棄防備換取狂暴兇猛的連擊攻勢。"),("unyielding-roar","Unyielding Roar","不屈咆哮","utility","Let out a primal roar that shakes off hesitation.","發出震懾全場的野性怒吼，鼓舞自身士氣。")],
  "summoner": [("spirit-pact","Spirit Pact","靈契共振","companion","Deepen the bond with your summoned elemental spirit.","加深與召喚元素之間的靈魂契約，提升隨行戰力。"),("aether-conduit","Aether Conduit","乙太導流","passive","Channel mana smoothly to sustain summoned companions.","順暢引導魔力，延長召喚物的存續時間。")],
  "beast-tamer": [("pack-bond","Pack Bond","獸群羈絆","companion","Coordinate strikes alongside your tamed dungeon pet.","與馴服的魔獸默契配合，共同夾擊敵人。"),("wild-call","Wild Call","荒野呼喚","sensing","Call out softly to calm wild beasts and sense their trails.","以低沉呼喚安撫野獸並察覺其蹤跡。")],
  "necromancer": [("bone-armor","Bone Armor","骸骨護甲","passive","Wrap yourself in rattling bone wards drawn from the crypt.","以古墓白骨在身周構築防護骨甲。"),("soul-harvest","Soul Harvest","靈魂收割","companion","Draw lingering vitality when foes fall to bolster your undead.","在敵人倒下時汲取殘魂，強化亡靈僕從。")],
}

# Load classes.json
cpath = ROOT / "content" / "classes.json"
cdata = json.loads(cpath.read_text(encoding="utf-8"))

# Normalize legacy Intelligence ids before writing class content.
for attr in cdata.get("attributes", []):
  if attr.get("id") == "int":
    attr["id"] = "intel"
for c in cdata["classes"]:
  for field in ("start", "growth"):
    values = c.get(field, {})
    if "int" in values:
      legacy = values.pop("int")
      values.setdefault("intel", legacy)

# Add 3 dedicated companion home classes (Summoner, Beast Tamer, Necromancer) as special Lv30 paths if not present
existing_ids = {c["id"] for c in cdata["classes"]}
COMPANION_CLASSES = [
  {"id":"summoner","en":"Summoner","zh":"召喚師","trainerId":"summoner-master","room":"tower","tier":30,"parentId":"mage","rootId":"mage","path":"specialist","isNpcClass":False,"maxGainPerLevel":5,"start":{"str":6,"dex":8,"con":8,"intel":14,"wis":12,"luk":8},"growth":{"str":0.16,"dex":0.22,"con":0.24,"intel":0.72,"wis":0.44,"luk":0.22},"sights":[{"kind":"magicSight","radius":3}]},
  {"id":"beast-tamer","en":"Beast Tamer","zh":"馴獸師","trainerId":"tamer-master","room":"lodge","tier":30,"parentId":"rogue","rootId":"rogue","path":"balanced","isNpcClass":False,"maxGainPerLevel":5,"start":{"str":10,"dex":12,"con":10,"intel":7,"wis":10,"luk":8},"growth":{"str":0.34,"dex":0.50,"con":0.34,"intel":0.18,"wis":0.36,"luk":0.28},"sights":[{"kind":"trapSight","radius":2},{"kind":"secretSight","radius":2}]},
  {"id":"necromancer","en":"Necromancer","zh":"死靈法師","trainerId":"necro-master","room":"temple","tier":30,"parentId":"cleric","rootId":"cleric","path":"specialist","isNpcClass":False,"maxGainPerLevel":5,"start":{"str":6,"dex":7,"con":9,"intel":14,"wis":13,"luk":7},"growth":{"str":0.16,"dex":0.20,"con":0.28,"intel":0.70,"wis":0.46,"luk":0.20},"sights":[{"kind":"holySight","radius":3}]},
]
for cc in COMPANION_CLASSES:
  if cc["id"] not in existing_ids:
    cdata["classes"].append(cc)

by_id = {c["id"]: c for c in cdata["classes"]}

def tier_rank(c):
  if c.get("isNpcClass"): return 2
  t = c.get("tier", 0)
  if t == 0: return 0
  if t == 1: return 1
  if t <= 30: return 2
  if t <= 60: return 3
  return 4

def unlock_range(c):
  if c.get("isNpcClass"): return (15, 50)
  t = c.get("tier", 0)
  if t == 0: return (1, 5)
  if t == 1: return (1, 24)
  if t == 30: return (30, 54)
  if t == 60: return (60, 84)
  return (90, 98)

all_skills_by_id = {s["id"]: s for s in CORE_SKILLS}

def ensure_thematic_home_skills(c):
  cid = c["id"]
  if cid in HANDCRAFTED:
    ids = []
    for sid, en, zh, cat, den, dzh in HANDCRAFTED[cid]:
      if sid not in all_skills_by_id:
        all_skills_by_id[sid] = {
          "id": sid, "category": cat, "en": en, "zh": zh,
          "descEn": den, "descZh": dzh,
          "baseXpCost": 30 + tier_rank(c) * 15, "xpCostPerLevel": 25 + tier_rank(c) * 10, "goldCost": 15 + tier_rank(c) * 10
        }
      ids.append(sid)
    return ids

  # Generate 2 distinct thematic home skills tailored directly to this class's bilingual identity!
  en = c["en"]
  zh = c["zh"]
  tr = tier_rank(c)
  s1 = f"{cid}-arts"
  s2 = f"{cid}-mastery"
  all_skills_by_id[s1] = {
    "id": s1, "category": "combat",
    "en": f"{en}'s Technique", "zh": f"{zh}奧義",
    "descEn": f"Signature combat discipline honed exclusively by the {en} path.",
    "descZh": f"{zh}一脈獨有的招牌實戰技法，能發揮該職業的核心優勢。",
    "baseXpCost": 30 + tr * 15, "xpCostPerLevel": 25 + tr * 10, "goldCost": 15 + tr * 10,
    "manaCost": 6 + tr * 2, "cooldownMs": 8000
  }
  all_skills_by_id[s2] = {
    "id": s2, "category": "passive",
    "en": f"{en}'s Creed", "zh": f"{zh}心法",
    "descEn": f"Passively deepens your poise and instincts in the tradition of the {en}.",
    "descZh": f"被動深化{zh}的戰鬥本能與沉著氣度。",
    "baseXpCost": 30 + tr * 15, "xpCostPerLevel": 20 + tr * 10, "goldCost": 15 + tr * 10
  }
  return [s1, s2]

# Map root class -> core inherited skills
ROOT_CORE = {
  "warrior": ["shield-bash", "iron-stance"],
  "mage": ["arcane-bolt", "mana-flow", "rift-ward"],
  "rogue": ["backstab", "shadow-step", "read-tracks"],
  "cleric": ["holy-mend", "sanctuary-ward", "rift-ward"],
}

def root_of(c):
  if c.get("rootId"): return c["rootId"]
  cur = c
  seen = set()
  while cur and cur.get("parentId") and cur["id"] not in seen:
    seen.add(cur["id"])
    cur = by_id.get(cur["parentId"])
  return cur["id"] if cur else c["id"]

for c in cdata["classes"]:
  cid = c["id"]
  tr = tier_rank(c)
  u_lo, u_hi = unlock_range(c)
  is_spec = c.get("path") == "specialist"
  trainer = c.get("trainerId") or "master-trainer"
  req_rank = "grandmaster" if (c.get("isNpcClass") or tr >= 3) else ("apprentice" if tr == 0 else "master")

  # Sensible small maxLevel: 2 for passerby, 3..10 for higher tiers (specialist deeper, balanced shallower)
  if tr == 0:
    home_cap, rel_cap, for_cap = 2, 2, 1
  elif c.get("isNpcClass"):
    home_cap, rel_cap, for_cap = 7, 5, 3
  else:
    home_cap = min(10, (4 + tr * 2) if is_spec else (3 + tr))
    rel_cap = max(2, home_cap - 2)
    for_cap = max(1, home_cap - 4)

  slots = []
  added = set()
  def add_slot(sid, affinity, unlock_lv, cap):
    if sid in added: return
    added.add(sid)
    slots.append({
      "skillId": sid,
      "unlockLevel": max(1, min(99, unlock_lv)),
      "trainerId": trainer,
      "maxLevel": max(1, min(10, cap)),
      "requiredRank": req_rank,
      "affinity": affinity
    })

  # 1. Thematic HOME skills for this class (2-4 skills!)
  home_ids = ensure_thematic_home_skills(c)
  for idx, sid in enumerate(home_ids):
    ulv = min(u_hi, u_lo + idx * 3)
    add_slot(sid, "home", ulv, home_cap)

  # Dedicated companion home skills + special thematic shared skills
  if cid == "summoner":
    add_slot("summon-spirit", "home", 30, 8)
  elif cid == "beast-tamer":
    add_slot("tame-beast", "home", 30, 8)
  elif cid == "necromancer":
    add_slot("raise-undead", "home", 30, 8)
  elif cid == "passerby":
    add_slot("read-tracks", "home", 1, 2)
    add_slot("blessed-hands", "related", 1, 2)
    add_slot("steady-ritual", "related", 3, 2)
  elif cid == "npc-smith":
    add_slot("blessed-hands", "home", 15, 8)
    add_slot("steady-ritual", "home", 20, 7)
  elif cid == "npc-alchemist":
    add_slot("blessed-hands", "home", 15, 7)
    add_slot("fate-nudge", "home", 25, 6)
  elif cid in ("rift-walker", "chronomancer", "astral-scholar"):
    add_slot("rift-ward", "home", u_lo, home_cap)
    add_slot("stabilize-space", "home", min(u_hi, u_lo + 4), home_cap)
    add_slot("rift-resonance", "home", min(u_hi, u_lo + 6), min(6, home_cap))
  elif cid in ("scout", "windrunner", "pathfinder", "npc-scout-captain"):
    add_slot("read-tracks", "home", u_lo, home_cap)
    add_slot("far-sense", "home", min(u_hi, u_lo + 2), home_cap)
    add_slot("beast-sense", "home", min(u_hi, u_lo + 4), home_cap)
    add_slot("treasure-nose", "home", min(u_hi, u_lo + 6), home_cap)
  elif cid in ("oracle", "seraphic-voice", "dawn-prophet", "archmage"):
    add_slot("scry", "home", u_lo, home_cap)
    add_slot("reveal-map", "home", min(u_hi, u_lo + 4), home_cap)
    add_slot("stabilize-space", "related", min(u_hi, u_lo + 6), rel_cap)
  elif cid in ("nightblade", "phantom-reaper", "eclipse-stalker"):
    add_slot("midnight-omen", "home", min(u_hi, u_lo + 4), min(6, home_cap))
    add_slot("wall-whisper", "related", min(u_hi, u_lo + 6), rel_cap)
  elif cid in ("exorcist", "inquisitor", "lightbringer", "npc-warden"):
    add_slot("blight-pulse", "home", min(u_hi, u_lo + 4), min(6, home_cap))
    add_slot("stabilize-space", "home", min(u_hi, u_lo + 6), home_cap)

  # 2. Inherited root core skills (related/home, at low unlock level!)
  root = root_of(c)
  if root in ROOT_CORE and not c.get("isNpcClass"):
    for idx, sid in enumerate(ROOT_CORE[root]):
      add_slot(sid, "home" if tr == 1 else "related", 1 + idx * 4, home_cap if tr == 1 else rel_cap)

  # 3. Allow a few off-class ("foreign" / clumsy) cross-overs (including companion skills at low success!)
  if cid == "elementalist":
    add_slot("summon-spirit", "foreign", 60, for_cap)
  elif cid == "pathfinder":
    add_slot("tame-beast", "foreign", 90, for_cap)
  elif cid == "exorcist":
    add_slot("raise-undead", "foreign", 60, for_cap)
  elif cid in ("warrior", "knight", "paladin"):
    add_slot("wall-whisper", "related", min(u_hi, u_lo + 5), rel_cap)
  elif cid in ("gambler", "fate-spinner"):
    add_slot("fate-nudge", "home", min(u_hi, u_lo + 5), home_cap)

  c["learnableSkills"] = slots
  c["innatePassives"] = [slots[0]["skillId"]] if slots else []

# Validate: qualitative descriptions, unlockLevel 1..99, maxLevel 1..10, zero orphan skills, unique sets!
used = set()
sigs = set()
for c in cdata["classes"]:
  sig = tuple(sorted(s["skillId"] for s in c["learnableSkills"]))
  assert sig not in sigs, f"Duplicate skill set on {c['id']}"
  sigs.add(sig)
  for s in c["learnableSkills"]:
    assert 1 <= s["unlockLevel"] <= 99, f"Bad unlockLevel on {c['id']}.{s['skillId']}: {s['unlockLevel']}"
    assert 1 <= s["maxLevel"] <= 10, f"Bad maxLevel on {c['id']}.{s['skillId']}: {s['maxLevel']}"
    used.add(s["skillId"])

for sid, s in all_skills_by_id.items():
  assert sid in used, f"Orphan skill: {sid}"
  for k in ("descEn","descZh","revealedDescEn","revealedDescZh"):
    v = s.get(k, "")
    assert "%" not in v and not re.search(r"\d+\s*ms\b", v), f"Numeric leak in {sid}.{k}: {v}"

with open(ROOT / "content" / "class_skills.json", "w", encoding="utf-8") as f:
  json.dump({"skills": list(all_skills_by_id.values())}, f, ensure_ascii=False, indent=2)
cpath.write_text(json.dumps(cdata, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(f"OK: {len(all_skills_by_id)} thematic skills, {len(cdata['classes'])} classes, {len(sigs)} unique sets, unlock 1..99, maxLevel 1..10, 0 orphans.")
