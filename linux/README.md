# PawCursor 2.6.2 · Linux

[简体中文](#开始使用) · [English](#linux-quick-start) · [国内下载](https://gitee.com/miniongk/PawCursor/releases/tag/v2.6.2) · [GitHub 下载](https://github.com/miniongk/PawCursor/releases/tag/v2.6.2)

在终端运行 `uname -m`，按结果选一行。下载适合系统的一个包即可。

| `uname -m` | Debian / Ubuntu | Fedora / openSUSE | 便携版 |
| --- | --- | --- | --- |
| x86_64 | [pawcursor_2.6.2_amd64.deb](https://github.com/miniongk/PawCursor/releases/download/v2.6.2/pawcursor_2.6.2_amd64.deb) | [pawcursor-2.6.2-1.x86_64.rpm](https://github.com/miniongk/PawCursor/releases/download/v2.6.2/pawcursor-2.6.2-1.x86_64.rpm) | [PawCursor-2.6.2-Linux-x64.tar.gz](https://github.com/miniongk/PawCursor/releases/download/v2.6.2/PawCursor-2.6.2-Linux-x64.tar.gz) |
| aarch64 | [pawcursor_2.6.2_arm64.deb](https://github.com/miniongk/PawCursor/releases/download/v2.6.2/pawcursor_2.6.2_arm64.deb) | [pawcursor-2.6.2-1.aarch64.rpm](https://github.com/miniongk/PawCursor/releases/download/v2.6.2/pawcursor-2.6.2-1.aarch64.rpm) | [PawCursor-2.6.2-Linux-arm64.tar.gz](https://github.com/miniongk/PawCursor/releases/download/v2.6.2/PawCursor-2.6.2-Linux-arm64.tar.gz) |

## 先试试 Studio

1. 第一次打开，点小黑旁边的卡包。拉开封口，逐张翻看 5 张卡。想留到下次就点「先收好」。
2. 「换伙伴」和「装扮」里选已收集的款式，满意后点右上角「用在桌面」。在「卡册」里打开「卡包图鉴」，可以看完整清单、掉落概率和试穿效果。
3. 顶部倒计时可以点开。每天首次有效陪伴领一包，累计 20、60、120 分钟各一包，每天最多四包。暂停、锁屏或连续 10 分钟无操作后暂停累计。小黑送包时可以选「现在拆」或「先收好」，错过提示也会入册。
4. 在「齿轮 → 随机换伙伴」里选每天一次、每 2 小时或每 4 小时。只从已获得的款式中挑选，也可以只选星标。选择「随机预览」会先试穿，点「用在桌面」才会替换当前伙伴。

伙伴、互动和已有收藏可离线使用。发包按 UTC+8 换日，启动和跨日时通过 GitHub 或 Gitee 的 HTTPS 响应确认日期。无法确认时暂停发包，联网后重试。无需登录，收藏保存在本机。此版卡册界面使用简体中文。

齿轮 → 更多设置里可以调整跟随、指针和登录自启。互动小窗有新卡包时，底部按钮会提示「有新卡包 · 点击查看」。无法读取全局活动的桌面只能按应用能收到的输入计时。

## 经典跟随

选择「伙伴 → 陪伴方式 → 经典跟随」。小猫贴着指针跑，掉头时迈步换边，停一会儿会回头坐下。向上移动时，它给箭头留出空间。想再贴近些，可以在「设置」关闭「始终让指针露在前面」。

- **X11** 借助 XFixes 识别有名称的指针。经过文字、窗口边缘或精细工具时，伙伴和玩具默认短暂淡出，也可选择「让开」或「继续跟随」。从普通箭头开始拖动时可以跟随，拖选文字时等你松手。
- **Wayland 和无名称的指针** 无法按光标形状识别文字。桌面提供按键状态时，拖选保护适用于所有拖动。没有全局坐标时，伙伴留在屏幕一侧。可使用下方的桌面扩展或互动小窗。

[查看桌面伙伴](../docs/linux-studio.png) · [查看经典跟随设置](../docs/linux-studio-en.png)

## 智能陪伴

- 使用桌面浮层时，所有伙伴都可在「伙伴 → 陪伴方式」切换经典跟随、智能陪伴、贴身互动或固定位置。智能陪伴有三档距离。滚动一次，小猫翻一圈。左键松开才拍爪，拖选时它会等你。把指针快速甩远再停住可触发飞扑，绕着小猫的身体转一圈可逗晕它。
- **X11** 在「设置」里提供默认关闭的「就近找空白」。开启后，智能陪伴会在指针停稳时按需读取附近一小块画面的颜色，每秒最多一次。只在本机分析边缘，不保存或上传图像。拖选、暂停、预览或开启「减少动作」时不启动新取样。关闭开关即可恢复按距离跟随。
- **Wayland 和 XWayland** 不取色。有指针坐标时按距离避让，按钮联动范围取决于桌面和扩展。想直接试拍爪、滚动和绕圈，可以在设置里开启互动小窗。

## 开始使用

先用 `uname -m` 查看架构。`x86_64` 选 x64（amd64），`aarch64` 选 arm64。桌面版使用 GTK 3，自带动画引擎和所有素材。解压后无需安装 .NET，日常动画和互动可离线使用。

- **Ubuntu、Debian 系**　用软件安装器打开对应的 `.deb`。也可以进入下载目录执行 `sudo apt install ./pawcursor_2.6.2_amd64.deb`，ARM64 改成 `arm64`。
- **Fedora、openSUSE 系**　用软件安装器打开 `.rpm`，或用 `sudo dnf install ./pawcursor-2.6.2-1.x86_64.rpm`。openSUSE 将 `dnf` 换成 `zypper`，ARM64 将 `x86_64` 换成 `aarch64`。
- **其他发行版**　把 `.tar.gz` 解压到可写目录，保留整个文件夹，进入后运行 `./PawCursor`。需要 glibc 2.35 或更高版本、GTK 3、X11、XCB、Xi、Xext、Xfixes、libjson-c.so.5、libpulse 和支持 PulseAudio 协议的音频服务。下文中的 `pawcursor` 换成 `./PawCursor` 即可。
- **第一次打开**　在 Studio 选择伙伴，点「用在桌面」。再次启动程序就能打开控制台。设置保存在 `~/.config/pawcursor` 或 `$XDG_CONFIG_HOME/pawcursor`。

| 桌面 | 互动方式 |
| --- | --- |
| X11 | 全桌面跟随、鼠标点击和滚轮联动、双宠和指针玩具。透明窗口支持点击穿透。按 Alt + P 可切换控制台，快捷键被占用时重新打开程序。 |
| Wayland + Layer Shell | 有 `libgtk-layer-shell0` 时可显示透明伙伴。没有全局指针来源时，伙伴在屏幕一侧活动。所有伙伴均可选固定位置。 |
| GNOME Wayland + XWayland | 优先用 XWayland 显示。默认只能可靠获取 X11 应用里的鼠标位置，跨应用跟随可选装下方扩展。 |
| 其他 Wayland 桌面 | 缺少桌面定位协议时使用互动小窗。也可以在「设置」主动选小窗，鼠标移进窗口就能玩。 |

### 更新

点右上角齿轮 → 软件更新，分别检查主程序和伙伴包。默认每天检查一次，中国大陆地区优先使用 Gitee，其他地区优先使用 GitHub，可切换来源或关闭自动检查。确认后才会下载。校验通过后用系统安装器安装 DEB 或 RPM。使用便携版时请退出旧版，完整解压新版再启动。伙伴包可以在运行时更新。

### 可选的 Wayland 跟随

在「设置」里点「打开扩展文件夹」可以找到随包提供的文件。扩展由你手动启用，安装包不会自动修改桌面。扩展把指针坐标经本机会话 D-Bus 送给桌面伙伴。GNOME 扩展还发送三个鼠标键的按下状态。程序不读取键盘内容，不需要管理员输入设备权限。暂停、打开控制台或使用小窗时，程序停止接收扩展数据。

在便携包目录或 `/opt/pawcursor` 中执行对应命令。

**GNOME Shell**　需要 XWayland 来定位透明窗口。用 `gnome-shell --version` 查看版本。45 及以上用下方命令，42–44 则把文件名换成 `pawcursor-gnome42.zip`。两份扩展只装一份。安装后注销再登录，启用扩展。

```sh
gnome-extensions install Wayland/pawcursor@miniongk.github.io.zip
# 重新登录后
gnome-extensions enable pawcursor@miniongk.github.io
```

**KDE Plasma 6 / 5.27**　如果提示找不到 `KWin/Script`，请确认桌面安装了 KWin 脚本组件（Ubuntu 上的 `kwin-common`）。Plasma 5.27 请将 `kpackagetool6` 换成 `kpackagetool5`。安装后到「系统设置 → KWin 脚本」启用 PawCursor pointer。它只提供坐标，不能转发全局点击或滚轮。

```sh
kpackagetool6 --type KWin/Script --install Wayland/pawcursor.kwinscript
```

桌面和扩展的版本会影响跟随效果。先让伙伴显示在桌面并移动鼠标，再用 `pawcursor --status` 查看。`bridge=1` 表示程序已收到坐标，`updates` 会随移动增加。原生 Wayland 浮层依赖 `gtk-layer-shell`，GNOME 需要 XWayland。若无法跟随，请在「设置」选择互动小窗。需要移除时，分别使用 `gnome-extensions uninstall pawcursor@miniongk.github.io` 或 `kpackagetool6 --type KWin/Script --remove pawcursor-pointer`。

### 卸载

先在控制台退出或执行 `pawcursor --quit`。Debian 包使用 `sudo apt remove pawcursor`，RPM 包用 `sudo dnf remove pawcursor` 或 `sudo zypper remove pawcursor`。便携包可直接删除解压的文件夹。个人设置和自行安装的扩展会保留。

### 常用命令

```sh
pawcursor --studio      # 打开控制台
pawcursor --desktop     # 直接显示已选伙伴，可添加到桌面的启动应用
pawcursor --previous    # 切回上一个伙伴
pawcursor --toggle      # 暂停或继续
pawcursor --mute        # 静音或恢复
pawcursor --status      # 查看显示模式
pawcursor --quit        # 退出
```

## Linux quick start

Open the gear menu and choose 随机换伙伴 to switch daily or every 2 or 4 active hours. Only unlocked companions are eligible. You can limit the selection to favorites or preview a random choice.

Use the amd64 / x64 download for `x86_64` and arm64 for `aarch64`. Install the matching DEB or RPM or extract the whole portable archive and run `./PawCursor`. The native builds include the .NET runtime, Skia and all media. They need glibc 2.35+, GTK 3, X11, XCB, Xi, Xext, Xfixes, libjson-c.so.5 and the PulseAudio client library. Sound works through a PulseAudio-compatible server. Keep the executable next to its libraries and `resources` and `Content` directories.

Studio and its album currently use Simplified Chinese. Open the pack beside the cat, reveal five cards and select **用在桌面** to apply a companion. Click the gear, then **更多设置** for the native settings and optional login launch. First activity and 20, 60 and 120 minutes of active use earn up to four packs each day. New rewards require an HTTPS date check with GitHub or Gitee (UTC+8 days). Previously collected items work offline.
 Launch the application again to reopen the studio. Bind `pawcursor --studio` to your preferred shortcut on desktops without a tray. `pawcursor --desktop` skips the studio. Settings are stored in `$XDG_CONFIG_HOME/pawcursor` or `~/.config/pawcursor`.

Select **Partners → Mode → Classic** for close following and turns. Under **Settings**, customize pointer clearance, drag protection and click markers. On X11, the companion fades over named text and resize cursors by default. Without cursor shapes, protection applies to drags where the desktop sends button states.

Check for app and companion updates separately in **Settings**. Daily checks are optional and downloads require confirmation. Companion packs can update without restarting.

All companions also support Smart, Playful and fixed placement. Select Smart and adjust the following distance in Settings. On X11, **Prefer clear areas nearby** is off by default. When enabled, it samples a small area around a still pointer at most once per second. Pixel data stays in memory and is discarded after local edge analysis. Wayland, XWayland and the companion window never use this feature.

- **X11** supports desktop-wide motion, clicks, wheel reactions and Alt + P when available.
- **Wayland** uses a transparent overlay on supported [Layer Shell desktops](https://github.com/wmww/gtk-layer-shell) or XWayland on GNOME. Native [Wayland pointer events](https://wayland.freedesktop.org/docs/book/Protocol.html) are surface-local. Without an integration, tracking may be limited to X11 windows or a stationary companion. Select the movable companion window in Settings for local interactions. It opens automatically when native placement is unavailable.
- **Optional integrations** are in `Wayland/` inside the extracted folder or `/opt/pawcursor`. For GNOME Shell with XWayland, install `pawcursor@miniongk.github.io.zip` (45+) or `pawcursor-gnome42.zip` (42–44) with `gnome-extensions install`, log in again and enable `pawcursor@miniongk.github.io`. For Plasma 6 install the KWin package with `kpackagetool6 --type KWin/Script --install Wayland/pawcursor.kwinscript` and enable it in System Settings. On Plasma 5.27 substitute `kpackagetool5`. These integrations send pointer coordinates via the local session bus. GNOME includes three mouse button states. Neither sends keyboard contents or global wheel events. Check for `bridge=1` with `pawcursor --status` while following. They are optional and desktop-version dependent. If the script installer reports a missing `KWin/Script` package type, check the KWin script components (`kwin-common` on Ubuntu).

## Build from source

Build the current branch to include Studio and the companion runtime.

On Ubuntu 22.04 or newer with .NET SDK 10, Rust 1.95 and Python 3, install the native build dependencies and run from the repository root.

```sh
sudo apt install clang g++ pkg-config zlib1g-dev libgtk-3-dev libxss-dev libxi-dev libx11-dev libxcb1-dev libxext-dev \
  libpulse-dev libjson-c-dev libxfixes-dev libgtk-layer-shell-dev libgdk-pixbuf2.0-bin zip rpm
bash linux/build.sh
```

The packages land in `linux/bin/packages`. The Linux workflow runs engine checks and GUI tests inside isolated X11, Sway and Weston sessions. Separate jobs exercise GNOME Shell and Plasma in nested desktops and install the RPM in a Fedora container. See [.github/workflows/linux.yml](../.github/workflows/linux.yml) for the test dependencies and commands.

[Code license](https://github.com/miniongk/PawCursor/blob/main/LICENSE) · [Artwork and attribution](https://github.com/miniongk/PawCursor/blob/main/NOTICE.txt)

## 许可 · License

当前源码采用 [PawCursor 非商业许可](../LICENSE)，保留 NO CLAUDE 条款。旧发行包沿用其随附许可。素材范围见 [NOTICE.txt](../NOTICE.txt)。

Current source is available for noncommercial use under the [PawCursor license](../LICENSE), including the NO CLAUDE exclusion. Older releases retain their bundled terms. See [NOTICE.txt](../NOTICE.txt) for artwork exclusions.
