# 地城戰棋 MUD（第一個可玩里程碑）

這是一款**伺服器權威**的策略探險 RPG。第一階段以 **telnet 文字 MUD** 遊玩：所有移動、組隊、戰鬥、掉落都由伺服器判定，客戶端只送指令、顯示結果。之後的 Unity Android 客戶端會連同一台伺服器，並用結構化協定畫**小地圖**。3D 第一人稱視角僅保留為未來概念。

設計原則：

- 不能靠改客戶端座標、血量、掉落來作弊。
- 沒有 API Key 也能完整遊玩（手動或本地掛機）。
- BYOK AI 只是可選決策器，失敗時自動降級為本地掛機。

## 系統需求

- Windows 10（或 Linux / macOS）
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) 或更新版本
- 任一 telnet 客戶端：Windows 內建 `telnet`、PuTTY、Mudlet

確認 SDK：

```bat
dotnet --version
```

## 在 Windows 10 啟動伺服器

1. 開啟「命令提示字元」或 PowerShell，進入本專案目錄。
2. 建置並執行：

```bat
dotnet build
dotnet run --project src\Game.Server
```

預設：

- telnet 文字埠：`4000`
- JSON Lines 結構化埠：`4001`
- 角色存檔：執行檔旁的 `data\players\`

可改埠：

```bat
dotnet run --project src\Game.Server -- --telnet-port 4000 --json-port 4001
```

若 Windows 提示防火牆，允許私人網路即可。本機測試不必對外開放。

## 用 telnet 連線

Windows 10 若尚未安裝 telnet 用戶端：

```bat
dism /online /Enable-Feature /FeatureName:TelnetClient
```

建議使用 **UTF-8**。Windows 內建 telnet 對中文支援較弱，較穩的選擇是 PuTTY 或 Mudlet：

- PuTTY：連線類型選 Telnet，主機 `localhost`，埠 `4000`。Window → Translation 將字元集設為 UTF-8。
- Mudlet：新增設定，主機 `localhost`，埠 `4000`，編碼 UTF-8。

內建 telnet：

```bat
chcp 65001
telnet localhost 4000
```

連上後：

1. 輸入角色名稱（新名稱會自動建立角色）
2. 輸入密碼（至少 4 碼；只存雜湊）
3. 輸入 `說明` 查看指令

兩名玩家可各自開一個 telnet 視窗，組隊後一起進地城。

## 建議的第一輪玩法

1. 兩人登入，都停在城鎮廣場。
2. 隊長：`邀請 對方名字`；對方：`接受`
3. 隊長：`進入地城`（隊伍會一起進入）
4. `東`、再 `東`，遭遇哥布林，進入 8×6 戰棋
5. `移動 2 1` 靠近後 `攻擊 哥布林`，或輸入 `自動` 讓本地 AI 代打
6. 勝利後 `撿起` 取得金幣與程序生成裝備
7. `地圖` 可在 telnet 看 ASCII 小地圖；Unity 客戶端之後改讀 JSON 快照

入口與深處石門可 `回城`。酒館可 `休息`、`購買 藥水`。競技場可 `挑戰 名字`，使用同一套戰棋引擎。

## 指令列表

| 類別 | 中文 | 英文別名 |
| --- | --- | --- |
| 說明 | 說明、幫助 | help、? |
| 觀察 | 看、查看 | look、l |
| 移動 | 北南東西、前進、後退、左轉、右轉 | n/s/e/w、forward、back、left、right |
| 地圖 | 地圖、小地圖 | map |
| 地城 | 進入地城、回城 | enter、leave |
| 寶物 | 打開、撿起、拾取 | open、get、pickup |
| 角色 | 狀態、背包、裝備 名稱、使用 藥水 | status、inv、equip、use |
| 城鎮 | 休息、購買 藥水 | rest、buy |
| 隊伍 | 邀請 名字、接受、拒絕、隊伍、離隊 | invite、accept、decline、party |
| 戰鬥 | 移動 x y、攻擊 目標、待機 | move、attack、wait |
| 競技 | 挑戰 名字 | challenge、pk |
| 模式 | 自動、手動、軍師 | auto、manual、ai |
| 社交 | 說 文字、在線 | say、who |
| 離開 | 離開遊戲 | quit |

中文動詞可與受詞黏在一起，例如 `攻擊哥布林`。

## 架構

```
src/Game.Core     netstandard2.1 類別庫（Unity 可參考）
  資料模型、地城網格、隊伍、戰棋、指令解析、LocalAuto、小地圖快照
src/Game.Server   .NET 8 主控台
  telnet、JSON Lines、登入雜湊、JSON 存檔、AI_BYOK HTTP stub
tests/Game.Tests  核心單元測試 + 真實 TCP 連線測試
```

### 伺服器權威

- 客戶端不能指定自己的座標、傷害、掉落或裝備數值。
- `GameWorld.Execute` 是唯一寫入點。
- 裝備數值依地城深度夾上限（`LootGenerator.ClampToDepth`）。
- 密碼以 PBKDF2-SHA256 雜湊保存。

### 統一決策（策略模式）

`Manual`、`LocalAuto`、`AI_BYOK` 都產出同一種 `ActionCommand`，再交給 `GameWorld`。

- `自動`：本地權重規則，免 API。血量低於 35% 喝藥、撿寶、戰棋集火殘血。
- `軍師`：OpenAI 相容 `/v1/chat/completions`。金鑰只讀環境變數 `MUD_AI_API_KEY`（可選 `MUD_AI_BASE_URL`、`MUD_AI_MODEL`）。缺金鑰、逾時或錯誤時提示「AI 暫時離線，已自動切換為本地掛機模式」。**請勿把真實金鑰寫進程式或提交到版本庫。**

### 探索與隊伍

- 地城是網格，支援面向（前進／後退／左轉／右轉）與羅盤移動。
- 隊伍最多 4 名真實玩家；同一格最多 4 名角色；隊伍一起移動。
- 隊長負責探索移動。

### 戰鬥

- FEH 風格小棋盤（預設 8×6），先移動再攻擊。
- telnet 以 ASCII 顯示棋盤。
- 怪物戰與競技場 PK 共用 `BattleEngine`。

## JSON Lines 協定（給未來 Unity 小地圖）

連線 `localhost:4001`，每行一則 UTF-8 JSON。

客戶端 → 伺服器：

```json
{"op":"login","name":"阿明","password":"secret"}
{"op":"cmd","text":"北"}
{"op":"state"}
```

伺服器 → 客戶端：

```json
{"type":"hello","protocol":1,"encoding":"utf-8"}
{"type":"log","text":"歡迎回來，阿明。"}
{"type":"state","state":{ "...小地圖、隊伍、戰鬥..." }}
```

`state` 主要欄位：

- `width` / `height` / `x` / `y` / `facing`
- `tiles[]`：`kind`、`explored`、`visible`、`hasMonster`、`hasChest`、`occupantCount`、`depth`
- `party[]`、`occupants[]`
- `battle`：棋盤尺寸、單位座標與 HP（未戰鬥時為 null）

未探索格子的 `kind` 為 `unknown`，避免客戶端透视作弊。小地圖資料全部由伺服器計算。

## 測試

```bat
dotnet test
```

包含：

- 指令解析（中英、黏寫中文）
- 移動與撞牆
- 隊伍同格移動、每格 4 人上限
- 戰棋距離驗證與完整戰鬥勝利掉落
- 真實 TCP：兩名玩家登入、組隊、探索、戰鬥、撿取

## 尚未完成（刻意留到後續）

- Unity Android 客戶端與真正的圖形小地圖
- 3D 第一人稱視角
- 離線掛機收益
- 開發者酒館彩蛋
- 完整 BYOK 劇情生成與玩家自填金鑰 UI
- 更多樓層與程序生成地城

## 授權

本專案以 **GNU General Public License v3.0 only**（`GPL-3.0-only`）授權。完整條文見根目錄的 [`LICENSE`](LICENSE)。下面是白話說明，法律效力仍以 `LICENSE` 全文為準。

- 任何人都可以使用、研究、修改本程式，也可以再散布。
- 若你散布修改過的程式或執行檔，必須同樣以 GPL-3.0 釋出對應原始碼，並保留授權與著作權聲明。
- 若你只是在網路上架設修改過的伺服器給玩家連線遊玩，而沒有把程式或執行檔交給對方，GPL-3.0 **不要求**你因此公開原始碼。GPL-3.0 的原始碼義務發生在「散布」程式時；單純透過網路與使用者互動、且沒有交付副本，不算散布。

歡迎 fork 並送 Pull Request，見 [`CONTRIBUTING.md`](CONTRIBUTING.md)。
