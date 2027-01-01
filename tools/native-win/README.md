# PawCursor Windows x64 原生版

从 2.7.0 起，Windows 安装版与便携版共用同一套 Rust 常驻程序。运行时请保留程序目录的全部文件。

## 结构

| 文件 | 生命周期和职责 |
| --- | --- |
| `PawCursor.exe` | Rust 常驻程序。拥有 Win32 窗口、托盘、输入、节拍、多显示器、快捷键、防遮挡、音频输出、后台奖励和服务调度 |
| `paw_scene.dll` | 同进程原生场景。把原有 C# 动画、模型、装扮、表情和特效用 .NET NativeAOT 编成本机代码，保留原来的动画实现和资源格式 |
| `paw_raster.dll`、`paw_packs.dll` | Rust 绘制内核与伙伴包数据解析。使用可选的向量指令，保留标量实现。伙伴库仍验证签名、修订号和模型归属 |
| `PawStudio.exe` | 按需启动的原版 WinForms Studio。菜单、设置、卡包、更新和 AI 各有相应入口，任务完成后进程退出 |
| `Content` | 角色、音效、贴图和图鉴资源，按用途读取 |

Rust 主程序固定同次构建的 Studio 和场景库摘要。场景中的编译期索引继续绑定 Rust 资源库。修改上述任意二进制文件后，应重建整个应用目录。单个签名伙伴包仍可独立更新。

### 内存和帧率

- 场景直接绘入 Rust 管理的顶向下 BGRA 位图。主线程在下一帧开始之前提交图层，避免多复制一份像素。图形包装对象销毁后再归还位图。
- 保持原来的动作时间轴、采样精度、透明边缘、描边与光效。绘制平面按有效区域提交，单角色按实际大小分配，五球保留随队形变化的空间。精确调色板装不下时使用原样颜色。
- 运动中按显示器刷新率和用户设置调度，错过帧时跳过已过期的期限。画面被完全挡住时停止不必要的绘制，持续隐藏后释放画布。静止时仍在播放呼吸、眨眼等动画。
- 音频按需打开。智能避让只向场景传递 40 × 28 的边缘强度，临时采样位图用完后清零。
- NativeAOT 的第 0 代分配预算为 1 MiB，用于控制连续切换时的短命对象。程序总内存还包括窗口、画布和其他对象。测试期间不主动强制回收或清空进程工作集。

### 保存和服务

正常启动与现有 Windows 稳定版使用同一份 `%LOCALAPPDATA%\PawCursorFusion` 收藏和设置。先从托盘退出另一个版本。正式安装包识别上一版的自选安装路径，独立的 Rust 预览目录请单独管理。不要从单个开发中间文件启动。

主进程与 Studio 交接时只有一方写入奖励账本。每日日期使用项目站点的 HTTPS 响应时间并换算至 UTC+8，陪伴时长使用单调计时。暂停、休眠和长时间空闲不折算为奖励。未能校时时保留原账本，等待重新校时。每日首包和 20、60、120 分钟档位沿用原规则。

自动检查读取已存偏好。用户确认后才进入下载和安装。主程序更新提供正式版 MSI，便携版用户也可手动下载 ZIP 并解压到新文件夹。AI 说话沿用原开关和本机加密存储，Rust 调度器不读取密钥。关闭时的会话事件和磁盘标记都可以阻止自动调用。真实 API 可能收费，验收使用离线替身。

更多细节见 [桌面窗口](../../runtime/windows/src/platform/USAGE.md)、[场景接口](../../runtime/scene/paw_scene.h)、[Studio 协议](studio/PROTOCOL.md)和[安装说明](installer/README.md)。

## 从完整仓库构建

在 64 位 PowerShell 7.2 或更高版本中执行。使用带 C++ 桌面工具的 MSVC、Windows SDK、.NET Framework 4.8、.NET 10 SDK 和 NativeAOT 工具链、Python 3.12、Git 与 Rust x86_64-pc-windows-msvc。编译器和各工具的版本应与项目依赖兼容。测试还需要 Rust Clippy、tar 和本地 Git 历史中的 `1448eba`。安装包另需要 WiX 3.14.1。

```powershell
$base = Join-Path $env:TEMP ('paw-' + [guid]::NewGuid().ToString('N').Substring(0,8))
$app = Join-Path $base 'app'
$obj = Join-Path $base 'obj'
& ./tools/native-win/build.ps1 -Output $app -Work $obj
```

已缓存 NuGet 和 Cargo 依赖时可以加 `-Offline`。每次选择全新的输出目录，尽量保持中间目录路径简短。脚本会重用原资源生成器，再单独构建界面、场景库和 Rust 主程序。构建不会启动桌宠或修改个人设置。

## 验收

```powershell
& ./tools/native-win/tests/check.ps1 -Runtime $app -Standard "$obj/standard" -Work $base
& ./tools/native-win/tests/check.ps1 -Runtime $app -Standard "$obj/standard" -Work $base -Full
```

- 快速验收会在新的测试目录复制程序，执行 Rust 测试、全部角色绘制、Studio 打开和退出、暂停同步、账本往返、更新和 AI 关闭保护。界面使用独立的 Windows 桌面，不切换用户正在操作的桌面。
- 完整验收还会循环开关 Studio 60 次，对照旧界面与动画像素、声音样本、图层位置、外部伙伴热更、被锁文件、长时间切换、旧版和新版的同轨迹数据。完整对照的参考程序由本地历史构建。声音样本对照使用额外导出测试接口的单独场景库，该接口不进入交付包。
- 可额外传入 `-SilentEndpoint` 在当前默认输出设备提交全零样本，检查 24 kHz 和 22.05 kHz 路径。不改变音量和静音设置。其余测试不需要真实声音设备。
- 实测结果写入新建的 `check-*` 子目录。保留 `runtime.csv`、`fixtures.log`、`session.log`、`visual-*/comparison.csv`、`scene-*`、`soak-*/run.csv` 和 `ab-*/median.csv`。建议在低后台负载下单独运行性能测量。

对照采用相同轨迹、动作和真实分层窗口提交。参见 [旧版对照方法](../../runtime/scene/tests/compare.md)和[换装、停用与恢复](../../runtime/scene/tests/soak.md)。分别报告桌面常驻专用工作集、含共享页的总工作集、提交量和打开 Studio 时的多进程峰值。不要把某一项或某一台设备上的数据当成所有场景的保证。

## 本地打包

```powershell
$shipping = Join-Path $base 'packages'
& ./tools/native-win/installer/build.ps1 -Runtime $app -OutDir $shipping -Wix 'C:\Tools\wix3141'
```

省略 `-Wix` 可只生成 ZIP 和校验文件。按[安装包校验说明](installer/README.md)检查 ZIP、MSI 内嵌文件及安装表。校验不执行实际安装或卸载。所有发行包都遵循仓库的 [LICENSE](../../LICENSE)。
