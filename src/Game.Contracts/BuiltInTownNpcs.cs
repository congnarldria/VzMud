using System;
using System.Collections.Generic;

namespace Game.Core
{
    internal static class BuiltInTownNpcs
    {
        internal static void Add(ContentPack pack)
        {
            {
                var t = pack.FindTemplate("guildmaster")!;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "The guildmaster checks each weapon returned to the racks. Even the newest students notice that the heaviest swords move in those hands as lightly as willow branches.";
                t.ZhDescription = "戰士訓練場的戰士長仔細檢查每一件放回架上的兵器。 即使是新來的學徒也看得出，最沉重的劍在對方手中輕得像柳枝。";
            }
            {
                var t = pack.FindTemplate("archmage")!;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "The archmage stands beside the spiral shelves, watching a drifting candle. The candle never drifts anywhere by chance; it seems to breathe in time with the archmage.";
                t.ZhDescription = "大法師站在螺旋書架旁，目光跟著一盞緩緩飄移的燭火。 那盞燭火從未隨風亂飄，彷彿與大法師同聲呼吸。";
            }
            {
                var t = pack.FindTemplate("roguemaster")!;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "The rogue master leans by the doorway, listening to the alley. The rain drips all around, yet the coat remains perfectly dry.";
                t.ZhDescription = "盜賊大師倚在門邊，留意著小巷裡的每一陣動靜。 四周雨水滴落，對方的外套卻始終乾爽。";
            }
            {
                var t = pack.FindTemplate("highpriest")!;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "The high priest arranges offerings of fresh fruit beside the altar. Whenever they pass the windows, the fractured light briefly falls perfectly still.";
                t.ZhDescription = "大祭司在祭壇旁整理供奉的鮮果，神情平和。 每當對方經過窗前，斑斕的光線便會短暫地凝止。";
            }
            {
                var t = pack.FindTemplate("rangermaster")!;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "The ranger master traces a wooded path across an unfolded road map. The map shows valleys that disappeared centuries ago, and the ranger traces them like a familiar walk home.";
                t.ZhDescription = "遊俠大師攤開一張道路圖，用手指沿著林木間的小路移動。 地圖上畫著數百年前便消失的山谷，遊俠指認時卻如數家門。";
            }
            {
                var t = pack.FindTemplate("bardmaster")!;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "The bard master sits beneath the lanterns, tuning a lute. A single quiet note makes the lantern flames lean closer to listen.";
                t.ZhDescription = "吟遊詩人導師坐在燈籠下，輕輕調校琴弦。 輕輕撥動一個音，燈籠裡的火焰便像是傾身聆聽。";
            }
            {
                var t = new NpcTemplate { Id = "barkeep", Name = "Barkeep", Zh = "酒館老闆", Kind = "npc" };
                pack.Templates.Add(t);
                t.Aliases = new List<string> { "barkeep", "keeper", "bartender", "innkeeper", "barman" };
                t.Spd = 8;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "A plain, aproned figure polishes an earthenware mug behind the counter. The mug is cracked, but the hand holding it has never seemed to tremble, even when the dungeon bell rings.";
                t.ZhDescription = "一位繫著樸素圍裙的老闆在吧檯後擦拭陶杯。杯子已經裂了，但即使地城鐘聲響起，握著杯子的那隻手也從未顫抖。";
                t.Talk.Add(new BilingualText { En = "Sit down and warm yourself. The bone soup is fresh today.", Zh = "坐下來暖和一下吧，今天的大骨湯剛煮好。" });
                t.Talk.Add(new BilingualText { En = "Every evening someone swears they will reach the bottom of the dungeon. Most come back for breakfast.", Zh = "每天晚上都有人發誓要走到地城最底層，大多數人隔天早上就回來吃早餐了。" });
            }
            {
                var t = new NpcTemplate { Id = "scout", Name = "Off-duty Scout", Zh = "歇腳的斥候", Kind = "npc" };
                pack.Templates.Add(t);
                t.Aliases = new List<string> { "scout", "scouts", "patron", "patrons" };
                t.Spd = 8;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "A scout in a faded travelling coat rolls a handful of dice across the oak table. The dice always seem to stop exactly where they were meant to.";
                t.ZhDescription = "一名穿著褪色旅行外套的斥候，在橡木桌上擲著骨骰。那些骰子似乎總會停在他想要的位置。";
                t.Talk.Add(new BilingualText { En = "Off duty, finally. Care to roll a game?", Zh = "終於輪休了，要不要來擲一把？" });
                t.Talk.Add(new BilingualText { En = "Take the eastern road only as far as the gate. After that, trust your lantern.", Zh = "從東邊走到地城入口後，就只能依靠你的提燈了。" });
            }
            {
                var t = new NpcTemplate { Id = "merchant", Name = "Market Merchant", Zh = "廣場攤販", Kind = "npc" };
                pack.Templates.Add(t);
                t.Aliases = new List<string> { "merchant", "merchants", "vendor", "trader", "shopkeeper", "stall" };
                t.Spd = 8;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "The merchant wears a sun-bleached vest and arranges sweet potatoes, pineapple, and small iron trinkets. A full crate is moved aside with the ease of someone shifting a feather.";
                t.ZhDescription = "攤販穿著褪色的背心，擺弄著烤地瓜、鳳梨與鐵製小玩意。對方挪開一整箱貨時，輕鬆得像在撥動一根羽毛。";
                t.Talk.Add(new BilingualText { En = "Sweet potatoes, still warm from the coals!", Zh = "烤地瓜喔，剛從炭火上拿下來！" });
                t.Talk.Add(new BilingualText { En = "Everything on this stall came from a different corner of the valley.", Zh = "這個攤位上的東西，來自山谷裡各個不同的角落。" });
            }
            {
                var t = new NpcTemplate { Id = "adventurer", Name = "Adventurer", Zh = "鋼鐵靴冒險者", Kind = "npc" };
                pack.Templates.Add(t);
                t.Aliases = new List<string> { "adventurer", "adventurers", "adventuress" };
                t.Spd = 8;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "An adventurer in steel boots compares hand-drawn maps beside the notice board. Several of the oldest maps bear the same small mark that is scratched into the adventurer's belt.";
                t.ZhDescription = "一名穿著鐵靴的冒險者在佈告欄旁對照手繪地圖。幾張最古老的地圖上，都有與對方腰帶刻痕相同的小記號。";
                t.Talk.Add(new BilingualText { En = "The notice board says the upper tunnels are quiet. The board has been wrong before.", Zh = "佈告上說上層甬道很平靜，不過佈告以前也錯過。" });
                t.Talk.Add(new BilingualText { En = "I map every corridor I survive. It keeps the nightmares organized.", Zh = "我把每條活著走出來的甬道都畫下來，這樣連惡夢都能整理得井然有序。" });
            }
            {
                var t = new NpcTemplate { Id = "pigeons", Name = "Fountain Pigeons", Zh = "石泉白鴿", Kind = "npc" };
                pack.Templates.Add(t);
                t.Aliases = new List<string> { "pigeons", "pigeon", "bird", "birds" };
                t.Spd = 8;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "A pair of white pigeons preens on the mossy rim of the fountain. Their calm eyes follow every movement in the square, and neither bird flinches at the sound of steel.";
                t.ZhDescription = "一對白鴿在長滿青苔的石泉邊緣梳理羽毛。牠們平靜地注視廣場上的動靜，即使聽到鋼鐵聲也毫不驚動。";
                t.Talk.Add(new BilingualText { En = "The pigeons coo and settle more comfortably on the fountain rim.", Zh = "白鴿咕咕叫了幾聲，在石泉邊緣站得更舒服了。" });
                t.Talk.Add(new BilingualText { En = "One pigeon tilts its head and watches you without blinking.", Zh = "其中一隻白鴿歪著頭，目不轉睛地看著你。" });
            }
            {
                var t = new NpcTemplate { Id = "spectator", Name = "Arena Spectator", Zh = "競技場觀眾", Kind = "npc" };
                pack.Templates.Add(t);
                t.Aliases = new List<string> { "spectator", "spectators", "crowd", "onlooker" };
                t.Spd = 8;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "A spectator in ordinary festival clothes leans over the wooden railing. When a loose stone falls from the upper stands, the spectator catches it without looking away from the sand.";
                t.ZhDescription = "一名穿著尋常節慶衣裳的觀眾倚著木頭欄杆。上層看台掉下一塊鬆動的石頭，對方眼睛沒離開沙地，便伸手接住了它。";
                t.Talk.Add(new BilingualText { En = "Nothing like a good bout in the afternoon sun!", Zh = "午後的陽光下看一場精彩比武，再好不過了！" });
                t.Talk.Add(new BilingualText { En = "Bring a friend if you want to duel. The crowd is friendlier than it sounds.", Zh = "想比武就帶個朋友來吧，觀眾可比聽起來友善多了。" });
            }
            {
                var t = new NpcTemplate { Id = "duelist", Name = "Arena Duelist", Zh = "競技場決鬥者", Kind = "npc" };
                pack.Templates.Add(t);
                t.Aliases = new List<string> { "duelist", "duelists", "fighter", "gladiator" };
                t.Spd = 8;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "A dust-covered duelist tests the edge of a newly forged blade. Each practice stroke ends in perfect stillness, and not a grain of sand lands on the duelist's clothes.";
                t.ZhDescription = "一名沾著沙塵的決鬥者試著新鍛刀刃的鋒芒。每一次揮劍都以完全靜止作結，竟沒有一粒沙落到對方衣上。";
                t.Talk.Add(new BilingualText { En = "A new blade needs a patient hand.", Zh = "新刀需要有耐心的手來使用。" });
                t.Talk.Add(new BilingualText { En = "I lost my first dozen bouts here. I stopped counting after that.", Zh = "我在這裡輸了最初十幾場比武，之後就不再數了。" });
            }
            {
                var t = new NpcTemplate { Id = "shadow-figure", Name = "Quiet Alley Figure", Zh = "暗巷中的身影", Kind = "npc" };
                pack.Templates.Add(t);
                t.Aliases = new List<string> { "shadow-figure", "figure", "stranger" };
                t.Spd = 8;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "A quiet figure in a patched grey coat practices passing a coin between their fingers. Occasionally the coin seems to pass through the closed fist itself.";
                t.ZhDescription = "一名穿著打補丁灰外套的沉默身影，練習讓硬幣在指間穿梭。偶爾那枚硬幣彷彿直接穿透了握緊的拳頭。";
                t.Talk.Add(new BilingualText { En = "Keep your purse close. Not because of me. Mostly.", Zh = "看好你的錢袋。不是因為我啦……大部分不是。" });
                t.Talk.Add(new BilingualText { En = "The alley is quieter than the square, if you know which puddles to avoid.", Zh = "只要知道避開哪些水窪，這條小巷比廣場安靜多了。" });
            }
            {
                var t = new NpcTemplate { Id = "traveler", Name = "Travelling Storyteller", Zh = "說故事的旅人", Kind = "npc" };
                pack.Templates.Add(t);
                t.Aliases = new List<string> { "traveler", "travellers", "travelers", "traveller", "storyteller" };
                t.Spd = 8;
                t.Hp = 60000; t.Atk = 1800; t.Def = 90; t.Level = 90; t.Power = 90; t.Aggressive = false; t.RespawnSeconds = 120; t.Provokable = true;
                t.Description = "A traveller in a rain-worn cloak tunes a small wooden harp near the stage. Dust hangs motionless in the lantern light whenever the traveller pauses mid-song.";
                t.ZhDescription = "一名披著雨痕斗篷的旅人，在舞台旁調校一把小木琴。旅人唱到一半停頓時，燈光照下的塵埃彷彿也凝在空中。";
                t.Talk.Add(new BilingualText { En = "Every road has a song. I am still looking for the last verse.", Zh = "每條路都有自己的歌，我還在尋找最後一段歌詞。" });
                t.Talk.Add(new BilingualText { En = "I crossed three valleys to hear the bard here. Worth every blister.", Zh = "我翻過三座山谷，就是為了聽這裡的吟遊詩人唱歌，腳上的水泡都值得。" });
            }
            pack.Placements.Add(new NpcPlacement { Id = "ambient-barkeep", TemplateId = "barkeep", MapId = "town:tavern", X = 3, Y = 1 });
            pack.Placements.Add(new NpcPlacement { Id = "ambient-scout", TemplateId = "scout", MapId = "town:tavern", X = 4, Y = 2 });
            pack.Placements.Add(new NpcPlacement { Id = "ambient-merchant", TemplateId = "merchant", MapId = "town", X = 10, Y = 11 });
            pack.Placements.Add(new NpcPlacement { Id = "ambient-adventurer", TemplateId = "adventurer", MapId = "town", X = 10, Y = 11 });
            pack.Placements.Add(new NpcPlacement { Id = "ambient-pigeons", TemplateId = "pigeons", MapId = "town", X = 10, Y = 11 });
            pack.Placements.Add(new NpcPlacement { Id = "ambient-spectator", TemplateId = "spectator", MapId = "arena", X = 1, Y = 2 });
            pack.Placements.Add(new NpcPlacement { Id = "ambient-duelist", TemplateId = "duelist", MapId = "arena", X = 3, Y = 2 });
            pack.Placements.Add(new NpcPlacement { Id = "ambient-shadow-figure", TemplateId = "shadow-figure", MapId = "town", X = 3, Y = 19 });
            pack.Placements.Add(new NpcPlacement { Id = "ambient-traveler", TemplateId = "traveler", MapId = "town:stage", X = 1, Y = 2 });
        }
    }
}
