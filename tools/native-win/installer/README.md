# Windows x64 正式版打包

使用 Windows 上的 64 位 PowerShell 7.2 或更高版本。先用 `tools/native-win/build.ps1` 生成独立运行目录。打包期间保持目录不变，Rust 主程序在编译时已经绑定同一份 `PawStudio.exe` 和 `paw_scene.dll` 的 SHA-256。

## 生成安装包和便携包

从仓库根目录执行。将 `$runtime` 和 `$wix` 指向本地运行目录和 WiX 3.14.1 二进制目录，后者需含 WixUIExtension 和 DTF 程序集。每次使用新的输出目录，脚本拒绝覆盖同名产物。

~~~powershell
$runtime = (Resolve-Path '..\win\ready').Path
$wix = 'C:\Tools\wix3141'
$out = Join-Path (Split-Path $runtime) ('packages-' + [Guid]::NewGuid().ToString('N'))
& .\tools\native-win\installer\build.ps1 -Runtime $runtime -OutDir $out -Wix $wix

$zip = Join-Path $out 'PawCursor-win-x64.zip'
$msi = Join-Path $out 'PawCursor-2.7.0-Windows-x64.msi'
& .\tools\native-win\installer\check.ps1 -Runtime $runtime -Zip $zip -Msi $msi -Wix $wix
~~~

- `PawCursor-2.7.0-Windows-x64.msi` 用于安装和升级。Studio 沿用 `stable` 频道的 `win-x64-msi` 更新项，用户确认后运行安装向导。
- `PawCursor-win-x64.zip` 保留 `PawCursor/` 顶层目录，完整解压后运行 `PawCursor.exe`。请将便携包与安装版分开放置。
- `PawCursor-2.7.0-Windows-x64.sha256` 与 `SHA256SUMS-Windows.txt` 内容相同，按 MSI、ZIP 的顺序记录小写 SHA-256、两个空格及文件名，使用 LF 换行且无 BOM。
- `obj-setup-*` 仅存放打包中间文件。省略 `-Wix` 可单独构建 ZIP 和对应校验记录，复核时只传 `-Runtime` 和 `-Zip`。构建脚本不发布附件或更改更新清单。

## 验证 2.6.3 升级兼容性

将原版 `PawCursor-2.6.3-Windows-x64.msi` 和 `PawCursor-win-x64.zip` 放在同一个独立目录。下面的示例读取旧包、比对安装表，并单独模拟目录选择。

~~~powershell
$previous = (Resolve-Path '..\packages-2.6.3').Path
& .\tools\native-win\installer\check.ps1 -Runtime $runtime -Zip $zip -Msi $msi -Wix $wix -PreviousPackages $previous
& .\tools\runtime\checks-updates\InstallDir.ps1 -Msi $msi
~~~

`check.ps1` 只读打开 MSI 数据库，在内存中按 SHA-256 核对内嵌 CAB、ZIP 和运行目录的 14 个文件。2.6.3 的 12 个相对路径和 MSI 文件标识全部保留，另加 `PawStudio.exe` 和 `paw_scene.dll`。脚本还检查两个程序的版本、更新协议和单实例标识。`InstallDir.ps1` 使用隔离的安装会话模拟默认目录、旧目录、显式路径和向导改选。两项检查都不会安装程序或启动桌宠。

## 安装行为

- MSI 按当前用户安装，默认目录为 `%LOCALAPPDATA%\PawCursorApp`。升级优先采用向导选择或命令行 `APPDIR` 指定的位置，未指定时沿用 `HKCU\Software\miniongk\PawCursor\Setup` 的 `InstallDir`。向导会阻止覆盖另一发行版已登记的安装目录。
- 沿用 2.6.3 的升级标识、三个组件及快捷方式。支持同版本重装，阻止降级。桌面和开始菜单中的 PawCursor 快捷方式均运行 `PawCursor.exe --studio`。升级前请从托盘退出正在运行的程序，同一会话只运行一个桌面实例。
- 卸载只移除安装器管理的程序文件、快捷方式、登记项和空目录。启动项由 Studio 管理。伙伴、卡册、设置及更新偏好保存在 `%LOCALAPPDATA%\PawCursorFusion`，由升级后的程序继续使用。
