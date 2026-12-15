<p align="center">
  <img src="docs/images/strip-sakura.gif" alt="灯条上播放的樱花动画" width="820">
</p>

<p align="center"><a href="README.zh-TW.md">繁體中文</a> ｜ <b>简体中文</b> ｜ <a href="README.md">English</a></p>

<h1 align="center">OpenLinq Matrix Plus</h1>

<p align="center">
  <b>Phanteks Matrix900</b> 机箱灯条（90 × 10 RGB）的 Windows 控制软件<br>
  八重樱主题・简体中文／繁體中文／English 界面・第一次用也不会迷路
</p>

> [!NOTE]
> 这是非官方软件，与 Phanteks 没有关联。灯条的官方控制软件是 Phanteks 的 **NexLinq**；两个程序不能同时控制灯条，使用本程序前请先关闭 NexLinq。

---

## 灯条上可以显示什么

Matrix900 由一条 **60 格**和一条 **30 格**的灯条组成，中间有物理间隔。下面的图都是程序实际渲染出来的画面，按一颗颗 LED 的样子画出来。

| 画面 | 灯条上的样子 |
|------|--------------|
| **时钟**：24 或 12 小时制，可显示秒数 | <img src="docs/images/strip-clock.png" width="520" alt="时钟"> |
| **日期**：多种格式，星期可用英文或德文缩写 | <img src="docs/images/strip-date.png" width="520" alt="日期"> |
| **文字**：英文字母、数字和常用符号；太长时可以改成跑马灯 | <img src="docs/images/strip-text.png" width="520" alt="文字"> |
| **系统监控**：CPU / GPU 使用率与温度、内存、风扇转速 | <img src="docs/images/strip-metrics.png" width="520" alt="系统监控"> |
| **樱花动画**：内置动画，也可以导入别人做的动画 | <img src="docs/images/strip-sakura.gif" width="520" alt="樱花动画"> |

另外还有**纯色**、**全黑**（关闭灯条画面），以及用设计工作室**自己设计**的布局。

## 主界面：点一下就换

<img src="docs/images/zh-Hans/screen-main.png" alt="主界面" width="860">

- **点一张卡片，灯条马上换成那个画面。** 没有“应用”按钮，右边的每个调整也都即时生效。
- 上方的预览就是灯条真正的样子，60 格和 30 格分开画。
- 颜色有常用色可以直接点，也可以选任意颜色；亮度在右上角。
- 最下面的“调试信息”默认收起，需要时再打开。

## 打字时就告诉你哪里不行

<img src="docs/images/zh-Hans/screen-text-hints.png" alt="文字提示" width="860">

灯条的字体只有英文大写字母、数字和少数符号。输入中文、小写或太长的句子时，程序会用大白话说明会发生什么，太长时一键就能改成跑马灯。

## 动画

<img src="docs/images/zh-Hans/screen-animation.png" alt="动画设置" width="860">

- 可以**暂停**，灯条会停在当前那一帧，不会跳回时钟。
- 播放速度可调 **每秒 0 ~ 4.5 张**。实测每秒 4 张以内很稳定，超过时灯条偶尔会卡一下。
- 导入别人分享的动画或画面只要一个按钮，程序会自己判断文件类型，加进“我的画面”。

## 设计工作室：拖一拖就排好

<img src="docs/images/zh-Hans/screen-studio.png" alt="设计工作室" width="860">

- 在左边点一下就能加入组件：文字、时钟、日期、跑马灯、系统数值、系统长条、小图标。
- 在灯条上**拖动移动**，**拉左右边缘调整宽度**。区块不会互相重叠，碰到旁边的会停住，也会自动对齐两条灯条的交界。
- 放不下内容的区块会用红框标出来并说明原因。
- 可以从模板开始，随时**撤销 / 重做**；先“放到灯条上试试”，满意再“保存到我的画面”。

## 关掉窗口，灯条照样显示

<table>
  <tr>
    <td width="50%"><img src="docs/images/zh-Hans/screen-close-dialog.png" alt="关闭时的选择"></td>
    <td width="50%"><img src="docs/images/zh-Hans/screen-settings.png" alt="设置"></td>
  </tr>
</table>

- 关闭窗口时可以选择**缩到右下角**：改由一个很小的后台程序接手（约 10 MB 内存），灯条继续显示当前的画面，动画也继续播放。
- 右下角的樱花图标可以暂停、换成其他画面，或打开主窗口。
- 默认**开机时自动在后台运行**，重启后灯条会恢复上次的画面；在“设置”里可以关掉。
- **界面语言**：简体中文、繁體中文、English，默认跟随 Windows 的显示语言，也可以在“设置”里指定；切换语言时窗口会重新打开，灯条上的画面不会中断。

## 找不到灯条时

<img src="docs/images/zh-Hans/screen-not-found.png" alt="找不到灯条" width="860">

程序会列出要检查的地方：USB 线是否接好、官方 NexLinq 是否还开着。接好后不用重启本程序，会自动连上。

---

## 安装与运行

需要 **Windows 10 / 11（x64）**。

1. 从[最新版本](https://github.com/WWW5911/OpenLinq-Matrix-Plus/releases/latest)下载 `OpenLinqMatrixPlus-<版本>-win-x64.zip`。
2. 解压到任意位置，运行 `OpenLinqMatrixPlus.exe`。无需另外安装任何东西（已包含 .NET）。

首次运行时 Windows SmartScreen 可能提示这是未签名的程序：点击“更多信息 → 仍要运行”即可。

<details>
<summary>从源码编译</summary>

安装 [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)，然后：

```sh
dotnet build NexWinLinq.sln -c Release
```

再运行 `src/NexWinLinq.App/bin/Release/net9.0/OpenLinqMatrixPlus.exe`。

</details>

**温度和风扇转速**通常需要以管理员身份运行才能读取，否则会显示“--”。程序的“设置”里有一个按钮可以用管理员身份重新打开。

设置、上次的画面和“我的画面”保存在 `%LOCALAPPDATA%\OpenLinqMatrixPlus`。

## 让 AI 帮你设计灯光

点程序上方的 **AI 设计**，一步就能连上 Claude Desktop、Claude Code 或其他支持 [MCP](https://modelcontextprotocol.io) 的 AI 助手。然后用一句话描述想要的效果（例如“樱花花瓣慢慢飘落，背景完全不亮”）：AI 会逐格画出动画、先看预览图检查，再放到灯条上，并存进“我的画面”。它知道灯条分成两段、只有“关灯”才完全不亮，也知道多快的速度最流畅。详见 [docs/mcp-server.md](docs/mcp-server.md)。

## 文件格式

- 画面（布局设计）：[docs/profile-format.md](docs/profile-format.md)，示例在 `samples/`。
- 动画（逐帧像素）：[docs/animation-format.md](docs/animation-format.md)，示例 `samples/sakura_frames.json`。

## 开发

| 项目 | 内容 |
|------|------|
| `src/NexWinLinq.Core` | 通信协议、HID 传输、渲染、组件、布局合成、文件格式、界面文字。不含界面。 |
| `src/NexWinLinq.Platform.Windows` | 系统数值（CPU、GPU、内存、风扇）。 |
| `src/NexWinLinq.App` | 主程序（Avalonia）：主界面、设计工作室、设置。 |
| `src/NexWinLinq.Background` | 后台运行的小程序（Win32 托盘，不加载界面框架）。 |
| `src/NexWinLinq.Mcp` | 给 AI 助手用的 MCP 服务器（以 `OpenLinqMatrixPlus.exe --mcp` 运行）。 |
| `tools/NexWinLinq.Probe` | 硬件测试用的命令行工具。 |
| `tests/NexWinLinq.Core.Tests` | 单元测试。 |

源代码的项目和命名空间沿用 `NexWinLinq.*` 这个内部名称。界面文字放在 `src/NexWinLinq.Core/Localization/Strings/` 的三个 JSON 文件（`zh-Hant`、`zh-Hans`、`en`），新增文字时三个文件都要加上同一个键，单元测试会检查。

```sh
dotnet test tests/NexWinLinq.Core.Tests                                # 单元测试
dotnet run --project src/NexWinLinq.App -- --selftest                  # 界面冒烟测试
dotnet run --project src/NexWinLinq.App -- --screenshot shots          # 把每个界面输出成 PNG
dotnet run --project src/NexWinLinq.App -- --readme-images docs/images --lang zh-Hans   # 重新生成 README 的图片
```

以上三种模式都在沙盒中运行：不连接灯条，也不会写入设置或“我的画面”。加上 `--lang zh-Hant`、`--lang zh-Hans` 或 `--lang en` 可以指定界面语言。`--readme-images` 把窗口截图放在 `docs/images/<语言>/`，灯条图片放在 `docs/images/`，并把动画的每一帧输出到 `sakura-frames/`，再用 ffmpeg 合成 GIF（合成后可删掉那个文件夹）：

```sh
ffmpeg -framerate 4 -i docs/images/sakura-frames/f%03d.png \
  -vf "split[a][b];[a]palettegen=max_colors=64:stats_mode=full[p];[b][p]paletteuse=dither=none:diff_mode=rectangle" \
  -loop 0 docs/images/strip-sakura.gif
```

## 硬件说明

- 灯条的更新方式与官方 NexLinq 相同：保持连接、根据设备回应分段上传整帧画面，最后发送启用指令。
- 每次换一整帧画面都需要一点时间，所以动画最快每秒 4.5 张；推得太快，灯条会停在同一帧。
- “彩虹颜色”会持续更新灯条，建议偶尔使用。

---

Phanteks、Matrix900 与 NexLinq 是 Phanteks 的商标，本项目仅为兼容的第三方软件。
