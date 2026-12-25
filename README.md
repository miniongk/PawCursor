# PawCursor 🐾

把 Bitan Paul 的 [Cat Cursor](https://cat-cursor-xi.vercel.app/#play) 带到 Windows 桌面。小猫跟着鼠标跑，点击时抬起爪子拍在光标上，拖动时抱住毛线球。停下来一会儿，它就坐下打盹。

**[下载 Windows x64 原版动画包](https://github.com/miniongk/PawCursor/releases/latest/download/PawCursor-win-x64.zip)** · [纯 C# 独立版](https://github.com/miniongk/PawCursor/releases/latest/download/PawCursor-independent-win-x64.zip) · [所有版本](https://github.com/miniongk/PawCursor/releases) · [MIT 许可](LICENSE)

![模拟鼠标轨迹下的实际动画，黑猫追赶、拍击、抱毛线球和打盹](docs/actions.gif)

![黑猫、橘猫、额头有灰色爱心的白猫、三花、银虎斑美短和狸花](docs/coats.png)

## 开始使用

支持 Windows 10 / 11 x64，需要 .NET Framework 4.8。先从托盘退出旧版，完整解压下载包，再双击 `PawCursor.exe`。两个版本均可离线运行，无需管理员权限。

- **原版动画包**使用 Cat Cursor 的动画和动作控制器。请保留程序旁的两个 DLL。电脑需要装有 [Microsoft Edge WebView2 运行时](https://developer.microsoft.com/microsoft-edge/webview2/)，程序无需访问原站。
- **独立版**使用 C# 单独绘制，无需 WebView2。动作和外形略有差别。

右键任务栏通知区域的猫头，选择花色、大小和音量。在 **动作预览** 中选择 **依次演示三种拍击**，可以直接看左爪、右爪和双爪的动作。双击托盘图标或再次运行程序即可退出。没有看到图标时请展开任务栏的隐藏图标。

| 操作 | 小猫的反应 |
| --- | --- |
| 移动鼠标 | 慢走或奔跑 |
| 按左键、右键或中键 | 左爪、右爪或双爪抬起后拍下，落爪时播放音效 |
| 按住左键拖动 | 伸手抱毛线球，松手放开 |
| 滚动滚轮 | 翻滚 |
| 按音量键 | 张嘴喵叫 |
| 左右轻晃、快速晃动 | 开心转圈、晕头跌倒 |
| Windows 显示忙碌指针 | 头顶有加载动画 |
| 停下再移动 | 坐下、趴下、入睡、醒来 |

动画在一个不抢焦点、鼠标可穿透的小窗口里播放。系统箭头仍可正常点击。毛线球是拖动时的视觉反馈，不会移动文件。托盘菜单可关闭毛线球。独占全屏、隐藏鼠标或使用自定义光标的应用可能影响显示和忙碌检测。

## 音效与隐私

默认音量为 35%，可以单独静音。程序只响应鼠标、音量键与指针状态，所有画面和声音都在本机处理。它不记录轨迹，不读文件内容，动画不发起网络请求，不修改鼠标方案或开机启动项。

偏好保存在 `%LOCALAPPDATA%\PawCursor\options.txt`。原版动画包也会在同一目录下生成 WebView2 的本地配置目录。

## 本地构建和测试

使用 64 位 Windows PowerShell 或 PowerShell 7，在仓库目录里运行以下命令。编译用的是系统自带的 .NET Framework C# 编译器。

首次构建原版动画包前，从 NuGet 下载 [Microsoft.Web.WebView2 1.0.4402.50](https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4402.50/microsoft.web.webview2.1.0.4402.50.nupkg)，将下载的文件放在仓库的上一级目录。脚本会校验 SHA-256 并缓存到 `obj`，以后可以省略 `-SdkPackage`。

```powershell
.\build.ps1 -Test -SdkPackage ..\microsoft.web.webview2.1.0.4402.50.nupkg
.\bin\PawCursor.exe
```

独立版可以直接编译，输出在单独的目录。

```powershell
.\build.ps1 -Independent -Test
.\bin\independent\PawCursor.exe
```

测试使用模拟输入，在隐藏窗口中渲染 656 帧，检查 16 个动作、6 种花色、三种拍击的落爪时刻、拖动毛线球、延迟喵叫和 11 个音效事件。原版动画包会让 WebView2 模拟断网，任何渲染资源请求都会触发测试失败。测试不向扬声器播放声音。将环境变量 `PAWCURSOR_TEST_FRAMES` 指向已有的空目录即可导出 PNG。

## 代码与署名

- 原作 [Cat Cursor](https://cat-cursor-xi.vercel.app/#play) 由 [Bitan Paul (@bitan_builds)](https://x.com/bitan_builds) 创作。[Animation.js](src/original/Animation.js) 是对网页发布版动画模块的格式化整理，保留了原版的变量名、姿态计算、绘制、动作和跟随逻辑。
- MinionGk 维护 Windows 移植。[Renderer.cs](src/original/Renderer.cs) 在本地 WebView2 中运行内嵌动画。[Bridge.js](src/original/Bridge.js) 接入桌面输入，并增加灰心白猫、三花、美短和狸花。
- [Desktop.cs](src/Desktop.cs) 管理透明窗口、托盘和回放测试。[Effects.cs](src/Effects.cs) 播放经剪辑和音量调整的 OpenAI Sound 音效。[独立版](src/independent) 保留纯 C# 动画实现。
- Cat Cursor 动画模块经原作者授权由 MinionGk 以 [MIT 许可](LICENSE) 发布。Windows 移植与独立版同样使用 MIT 许可。随原版动画包分发的 Microsoft WebView2 组件适用包内的 `WebView2-LICENSE.txt` 和 `WebView2-NOTICE.txt`。
