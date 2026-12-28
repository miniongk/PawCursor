<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/brand/pawcursor-horizontal-dark.png"/>
  <img src="assets/brand/pawcursor-horizontal.png" width="272" alt="PawCursor"/>
</picture>

**PawCursor · 桌面小伙伴**

让三花追着光标跑，给赤狐戴顶贝雷帽，或者在屏幕一角养只捧着零食的仓鼠。

**简体中文** · [繁體中文](README.zh-Hant.md) · [English](README.en.md)

**[Windows 2.4.1 安装包](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-2.4.1-Windows-x64.msi) · [免安装 ZIP](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-win-x64.zip) · [macOS 2.4.1 DMG](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-2.4.1-macOS-Universal.dmg) · [Mac 安装说明](macos/README.md) · [Linux 2.4.1 下载与说明](linux/README.md)**

[下载与版本](https://github.com/miniongk/PawCursor/releases) · [Gitee 下载](https://gitee.com/miniongk/PawCursor/releases/tag/v2.4.1) · [看控制台](docs/studio-friends.png) · [反馈与许愿](https://github.com/miniongk/PawCursor/issues)

</div>

## 今天谁陪你

<div align="center">

<img src="docs/desktop-tour.gif" width="1240" alt="PawCursor 智能陪伴。拖选文字时三花坐着等，松开鼠标才跟上。向下滚动笔记，光标停在原地，三花走到正文下方的空白处。"/>

<sub>滚动笔记时，蓝色光标停在原地，三花挪到了文字下方。演示开启了「<a href="docs/studio-smart.png">就近找空白</a>」（默认关闭）。</sub>

</div>

在[小伙伴](docs/studio-friends.png)里挑个伴，把鼠标移到左侧预览区就能和它玩。14 个动物分组里有 89 款造型，从猫咪、柴犬到壁虎、青蛙都有。

| 伙伴 | 可以试试 |
| --- | --- |
| **[猫咪与小熊猫](docs/studio-cat.png)** | 左键拍左爪，右键拍右爪，中键双爪一起拍。轻轻摸摸小猫的头，听它打呼噜。 |
| **[仓鼠](docs/studio-hamster.png)** | 从五种仓鼠里挑一只，试试长毛和短毛，看看它捧着零食吃。 |
| **[雪貂与黄鼠狼](docs/studio-ferret.png)** | 看它压低身子钻过去，再直立起来张望。 |
| **[鸟类](docs/studio-bird.png)** | 看小鸭子摇摇摆摆地走，听听鹦鹉、麻雀和乌鸦各自的叫声。 |
| **[赤狐](docs/studio-wear.png)** | 试试红色贝雷帽配绿色围巾，或者给它换个小领结。 |
| **[卜卜](docs/studio-bubu.png)与[五球](docs/studio-five.png)** | 点左键看卜卜落地时露出小牙。选「五球同台」，在预览区左右两侧分别按中键，看看[接力跳](docs/front-row.gif)的方向怎么变。 |
| **[双宠](docs/studio-duo.png)** | 点「追逐」，暹罗猫就跟着橙卜跑。点右键，卜卜比心，小猫歪头。 |

[13 只猫和 1 只小熊猫](docs/coats.png) · [貂类和鸟类图鉴](docs/friends.png) · [小熊猫与凯米尔色缅因动图](docs/new-friends.gif)

## 怎么陪你，由你决定

在「小伙伴」页底部点[当前模式](docs/studio-mode.png)，可以随时切换陪伴方式。

- **经典跟随（2.4.1）**　小伙伴贴着指针跑，掉头时迈步换边。停一会儿，小猫会转过身来坐下。点击时，它会朝指针落点拍爪。
- **智能陪伴**　拖选文字时小猫在旁边等你，单击松开时才拍爪。把光标快速甩远再停住，试试让它追上来飞扑。
- **贴身互动**　小伙伴会跑步追上光标。试试连续滚动滚轮，或绕着小猫画一圈，看它会不会转晕。
- **靠边休息**　让小伙伴待在屏幕一角，偶尔眨眨眼、打个盹。也可以用「自由定位」给它挑个位置。

**[经典跟随的防干扰设置](docs/studio-guard.png)**　在 Windows 的「设置 → 防干扰」或 Mac 的「设置」里，选择经过文字、调整窗口大小时的行为。默认是「暂时隐藏」，也可选「让开」或「继续跟随」。从文字上开始拖选时，小伙伴等到松手才回来。从普通箭头开始拖动时，它可以跟着你经过文字区。你还可以单独关闭指针避让、拖选保护或点击标记。

**让小猫抱毛线球**　在「指针」里打开「显示毛线球」。智能陪伴下，把普通箭头停在空白处，按住左键至少半秒，原地松开。小猫会抱着毛线球玩一会儿，短按仍然拍爪。拖动、选择文字和开启「减少动作」时不会触发。需要系统能识别指针形状，Wayland 和无名的 X11 指针暂不支持此手势。无需开启「就近找空白」。

**智能陪伴的距离**　在[设置](docs/studio-smart.png)里选择「近一点」「适中」或「多留空间」。

**就近找空白**（实验功能，默认关闭）　在智能陪伴模式下开启它，指针停稳时，小伙伴会在附近找空位。Windows、macOS 和 Linux X11 会按需读取指针附近一小块画面的颜色，每秒最多一次。只在本机分析，不存图、不上传。Mac 需要屏幕录制权限。Wayland 和 XWayland 不取色。

## 换花色，试配件

选好伙伴和预设造型，到[花色](docs/studio-pattern.png)分区调色，再去[配件](docs/studio-wear.png)试帽子和围巾。转到侧面和背面看看，喜欢再保存。想去掉轮廓线，在「设置 → 声音与通用」关闭「身体描边」。

想自己动手？看看[如何在本机制作新伙伴](tools/animals/README.md)。

## 下载与上手

**Windows 10/11 x64** · 2.4.1 · 安装版或便携版

1. 下载 [MSI 安装包](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-2.4.1-Windows-x64.msi)，安装后从桌面打开 PawCursor。也可以选[便携 ZIP](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-win-x64.zip)，完整解压到新文件夹，保留 DLL 和 `Content`，双击 `PawCursor.exe`。
2. 按 <kbd>Alt</kbd> + <kbd>P</kbd> 打开或收起控制台。
3. 在「小伙伴」里选一款造型，先在左侧预览。按 <kbd>Enter</kbd> 应用搭配，按 <kbd>Esc</kbd> 保留原来的伙伴。

在桌面上，点击会穿过伙伴，传给下方的窗口。想放心试动作，留在控制台的预览区就好。

**macOS 14 及以上** · 2.4.1 · Apple 芯片与 Intel 通用 · 离线运行

打开 [DMG](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-2.4.1-macOS-Universal.dmg)，将 PawCursor 拖进“应用程序”。按 <kbd>⌥</kbd> + <kbd>P</kbd> 或点菜单栏爪印打开控制台，按住 <kbd>⌥</kbd> 点按可以代替中键。

Mac 版使用临时签名，尚未经过 Apple 公证。首次打开前请看[安装说明和控制台预览](macos/README.md)。

**Linux** · 2.4.1 · x64 和 ARM64 · 离线运行

- x64（`x86_64`）　[DEB](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/pawcursor_2.4.1_amd64.deb) · [tar.gz](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-2.4.1-Linux-x64.tar.gz) · [RPM](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/pawcursor-2.4.1-1.x86_64.rpm)
- ARM64（`aarch64`）　[DEB](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/pawcursor_2.4.1_arm64.deb) · [tar.gz](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-2.4.1-Linux-arm64.tar.gz) · [RPM](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/pawcursor-2.4.1-1.aarch64.rpm)

打开 PawCursor，选好伙伴后点「换到桌面」。再次启动程序即可打开控制台。X11 支持全桌面跟随和点击穿透。Wayland 可用互动小窗，兼容的桌面还能显示透明浮层，跨应用跟随需要桌面支持。[安装与扩展说明](linux/README.md) · [Linux 控制台预览](docs/linux-studio.png)

## 主程序与伙伴更新

如果你还在用 2.3 或更早版本，请先从托盘退出旧版，再手动安装一次 2.4.1。已安装 2.4.0 的用户可以右击托盘爪印，选择「检查主程序更新」。

如果窗口标题写着 **Runtime Lab**，你打开的是「PawCursor 内核预览」。它只检查预览通道。请用上面的 MSI 安装正式版，或打开已安装的「PawCursor」。两套设置分开保存。

- **主程序**　看到新版提示，确认后才下载。校验通过后按系统提示安装。Windows 便携版用户想继续免安装，可以手动下载新版 ZIP。
- **小伙伴**　更新已安装的伙伴包时，不用换整套程序。支持的外观和声音能直接生效，保留你自己选的搭配。新伙伴可通过手动检查发现。

动画和音效仍可离线使用。程序默认每天检查一次主程序和小伙伴更新。系统地区为中国大陆时优先用 Gitee，其他地区优先用 GitHub。Windows 用户可右击托盘爪印手动检查、切换来源或关闭自动检查。

Mac 和 Linux 在「设置」里检查更新。Linux X11 支持识别有名称的文字和精细操作指针。Wayland 的拖选保护取决于桌面扩展能否提供按键状态。

<details>
<summary><b>Windows · 看看控制台，学会固定位置、换回上一位和逗猫</b></summary>

![PawCursor Studio 的双宠预览，左侧试动作，右侧可选追逐和并排休息](docs/studio-duo.png)

- **固定位置**　所有伙伴都能停在四角。想自己选位置，打开控制台，把鼠标移到目标点，先别点击。按 <kbd>F2</kbd> 取点，再按 <kbd>Enter</kbd> 确认。
- **切回上一位**　右击系统托盘图标，选「切回」。打开控制台时，桌面伙伴会暂时收起，互动只发生在左侧预览里。
- **逗猫**　选中一只猫咪或小熊猫后，去「指针」换上小鱼干、毛线球或激光红点。想看洗脸、踩奶、飞扑和三连拍，去「动作」点一下就能预览。
- **暂停或退出**　默认按 <kbd>Alt</kbd> + <kbd>Shift</kbd> + <kbd>P</kbd> 暂停或继续。可在「设置 → 专注与快捷键」修改快捷键或减少动作。右击托盘图标选「退出 PawCursor」可完全退出。

</details>

<details>
<summary><b>Windows · 声音、截图、语言和旧版设置</b></summary>

- **听不到声音？** 点预览区右上角的[音量数字](docs/studio-volume.png)。动物伙伴各有自己的声音，共用一份音量，卜卜、五球和双宠各记一份。先看看当前组的音量，再检查「全部静音」、暂停状态和 Windows 音量合成器。公仔打盹时本来就很安静。
- **开会时**　可以开启「截图 / 录屏时隐藏伙伴」。它只作用于桌面伙伴和轨迹，效果取决于 Windows 版本和录屏工具。分享屏幕前建议先试录。
- **偏好设置**　伙伴、体型和位置要确认才更换。音量、指针和语言即时生效。界面支持简体中文、繁體中文、English、日本語和 한국어。
- **从旧版过来**　先从系统托盘退出正在运行的 PawCursor，再打开新版。正式版沿用 `%LOCALAPPDATA%\PawCursorFusion` 中的偏好设置。此前内核预览版使用的独立设置不会覆盖它。

</details>

## 灵感与致谢

PawCursor 的灵感来自 [Bitan Paul 的 Cat Cursor](https://www.catcursor.space/) 里那只追着光标跑的小猫。我们独立绘制了小猫，编写了动作系统，后来又加入了更多伙伴、指针玩具和双宠追逐。两款产品如今在外观、动作和玩法上已有很大差异。感谢 Bitan 带来最初的灵感，也欢迎大家[购买 Cat Cursor，支持原作者](https://www.catcursor.space/)。

## 代码许可与角色素材

自 v2.3.0 标签后的开发版本起，PawCursor 的程序代码采用 [MIT + NO CLAUDE（MITNC-1.0）](LICENSE)。这是带使用限制的源码可见许可。第 2 条排除 Anthropic 及条款列明的关联方等主体，独立用户的工具使用说明见第 2(c) 条。再分发时请保留完整许可。2.3.0 及更早的版本沿用各自随附的许可。

卜卜和五球的桌面互动是非官方歌迷创作。卜卜、五球、奶蛙的角色形象、图鉴、标识及衍生图像不在这份代码许可内，详见[作品与许可说明](NOTICE.txt)。

<details>
<summary><b>在 Windows 上构建和自测</b></summary>

在完整源码根目录打开 64 位 PowerShell。需要 .NET Framework 4.8、Python 3.12、Rust 1.95 和 Visual Studio C++ 生成工具。

```powershell
.\build.ps1 -Test
```

应用入口为 `bin\PawCursor.exe`。保留同目录的 DLL 和 `Content` 文件夹。测试覆盖动作、界面、声音与更新确认。

</details>

<details>
<summary><b>支持 PawCursor，也给仓鼠咪咪加个餐</b></summary>

喜欢这个小项目，欢迎给仓库点颗 Star。也可以用下面的赞赏码支持开发，给家里的仓鼠咪咪添点零食。谢谢你！

| 微信赞赏 | 支付宝 |
| :---: | :---: |
| <img src="docs/sponsor_wechat.png" alt="微信赞赏码" width="180"/> | <img src="docs/sponsor_alipay.jpg" alt="支付宝赞赏码" width="180"/> |

</details>
