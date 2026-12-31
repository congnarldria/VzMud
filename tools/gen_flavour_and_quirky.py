#!/usr/bin/env python3
"""Populate 6-line bilingual cast flavour + evil/mighty tags for all skills, and generate 20 quirky statuses."""
import json, pathlib

ROOT = pathlib.Path("/workspace/VzMud-src")

EVIL_KEYWORDS = ("undead", "soul", "poison", "viper", "noxious", "blight", "curse", "plague", "venom", "blood", "necro", "reaper", "shadow", "dark", "hex")
MIGHTY_RARITIES = {"legendary", "mythic", "singular"}

def make_flavour(sid, en, zh, tags):
  is_evil = "evil" in tags
  is_mighty = "mighty" in tags
  if sid == "summon-spirit":
    return {
      "casterOkEn": f"You trace a bright seal and summon a shimmering elemental with {en}.",
      "casterOkZh": f"你劃出明亮法印，施展「{zh}」喚來閃耀的元素靈。",
      "roomOkEn": f"$n traces a bright seal and conjures a shimmering elemental.",
      "roomOkZh": f"$n 劃出明亮法印，喚來一位閃耀的元素靈。",
      "targetOkEn": f"$n's newly summoned elemental turns its gaze toward you!",
      "targetOkZh": f"$n 剛喚來的元素靈將目光鎖定在你身上！",
      "casterFailEn": f"Your {en} goes awry — a thoroughly confused chicken pops into existence, squawks indignantly, and vanishes in a puff of feathers!",
      "casterFailZh": f"你的「{zh}」念歪了——一隻一臉困惑的雞憑空冒出，憤怒地咯咯叫了兩聲後化作一團羽毛消失！",
      "roomFailEn": f"$n fumbles {en} and accidentally conjures a bewildered chicken that squawks once and pops away!",
      "roomFailZh": f"$n 施展「{zh}」失手，竟召出一隻滿臉疑惑的雞，咯咯一聲後原地消失！",
      "targetFailEn": f"$n tries to summon something against you, only to conjure a confused chicken that vanishes harmlessly.",
      "targetFailZh": f"$n 試圖朝你召喚幫手，結果只召出一隻迷茫的雞，轉眼間無害消散。"
    }
  if is_evil:
    return {
      "casterOkEn": f"You channel ominous energy and unleash {en} upon $N.",
      "casterOkZh": f"你引動陰森禁忌之力，朝 $N 施放出「{zh}」。",
      "roomOkEn": f"$n channels dark energy and unleashes {en} toward $N.",
      "roomOkZh": f"$n 引動陰暗氣息，朝 $N 施放出「{zh}」。",
      "targetOkEn": f"A chilling wave of {en} from $n washes over you!",
      "targetOkZh": f"$n 施放的陰寒「{zh}」向你席捲而來！",
      "casterFailEn": f"The dark current of {en} twists back against you in a violent backlash!",
      "casterFailZh": f"「{zh}」的禁忌之力失控反噬，狠狠衝擊著你自己！",
      "roomFailEn": f"$n's {en} spirals out of control and erupts in dark backlash!",
      "roomFailZh": f"$n 施展「{zh}」失控，陰暗反噬之力轟然炸開！",
      "targetFailEn": f"$n's dark {en} falters and recoils upon $n instead of reaching you.",
      "targetFailZh": f"$n 朝你施展的「{zh}」失控反噬，反而傷及了 $n 自己。"
    }
  if is_mighty:
    return {
      "casterOkEn": f"Air trembles as you unleash the overwhelming force of {en} toward $N!",
      "casterOkZh": f"空氣劇烈震盪，你朝 $N 傾瀉出驚天動地的「{zh}」！",
      "roomOkEn": f"The chamber shudders as $n unleashes {en} upon $N!",
      "roomOkZh": f"空間為之一震，$n 朝 $N 施放出威力驚人的「{zh}」！",
      "targetOkEn": f"The tremendous pressure of $n's {en} crashes down on you!",
      "targetOkZh": f"$n 施放的「{zh}」挾帶排山倒海之勢壓向你！",
      "casterFailEn": f"The immense power of {en} slips your grasp and recoils harshly upon you!",
      "casterFailZh": f"「{zh}」過於龐大的力量脫離掌控，化作猛烈反衝震傷了你！",
      "roomFailEn": f"$n loses control of {en}, sending a violent shockwave back into $n!",
      "roomFailZh": f"$n 無法駕馭「{zh}」的浩瀚能量，劇烈反衝震得 $n 踉蹌後退！",
      "targetFailEn": f"$n's mighty {en} collapses mid-cast and backfires before touching you.",
      "targetFailZh": f"$n 的強大招式「{zh}」在半途崩潰反噬，未能波及到你。"
    }
  return {
    "casterOkEn": f"You focus your stance and cleanly execute {en} toward $N.",
    "casterOkZh": f"你凝神聚氣，俐落地朝 $N 施展「{zh}」。",
    "roomOkEn": f"$n focuses and executes {en} toward $N.",
    "roomOkZh": f"$n 凝神聚氣，朝 $N 施展了「{zh}」。",
    "targetOkEn": f"$n directs {en} squarely at you!",
    "targetOkZh": f"$n 正面朝你施展了「{zh}」！",
    "casterFailEn": f"Your {en} fizzles out awkwardly — you feel you almost had it.",
    "casterFailZh": f"你的「{zh}」在最後一刻失手散去——你隱約覺得差一點就成了。",
    "roomFailEn": f"$n tries to perform {en}, but the technique fizzles harmlessly in mid-air.",
    "roomFailZh": f"$n 試圖施展「{zh}」，但架勢一歪，能量在半空無害消散。",
    "targetFailEn": f"$n fumbles {en} aimed your way; it dissipates harmlessly.",
    "targetFailZh": f"$n 朝你施展的「{zh}」失手潰散，完全沒有傷到你。"
  }

# 1. Class skills (170 skills)
cs_path = ROOT / "content" / "class_skills.json"
cs_data = json.loads(cs_path.read_text(encoding="utf-8"))
for s in cs_data["skills"]:
  tags = list(s.get("tags", []))
  low = (s["id"] + " " + s.get("en", "")).lower()
  if any(k in low for k in EVIL_KEYWORDS) and "evil" not in tags:
    tags.append("evil")
  if s.get("baseXpCost", 0) >= 85 and "mighty" not in tags:
    tags.append("mighty")
  s["tags"] = tags
  s["flavour"] = make_flavour(s["id"], s["en"], s["zh"], tags)
cs_path.write_text(json.dumps(cs_data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

# 2. Spatial skills (13 skills)
sp_path = ROOT / "content" / "spatial_skills.json"
sp_data = json.loads(sp_path.read_text(encoding="utf-8"))
for s in sp_data["skills"]:
  tags = list(s.get("tags", []))
  if s["id"] in ("gravity-well", "paired-portal") and "mighty" not in tags:
    tags.append("mighty")
  s["tags"] = tags
  s["flavour"] = make_flavour(s["id"], s["en"], s["zh"], tags)
sp_path.write_text(json.dumps(sp_data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

# 3. Anomaly skills (399 skills)
sk_path = ROOT / "content" / "skills.json"
sk_data = json.loads(sk_path.read_text(encoding="utf-8"))
for s in sk_data["skills"]:
  tags = list(s.get("tags", []))
  low = (s["id"] + " " + s.get("en", "")).lower()
  if any(k in low for k in EVIL_KEYWORDS) and "evil" not in tags:
    tags.append("evil")
  if s.get("rarity", "").lower() in MIGHTY_RARITIES and "mighty" not in tags:
    tags.append("mighty")
  s["tags"] = tags
  s["flavour"] = make_flavour(s["id"], s["en"], s["zh"], tags)
sk_path.write_text(json.dumps(sk_data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

# 4. 20 Rare Quirky Statuses ("奇葩狀態")
QUIRKY = [
  {"id":"echoing","en":"Echoing","zh":"迴響","descEn":"Your actions faintly repeat a moment later with softer force.","descZh":"你的行動會在片刻後以較弱的力道再度重演。","colorKey":"anomaly","defaultDurationMs":45000,"rare":True},
  {"id":"reversed","en":"Reversed","zh":"方向錯亂","descEn":"Your sense of compass direction is flipped upside down.","descZh":"你的方向感完全顛倒，前後左右相反。","colorKey":"anomaly","defaultDurationMs":30000,"rare":True},
  {"id":"lucky-clover","en":"Lucky Clover","zh":"幸運四葉草","descEn":"Drops and upgrade odds feel noticeably kinder for a while.","descZh":"掉落與強化似乎暫時變得格外眷顧你。","colorKey":"positive","defaultDurationMs":60000,"rare":True},
  {"id":"cursed-luck","en":"Cursed Luck","zh":"厄運纏身","descEn":"Fortune turns sour and little mishaps dog your heels.","descZh":"好運暫時離你而去，倒楣事接連上門。","colorKey":"negative","defaultDurationMs":45000,"rare":True},
  {"id":"featherweight","en":"Featherweight","zh":"輕盈如羽","descEn":"Your body feels weightless, softening heavy impacts and bashes.","descZh":"身軀輕盈如羽，大幅緩衝沉重撞擊與跌落傷害。","colorKey":"positive","defaultDurationMs":45000,"rare":True},
  {"id":"gold-fever","en":"Gold Fever","zh":"黃金熱","descEn":"Coins scatter when you are struck, yet foes drop richer coin.","descZh":"挨打時會散落少許金幣，但擊倒魔物時收穫更豐。","colorKey":"anomaly","defaultDurationMs":60000,"rare":True},
  {"id":"glass-body","en":"Glass Body","zh":"玻璃之軀","descEn":"Both the blows you deal and the blows you suffer feel razor-sharp.","descZh":"你造成的與承受的傷害都變得異常劇烈。","colorKey":"anomaly","defaultDurationMs":40000,"rare":True},
  {"id":"ghostly","en":"Ghostly","zh":"幽魂化","descEn":"You drift easily through crowded tiles and fade from sight, but cannot pry open chests.","descZh":"你能輕鬆穿過擁擠人群且難以察覺，卻無法伸手開啟寶箱。","colorKey":"dim","defaultDurationMs":40000,"rare":True},
  {"id":"chatterbox","en":"Chatterbox","zh":"胡言亂語","descEn":"Whatever you try to say tumbles out as cheerful gibberish.","descZh":"你想說的話全都會變成語無倫次的怪語。","colorKey":"anomaly","defaultDurationMs":35000,"rare":True},
  {"id":"mirror-soul","en":"Mirror Soul","zh":"鏡像之魂","descEn":"Your spirit briefly reflects the last status that touched you.","descZh":"靈魂會短暫映照並複製最後碰觸你的狀態。","colorKey":"anomaly","defaultDurationMs":45000,"rare":True},
  {"id":"time-lag","en":"Time-Lag","zh":"時間延遲","descEn":"Your strikes arrive a beat late, yet land with heavier momentum.","descZh":"你的出手慢上半拍，但落點更加沉重有力。","colorKey":"anomaly","defaultDurationMs":40000,"rare":True},
  {"id":"beast-tongue","en":"Beast Tongue","zh":"獸語通曉","descEn":"Oddly, you can understand the grumbles and mutterings of monsters.","descZh":"你竟奇異地聽得懂魔物口中的喃喃自語。","colorKey":"positive","defaultDurationMs":60000,"rare":True},
  {"id":"rift-touched","en":"Rift-Touched","zh":"裂隙眷顧","descEn":"Spatial Rifts mend your wounds, though ordinary air slowly drains you.","descZh":"空間裂縫反而能治癒你，但身處裂縫之外時生命會緩緩流失。","colorKey":"map.rift","defaultDurationMs":45000,"rare":True},
  {"id":"overgrown","en":"Overgrown","zh":"藤蔓纏身","descEn":"Tiny vines sprout around you, gently mending you while leaving obvious trails.","descZh":"身旁長出嫩綠藤蔓，帶來微弱回復卻也更容易留下蹤跡。","colorKey":"positive","defaultDurationMs":50000,"rare":True},
  {"id":"hollow-name","en":"Hollow Name","zh":"無名者","descEn":"Your name blurs into ??? in the eyes of onlookers.","descZh":"在旁人眼中，你的名字模糊成了 ???。","colorKey":"dim","defaultDurationMs":45000,"rare":True},
  {"id":"static-hair","en":"Static Hair","zh":"靜電炸毛","descEn":"Crackling static makes your hair stand on end and sparks lightly when hit.","descZh":"噼啪靜電令頭髮豎起，挨打時會迸出細小火花。","colorKey":"anomaly","defaultDurationMs":40000,"rare":True},
  {"id":"soap-footed","en":"Soap-Footed","zh":"滑步之靴","descEn":"Your soles feel impossibly slick — turning is brisk though footing is silly.","descZh":"鞋底滑溜得像抹了肥皂，轉身飛快卻站不太穩。","colorKey":"anomaly","defaultDurationMs":35000,"rare":True},
  {"id":"tin-voice","en":"Tin Voice","zh":"鐵桶回音","descEn":"Every word you speak rings with a metallic echo.","descZh":"你說的每句話都帶著清脆的鐵桶回音。","colorKey":"anomaly","defaultDurationMs":35000,"rare":True},
  {"id":"candle-head","en":"Candle-Head","zh":"燭火頂冠","descEn":"A harmless warm flame hovers above your crown, warding off chills.","descZh":"頭頂懸浮著一簇無害的溫暖燭火，驅散周遭寒意。","colorKey":"positive","defaultDurationMs":50000,"rare":True},
  {"id":"upside-down-pocket","en":"Upside-Down Pocket","zh":"倒置口袋","descEn":"Your pockets feel mysteriously inverted, jingling with unpredictable luck.","descZh":"口袋彷彿神秘倒置，走起路來叮噹作響且運氣起伏不定。","colorKey":"anomaly","defaultDurationMs":45000,"rare":True},
]
with open(ROOT / "content" / "quirky_statuses.json", "w", encoding="utf-8") as f:
  json.dump({"statuses": QUIRKY}, f, ensure_ascii=False, indent=2)

# Add castOutcome config to world.json
w_path = ROOT / "content" / "world.json"
w_data = json.loads(w_path.read_text(encoding="utf-8"))
w_data["castOutcome"] = {
  "failureManaRefundRatio": 0.50,
  "insightBonusPerStack": 0.06,
  "insightMaxBonus": 0.30,
  "failureLuckySideEffectChance": 0.20,
  "backlashSelfDamageFraction": 0.10,
  "backlashManaBurnFraction": 0.25
}
w_path.write_text(json.dumps(w_data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

print(f"OK: Flavour populated on {len(cs_data['skills'])} class + {len(sp_data['skills'])} spatial + {len(sk_data['skills'])} anomaly skills, plus {len(QUIRKY)} quirky statuses.")
