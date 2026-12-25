# PawCursor 🐾

一只追着鼠标跑的 Windows 小猫。鼠标拐弯时，它先转头，再迈步跟上。点一下，它会伸爪。拖动时，它会抱住毛线球。把鼠标放下，它就坐下来，打个盹。

**[下载 Windows x64 版](https://github.com/miniongk/PawCursor/releases/latest/download/PawCursor-win-x64.zip)** · [所有版本](https://github.com/miniongk/PawCursor/releases) · [MIT 许可](LICENSE)

![模拟鼠标轨迹下的实际动画，黑猫追赶、伸爪、抱毛线球和打盹](docs/actions.gif)

![黑猫、橘猫、额头有灰色爱心的白猫、三花、银虎斑美短和狸花](docs/coats.png)

## 开始使用

解压后双击 `PawCursor.exe`。应用离线运行，无需安装或管理员权限。支持 Windows 10 / 11 x64，需要系统的 .NET Framework 4.8。

右键任务栏通知区域的猫头，选择花色、大小和音量。点 **动作预览** 可以逐个试看。双击托盘图标或再次运行程序即可退出。没有看到图标时请展开任务栏的隐藏图标。

| 操作 | 小猫的反应 |
| --- | --- |
| 移动鼠标 | 慢走或奔跑 |
| 按左键、右键或中键 | 伸左爪、右爪或双爪 |
| 按住左键拖动 | 伸手抱毛线球，松手放开 |
| 滚动滚轮 | 翻滚 |
| 按音量键 | 张嘴喵叫 |
| 左右轻晃、快速晃动 | 开心转圈、晕头跌倒 |
| Windows 显示忙碌指针 | 头顶有加载动画 |
| 停下再移动 | 坐下、趴下、入睡、醒来 |

动画在一个不抢焦点、鼠标可穿透的小窗口里播放。系统箭头仍可正常点击。毛线球是拖动时的视觉反馈，不会移动文件。托盘菜单可关闭毛线球。独占全屏、隐藏鼠标或使用自定义光标的应用可能影响显示和忙碌检测。

## 音效与隐私

默认音量为 35%，可以单独静音。程序只响应鼠标、音量键与指针状态，所有画面和声音都在本机处理。它不记录轨迹，不读文件内容，不连接服务器，不修改鼠标方案或开机启动项。

偏好保存在 `%LOCALAPPDATA%\PawCursor\options.txt`。退出后删除程序及该配置文件即可移除。

## 本地构建和测试

在 64 位 Windows PowerShell 或 PowerShell 7 里进入项目目录。使用 Windows 自带的 .NET Framework C# 编译器，无需 NuGet。

```powershell
.\build.ps1 -Test
.\bin\PawCursor.exe
```

测试使用模拟输入，无需移动真实鼠标。它在透明窗口中渲染 656 帧，检查 16 个动作、6 种花色、毛线球、延迟喵叫和 11 个音效事件。测试会加载 WAV 并检查音量切换，不向扬声器播放。设置环境变量 `PAWCURSOR_TEST_FRAMES` 为已有的空目录可以输出测试帧。

- [Desktop.cs](src/Desktop.cs) 管理透明窗口、托盘菜单、输入和回放测试。
- [Renderer.cs](src/Renderer.cs) 根据鼠标的速度和方向控制步幅、转头、转身和动作切换。
- [Cat.cs](src/Cat.cs) 计算头、躯干、四肢和尾巴的三维姿态，在各部位的局部坐标中绘制花纹。
- [Surface.cs](src/Surface.cs) 计算每个采样点上离镜头最近的表面，处理遮挡、轮廓和抗锯齿。
- [Accents.cs](src/Accents.cs) 绘制阴影、喵叫气泡和动作提示。
- [Effects.cs](src/Effects.cs) 播放嵌入程序的 PCM WAV 音效。

## 来源

交互灵感来自 Bitan Paul 的 [Cat cursor](https://cat-cursor-xi.vercel.app/#play)。这是独立实现的桌面程序，仓库不包含原站脚本、贴图或录音。猫咪和图标通过 C# 绘制。音效由 OpenAI Sound 生成，经过剪辑与音量调整。项目使用 [MIT 许可](LICENSE)。
