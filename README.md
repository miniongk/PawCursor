# PawCursor 🐾

离线、透明、点击穿透、跟随真实鼠标的 Windows 桌面小猫。采用纯 C# 三维关节投影与软融合实体着色独立绘制，无需 WebView2，单文件解压即用。小猫会跟着鼠标跑，点击时举爪到脸旁划弧拍下，拖动时抱住毛线球，停下来一会儿就坐下打盹。

**[下载 Windows x64 正式版](https://github.com/miniongk/PawCursor/releases/latest/download/PawCursor-win-x64.zip)** · [所有版本](https://github.com/miniongk/PawCursor/releases) · [MIT 许可](LICENSE)

![模拟鼠标轨迹下的实际动画，黑猫追赶、拍击、抱毛线球、打盹与暹罗猫展示](docs/actions.gif)

![黑猫、橘猫、额头有灰色爱心的白猫、三花、银虎斑美短、狸花与暹罗猫](docs/coats.png)

## 亮点特性

- **纯 C# 独立三维绘制**：无需安装 WebView2 或任何第三方运行时，单文件绿色离线运行，多屏高 DPI 自适应。
- **7 种花色**：黑猫、橘猫、白猫 · 灰色爱心、三花、美短 · 银虎斑、狸花，以及全新 **暹罗猫**（奶油机身、深咖面罩/耳尾/脚套与蓝眼）。所有花纹均在 3D 模型表面着色，转身、翻滚、抬腿不透视、不脱离身体。
- **双动画风格自由切换**（托盘菜单 → 动画风格）：
  - **经典复刻**：精准还原 16 种动作节奏、蓄力举爪划弧拍击、支撑脚防滑落点与漫画特效。
  - **灵动增强**（默认）：增加高光大眼、腮红、粉嫩耳廓、`:3` 表情、自然眨眼、耳尖微动、歪头尾尖摆动、抬爪/翻肚角度感应肉垫，并新增 **洗脸** 与 **踩奶** 动作预览。

## 开始使用

支持 Windows 10 / 11 x64，需要系统自带的 .NET Framework 4.8。若正在运行旧版请先从托盘退出，完整解压下载包后双击 `PawCursor.exe` 即可运行，无需管理员权限。

右键任务栏通知区域的猫头，可选择花色、动画风格、大小、音效音量、是否拖动显示毛线球，或在 **动作预览** 中试看各种动作（含 **依次演示三种拍击**、**洗脸**、**踩奶**）。双击托盘图标或再次运行程序即可退出。没有看到图标时请展开任务栏的隐藏图标。

| 操作 | 小猫的反应 |
| --- | --- |
| 移动鼠标 | 慢走或奔跑，支撑脚贴地防滑 |
| 按左键、右键或中键 | 左爪、右爪或双爪举到脸旁蓄力划弧拍下，落爪时播放音效与漫画冲击线 |
| 按住左键拖动 | 伸手抱住毛线球，松手放开 |
| 滚动滚轮 | 团身翻滚 |
| 按音量键 | 张嘴喵叫并弹出 `MEOW!` 气泡 |
| 左右轻晃、快速晃动 | 开心转圈（飘爱心）、晕头跌倒（绕晕星） |
| Windows 显示忙碌指针 | 额头出现旋转加载环 |
| 停下再移动 | 坐下、趴下、入睡（飘 `Zzz`）、醒来 |

动画在无焦点、鼠标穿透的透明置顶层播放，系统指针与点击完全不受遮挡。毛线球仅作拖动视觉反馈，不会操作文件，可在托盘菜单中关闭。独占全屏、隐藏鼠标或自定义光标的应用可能影响显示与忙碌检测。

## 音效与隐私

默认音量为 35%，可随时静音。程序仅响应本机鼠标、滚轮、音量键与指针状态，所有渲染与音效全部在本地完成，不记录轨迹、不读取文件、不发起任何网络请求，也不修改系统鼠标方案或开机启动项。

偏好保存在 `%LOCALAPPDATA%\PawCursor\options-independent.txt`（首次启动若未生成会自动迁移旧版 `options.txt` 设置）。

## 本地构建和测试

在 Windows 64 位 PowerShell 中进入仓库根目录执行以下命令，直接调用系统自带的 .NET Framework 64 位 C# 编译器：

```powershell
.\build.ps1 -Test
.\bin\PawCursor.exe
```

测试使用固定轨迹在隐藏窗口中渲染 680 帧，自动校验 7 种花色、16 种基础动作、左/右/双爪落爪触地时刻、拖动毛线球、延迟喵叫及 11 个音效事件，不向扬声器发声。设置环境变量 `PAWCURSOR_TEST_FRAMES` 指向已有空目录可导出逐帧 PNG，设置 `PAWCURSOR_TEST_STYLE=lively` 可导出灵动模式帧。

## 代码结构与许可

- [Desktop.cs](src/Desktop.cs) 管理分层透明窗口、多屏 DPI、托盘菜单与回放自测；[Effects.cs](src/Effects.cs) 负责本地音效播放。
- [Posture.cs](src/Posture.cs)、[Cat.cs](src/Cat.cs)、[Surface.cs](src/Surface.cs)、[Fur.cs](src/Fur.cs)、[Accents.cs](src/Accents.cs) 实现 3D 关节投影、软融合轮廓、7 种花色与肉垫及漫画特效。
- [Movement.cs](src/Movement.cs)、[Gestures.cs](src/Gestures.cs)、[Pursuit.cs](src/Pursuit.cs)、[Footwork.cs](src/Footwork.cs)、[Kitten.cs](src/Kitten.cs) 与 [Renderer.cs](src/Renderer.cs) 实现跟随转向、支撑脚防滑与完整动作状态机。
- 本项目全部采用独立纯 C# 实现，遵循 [MIT 许可](LICENSE)。
