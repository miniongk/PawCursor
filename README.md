<div align="center">

# 🐾 PawCursor

**一只住在你 Windows 桌面上的纯 C# 3D 实时小猫**  
离线单文件 · 零外部依赖 · 透明置顶 · 点击穿透 · 截图录屏自动隐身

**简体中文** · [English](README.en.md)

[![Release](https://img.shields.io/badge/Release-v1.5.0-E87A2E?style=for-the-badge)](https://github.com/miniongk/PawCursor/releases/latest)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6?style=for-the-badge&logo=windows)](https://github.com/miniongk/PawCursor/releases/latest)
[![Runtime](https://img.shields.io/badge/Pure%20C%23-Zero%20Deps-512BD4?style=for-the-badge)](src/)
[![Languages](https://img.shields.io/badge/i18n-5%20Languages-2EA043?style=for-the-badge)](src/Locale.cs)
[![License](https://img.shields.io/badge/License-MIT-6E7681?style=for-the-badge)](LICENSE)

<br/>

**[⬇️ 立即下载 Windows x64 正式版 (v1.5.0)](https://github.com/miniongk/PawCursor/releases/latest/download/PawCursor-win-x64.zip)** &nbsp;·&nbsp; [📦 历史版本](https://github.com/miniongk/PawCursor/releases) &nbsp;·&nbsp; [🐞 反馈建议](https://github.com/miniongk/PawCursor/issues)

<br/>

<img src="docs/actions.gif" alt="PawCursor 实机演示：分级追逐、助跑飞扑、撸猫呼噜、双爪拍击与仰头扑隐形蝴蝶" width="740"/>

</div>

---

## 🎬 真猫姿态与灵动反应

不只是机械跟着鼠标跑——小猫有自己的速度节奏、视线焦点、情绪瞳孔与睡前小习惯：

<table>
  <tr>
    <td align="center" width="33%">
      <img src="docs/demo_pounce.gif" alt="连续步态与助跑飞扑" width="270"/><br/>
      <b>🐾 连续步态 & 助跑飞扑</b><br/>
      <sub>慢走 → 轻快小跑 → 舒展奔跑无级过渡；鼠标拉远时先助跑一段，随机俯身蓄力并抛物线飞扑到光标旁。</sub>
    </td>
    <td align="center" width="33%">
      <img src="docs/demo_pet.gif" alt="坐姿盯光标与撸猫呼噜" width="270"/><br/>
      <b>💗 坐姿活眼神 & 撸猫呼噜</b><br/>
      <sub>坐下后“光转头不挪窝”盯光标、瞳孔随情绪放大；鼠标轻柔抚摸猫头，它会闭眼歪头蹭手、呼噜并飘爱心！</sub>
    </td>
    <td align="center" width="33%">
      <img src="docs/demo_eggs.gif" alt="睡前小动作与隐藏彩蛋" width="270"/><br/>
      <b>✨ 睡前仪式 & 隐藏彩蛋</b><br/>
      <sub>入睡前偶尔随机触发洗脸、踩奶、轻拍光标，以及「直立扑隐形蝴蝶」「翘后脚挠耳朵 + 甩头」等真猫彩蛋。</sub>
    </td>
  </tr>
</table>

---

## 🐱 12 种 3D 无缝毛绒花色

纯 C# 实时 3D 关节投影 + **多项式平滑深度融合（Smooth-Max）**，彻底消除肩部与大腿根折痕，毛纹跨肩臀自然延续，转身、翻滚、抬爪绝不穿模、不脱色：

<div align="center">
  <img src="docs/coats.png" alt="12 种花色：黑猫、橘猫、白猫·灰心、三花、美短·银虎斑、狸花、暹罗猫、奶牛猫、布偶猫、英短蓝猫、金渐层、银渐层" width="900"/>
</div>

---

## 🎛️ PawCursor Studio 独立控制中心

告别粗糙的任务栏右键菜单！随时按全局快捷键 **`Alt + P`**（或 `Alt + 中键`、单击托盘猫头）即可呼出无边框圆角控制面板：

- 左侧内置 **60fps 真实 3D 互动舞台**，切花色、换指针、点预览、视线跟随实时可见
- 右侧四大分区管理 **12 种花色（含随机换猫） / 逗猫鼠标指针（激光红点·小鱼干·毛线球·逗猫羽毛·小老鼠·自定义导入） / 12 项动作预览 / 音量·毛线球·截图隐身·5 国语言**
- 原生自动适配 **Windows 浅色 / 深色主题** 与 **100% ~ 200% 多屏高 DPI**

<div align="center">
  <img src="docs/studio.png" alt="PawCursor Studio 浅色中文与深色英文界面对比" width="900"/>
</div>

---

## ✨ 核心亮点

| 维度 | 特性说明 |
| --- | --- |
| 🎨 **纯 C# 3D 引擎** | 单文件离线运行，无需 WebView2 或额外运行库；无缝毛绒融合 + 零拷贝亚毫秒渲染（0.88ms/帧）+ 3D 零透视毛线球 + 3D 小肉垫 |
| 🎯 **逗猫鼠标指针** | 一键将 Windows 主指针变为 **激光红点（可选动态红光尾迹）/ 小鱼干 / 毛线球 / 逗猫羽毛 / 小老鼠**，支持导入 `.cur/.ico/.png`；猫咪同步触发猎手/馋嘴联动反应，退出自动还原系统指针 |
| 👀 **真猫微表情** | **猎手瞳孔动态缩放**（放松竖椭圆 / 捕猎波霸大圆眼）、不规则自然眨眼与猫语“温柔慢眨眼”、双耳独立轻抖、二阶耳部弹簧 |
| 🏃 **液体猫动力学** | 连续 Walk → Trot → Gallop 步态混合、**“头先转 → 肩带转 → 腰跟上 → 尾甩舵”**波浪掉头、高速骤停前爪微刹、自然浮动停步距 |
| 🙈 **录屏截图自动隐身** | 基于 Windows 原生 `WDA_EXCLUDEFROMCAPTURE`，默认截图、录屏、会议投屏中自动隐身（本机桌面照常显示），Studio 内一键开关 |
| 🌐 **内置 5 国语言** | 原生支持 **简体中文、繁體中文、English、日本語、한국어**，自动匹配系统语言并在面板内即时切换 |

---

## 🎮 互动玩法速查

| 你的操作 | 小猫的真实反应 |
| --- | --- |
| **移到猫头/背上轻柔来回抚摸** | 原地停住、闭眼眯成月牙、歪头蹭手、翘起问号尾发出呼噜并飘暖色爱心 |
| **慢速 / 中速移动鼠标** | 悠闲慢走或轻快小跑，支撑脚贴地防滑，不会动不动乱跑乱跳 |
| **鼠标拉得很远** | 加速助跑进入扑击距离，按自然概率顿一下俯身蓄力 → 抛物线飞扑到光标旁 |
| **极高速直冲安静的小猫** | 触发稀有彩蛋：瞬间小弓背轻跳半步 + 飞机耳 + 炸毛竖尾 + 瞳孔放大 |
| **点击左键 / 右键 / 中键** | 左爪、右爪或双爪举到脸旁蓄力划弧拍下，落爪时播放音效与冲击线 |
| **按住左键拖动** | 压低身子抱住粉色毛线球并交替轻拍，松手放开（可在 Studio 关闭） |
| **滚动鼠标滚轮** | 团成一球优雅前滚翻 |
| **按键盘音量键** | 抬头张嘴喵叫并弹出 `MEOW!` 漫画气泡 |
| **左右轻晃 / 快速狂晃鼠标** | 开心转圈飘爱心 / 转晕跌倒仰肚绕晕星 |
| **停下鼠标片刻** | 保持自然朝向站立 → 端坐（近处晃鼠标会光转头盯着看，偶尔洗脸/踩奶/轻拍/挠耳朵/扑蝴蝶）→ 趴下入睡飘 `Zzz` |
| **睡着后轻碰几像素 / 大幅移动** | 轻碰仅耳尖微动、睁条眼缝偷瞄一眼继续睡；明显移动后大伸懒腰打哈欠醒来 |

---

## 🚀 快速开始

1. 下载最新压缩包 [**`PawCursor-win-x64.zip`**](https://github.com/miniongk/PawCursor/releases/latest/download/PawCursor-win-x64.zip)（支持 Windows 10 / 11 x64，依赖系统自带 .NET Framework 4.8）。
2. 解压后直接双击 **`PawCursor.exe`**，无需安装、无需管理员权限。
3. 随时按 **`Alt + P`**（或 **`Alt + 鼠标中键`**、单击托盘猫头）呼出 **PawCursor Studio** 控制面板：
   - 点击右上角 `×` 或按 `Esc` 仅隐藏面板，小猫继续在桌面陪伴；
   - 点击左下角 **退出 PawCursor**（或双击托盘图标）完全退出程序。

> 💡 动画在无焦点、鼠标穿透的透明置顶层绘制，不影响任何点击与办公操作。独占全屏游戏或隐藏系统光标的应用可能会遮挡小猫。

---

## 🔒 音效与隐私

默认音量为 `35%`，可随时静音。程序仅响应本机鼠标、滚轮、音量键与系统光标状态，所有 3D 渲染与音效均 100% 本地完成——**不记录轨迹、不发起任何网络请求、不写注册表、不添加开机启动项**；开启逗猫指针时仅临时替换内存中的主箭头光标，切回默认、暂停或退出时自动瞬间恢复系统原生指针。

偏好设置仅保存在 `%LOCALAPPDATA%\PawCursor\settings.txt`。

---

## ☕ 请作者喝杯咖啡

如果这只桌面小猫陪你度过了开心的工作与学习时光，欢迎点一颗 **Star ⭐**，也可以请作者喝杯咖啡（或给咪咪买好吃的 ps:咪咪是作者养的仓鼠），感谢支持开源与持续更新！

<div align="center">
  <table>
    <tr>
      <td align="center" width="240">
        <img src="docs/sponsor_wechat.png" alt="微信赞赏码" height="270"/><br/>
        <b>💚 微信支付 · WeChat Pay</b>
      </td>
      <td align="center" width="240">
        <img src="docs/sponsor_alipay.jpg" alt="支付宝赞赏码" height="270"/><br/>
        <b>💙 支付宝 · Alipay</b>
      </td>
    </tr>
  </table>
</div>

---

<details>
<summary><b>🛠️ 本地构建、自动化回归测试与代码架构（点击展开）</b></summary>

### 本地构建与自测

在 64 位 Windows PowerShell 中进入仓库根目录，使用系统自带的 64 位 `.NET Framework` 编译器即可零依赖构建：

```powershell
.\build.ps1 -Test
.\bin\PawCursor.exe
```

自测会在隐藏窗口中按固定轨迹渲染 **680 帧**，静默自动校验：7 种花色、16 种核心状态、左/右/双爪精确触地帧、拖动毛线球、跌倒期间延迟喵叫、11 个本地音效事件，以及全部 5 种语言与 `100% ~ 200%` 物理 DPI 下的 Studio 界面渲染。设置环境变量 `PAWCURSOR_TEST_FRAMES` 指向已有空目录即可导出逐帧 PNG。

### 代码结构

- **窗口、控制中心与本地化**：[Desktop.cs](src/Desktop.cs)、[StudioWindow.cs](src/StudioWindow.cs)、[Locale.cs](src/Locale.cs)、[Effects.cs](src/Effects.cs)
- **纯 C# 3D 表面与毛色渲染**：[Posture.cs](src/Posture.cs)、[Cat.cs](src/Cat.cs)、[Surface.cs](src/Surface.cs)、[Fur.cs](src/Fur.cs)、[Accents.cs](src/Accents.cs)
- **物理追踪、步态与状态机**：[Movement.cs](src/Movement.cs)、[Gestures.cs](src/Gestures.cs)、[Pursuit.cs](src/Pursuit.cs)、[Footwork.cs](src/Footwork.cs)、[Kitten.cs](src/Kitten.cs)、[Renderer.cs](src/Renderer.cs)

本项目采用纯 C# 实现，遵循 [MIT 许可](LICENSE)。

</details>
