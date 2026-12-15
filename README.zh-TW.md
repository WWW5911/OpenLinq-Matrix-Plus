<p align="center">
  <img src="docs/images/strip-sakura.gif" alt="燈條上播放的櫻花動畫" width="820">
</p>

<p align="center"><b>繁體中文</b> ｜ <a href="README.zh-CN.md">简体中文</a> ｜ <a href="README.md">English</a></p>

<h1 align="center">OpenLinq Matrix Plus</h1>

<p align="center">
  <b>Phanteks Matrix900</b> 機殼燈條（90 × 10 RGB）的 Windows 控制軟體<br>
  八重櫻主題・繁體中文／简体中文／English 介面・第一次用也不會迷路
</p>

> [!NOTE]
> 這是非官方軟體，與 Phanteks 沒有關聯。燈條的官方控制軟體是 Phanteks 的 **NexLinq**；兩個程式不能同時控制燈條，使用本程式前請先關閉 NexLinq。

---

## 燈條上可以顯示什麼

Matrix900 由一條 **60 格**和一條 **30 格**的燈條組成，中間有實體間隔。下面的圖都是程式實際算出來的畫面，用一顆顆 LED 的樣子畫出來。

| 畫面 | 燈條上的樣子 |
|------|--------------|
| **時鐘**：24 或 12 小時制，可顯示秒數 | <img src="docs/images/strip-clock.png" width="520" alt="時鐘"> |
| **日期**：多種格式，星期可用英文或德文縮寫 | <img src="docs/images/strip-date.png" width="520" alt="日期"> |
| **文字**：英文字母、數字和常用符號；太長時可以改成跑馬燈 | <img src="docs/images/strip-text.png" width="520" alt="文字"> |
| **系統監控**：CPU / GPU 使用率與溫度、記憶體、風扇轉速 | <img src="docs/images/strip-metrics.png" width="520" alt="系統監控"> |
| **櫻花動畫**：內建動畫，也可以匯入別人做的動畫 | <img src="docs/images/strip-sakura.gif" width="520" alt="櫻花動畫"> |

另外還有**純色**、**全黑**（關掉燈條畫面），以及用設計工作室**自己設計**的版面。

## 主畫面：點一下就換

<img src="docs/images/zh-Hant/screen-main.png" alt="主畫面" width="860">

- **點一張卡片，燈條馬上換成那個畫面。** 沒有「套用」按鈕，右邊的每個調整也都即時生效。
- 上方的預覽就是燈條真正的樣子，60 格和 30 格分開畫。
- 顏色有常用色可以直接點，也可以挑任何顏色；亮度在右上角。
- 最下面的「除錯資訊」收合著，需要時再打開。

## 打字時就告訴你哪裡不行

<img src="docs/images/zh-Hant/screen-text-hints.png" alt="文字提示" width="860">

燈條的字型只有英文大寫字母、數字和少數符號。輸入中文、小寫或太長的句子時，程式會用白話說明會發生什麼事，太長時一鍵就能改成跑馬燈。

## 動畫

<img src="docs/images/zh-Hant/screen-animation.png" alt="動畫設定" width="860">

- 可以**暫停**，燈條會停在目前那一格，不會跳回時鐘。
- 播放速度可調 **每秒 0 ~ 4.5 張**。實測每秒 4 張以內很穩定，超過時燈條偶爾會卡住一下。
- 匯入別人分享的動畫或畫面只要一個按鈕，程式會自己判斷檔案種類，加進「我的畫面」。

## 設計工作室：用拖的排版面

<img src="docs/images/zh-Hant/screen-studio.png" alt="設計工作室" width="860">

- 從左邊點一下就能加入元件：文字、時鐘、日期、跑馬燈、系統數值、系統長條、小圖示。
- 在燈條上**拖曳移動**，**拉左右邊緣調整寬度**。區塊不會互相重疊，碰到旁邊的會停住，也會自動對齊兩條燈條的交界。
- 放不下內容的區塊會用紅框標出來並說明原因。
- 可以從範本開始，隨時**復原 / 重做**；先「放到燈條上試試」，滿意再「儲存到我的畫面」。

## 關掉視窗，燈條照樣顯示

<table>
  <tr>
    <td width="50%"><img src="docs/images/zh-Hant/screen-close-dialog.png" alt="關閉時的選擇"></td>
    <td width="50%"><img src="docs/images/zh-Hant/screen-settings.png" alt="設定"></td>
  </tr>
</table>

- 關閉視窗時可以選擇**縮到右下角**：改由一個很小的背景程式接手（約 10 MB 記憶體），燈條繼續顯示目前的畫面，動畫也繼續播。
- 右下角的櫻花圖示可以暫停、換成其他畫面，或打開主視窗。
- 預設**開機時自動在背景執行**，重開機後燈條會恢復上次的畫面；在「設定」裡可以關掉。
- **介面語言**：繁體中文、简体中文、English，預設跟隨 Windows 的顯示語言，也可以在「設定」裡指定；換語言時視窗會重新開啟，燈條上的畫面不會中斷。

## 找不到燈條時

<img src="docs/images/zh-Hant/screen-not-found.png" alt="找不到燈條" width="860">

程式會列出要檢查的地方：USB 線是否接好、官方 NexLinq 是否還開著。接好後不用重開本程式，會自動連上。

---

## 安裝與執行

需要 **Windows 10 / 11（x64）**。

1. 到[最新版本](https://github.com/WWW5911/OpenLinq-Matrix-Plus/releases/latest)下載 `OpenLinqMatrixPlus-<版本>-win-x64.zip`。
2. 解壓縮到任何地方，執行 `OpenLinqMatrixPlus.exe`。不用另外安裝任何東西（.NET 已經包含在內）。

第一次執行時 Windows SmartScreen 可能會警告這是未簽署的程式：按「其他資訊 → 仍要執行」即可。

<details>
<summary>從原始碼編譯</summary>

安裝 [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)，然後：

```sh
dotnet build NexWinLinq.sln -c Release
```

再執行 `src/NexWinLinq.App/bin/Release/net9.0/OpenLinqMatrixPlus.exe`。

</details>

**溫度和風扇轉速**通常需要用系統管理員身分執行才讀得到，否則會顯示「--」。程式的「設定」裡有一個按鈕可以用管理員身分重新開啟。

設定、上次的畫面和「我的畫面」存放在 `%LOCALAPPDATA%\OpenLinqMatrixPlus`。

## 讓 AI 幫你設計燈光

按程式上方的 **AI 設計**，一步就能連上 Claude Desktop、Claude Code 或其他支援 [MCP](https://modelcontextprotocol.io) 的 AI 助理。接著用一句話描述想要的效果（例如「櫻花花瓣慢慢飄落，背景完全不亮」）：AI 會一格一格畫出動畫、先看預覽圖檢查，再放到燈條上，並存進「我的畫面」。它知道燈條分成兩段、只有「關燈」才完全不亮，也知道多快的速度最順。詳見 [docs/mcp-server.md](docs/mcp-server.md)。

## 檔案格式

- 畫面（版面設計）：[docs/profile-format.md](docs/profile-format.md)，範例在 `samples/`。
- 動畫（逐格像素）：[docs/animation-format.md](docs/animation-format.md)，範例 `samples/sakura_frames.json`。

## 開發

| 專案 | 內容 |
|------|------|
| `src/NexWinLinq.Core` | 通訊協定、HID 傳輸、繪製、元件、版面合成、檔案格式、介面文字。不含介面。 |
| `src/NexWinLinq.Platform.Windows` | 系統數值（CPU、GPU、記憶體、風扇）。 |
| `src/NexWinLinq.App` | 主程式（Avalonia）：主畫面、設計工作室、設定。 |
| `src/NexWinLinq.Background` | 背景執行的小程式（Win32 系統匣，不載入介面框架）。 |
| `src/NexWinLinq.Mcp` | 給 AI 助理用的 MCP 伺服器（以 `OpenLinqMatrixPlus.exe --mcp` 執行）。 |
| `tools/NexWinLinq.Probe` | 硬體測試用的命令列工具。 |
| `tests/NexWinLinq.Core.Tests` | 單元測試。 |

原始碼的專案與命名空間沿用 `NexWinLinq.*` 這個內部名稱。介面文字放在 `src/NexWinLinq.Core/Localization/Strings/` 的三個 JSON 檔（`zh-Hant`、`zh-Hans`、`en`），新增文字時三個檔案都要加上同一個鍵，單元測試會檢查。

```sh
dotnet test tests/NexWinLinq.Core.Tests                                # 單元測試
dotnet run --project src/NexWinLinq.App -- --selftest                  # 介面冒煙測試
dotnet run --project src/NexWinLinq.App -- --screenshot shots          # 把每個畫面輸出成 PNG
dotnet run --project src/NexWinLinq.App -- --readme-images docs/images --lang zh-Hant   # 重新產生 README 的圖片
```

以上三種模式都在沙盒中執行：不連接燈條，也不會寫入設定或「我的畫面」。加上 `--lang zh-Hant`、`--lang zh-Hans` 或 `--lang en` 可以指定介面語言。`--readme-images` 把視窗截圖放在 `docs/images/<語言>/`，燈條圖片放在 `docs/images/`，並把動畫的每一格輸出到 `sakura-frames/`，再用 ffmpeg 合成 GIF（合成後可刪掉那個資料夾）：

```sh
ffmpeg -framerate 4 -i docs/images/sakura-frames/f%03d.png \
  -vf "split[a][b];[a]palettegen=max_colors=64:stats_mode=full[p];[b][p]paletteuse=dither=none:diff_mode=rectangle" \
  -loop 0 docs/images/strip-sakura.gif
```

## 硬體說明

- 燈條的更新方式與官方 NexLinq 相同：維持連線、依裝置回應分段上傳整張畫面，最後送出啟用指令。
- 每次換一整張畫面都需要一點時間，所以動畫最快每秒 4.5 張；推得太快，燈條會停在同一張。
- 「彩虹顏色」會持續更新燈條，建議偶爾使用。

---

Phanteks、Matrix900 與 NexLinq 是 Phanteks 的商標，本專案僅為相容的第三方軟體。
