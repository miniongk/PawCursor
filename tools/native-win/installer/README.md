# Windows Rust 预览版打包

默认只生成便携 ZIP 和 SHA-256 校验文件。提供本机 WiX 3.14.1 目录后才生成预览 MSI。两个包来自同一份白名单，只包含 14 个文件。脚本不会运行安装包或应用，也不发布或修改正式更新清单。

先在同一目录构建 PawStudio、场景和两个运行库，再编译 Rust 主程序。主程序必须在构建时绑定该份 PawStudio 和场景 DLL 的 SHA-256。生成安装包期间请勿重新编译输入目录。

在 Windows 的 PowerShell 7 中，从仓库根目录执行下列命令。每次使用新的输出目录，脚本拒绝覆盖已有产物。

~~~powershell
$runtime = (Resolve-Path '..\windows').Path
$out = Join-Path (Split-Path $runtime) ('preview-' + [Guid]::NewGuid().ToString('N'))
& .\tools\native-win\installer\build.ps1 -Runtime $runtime -OutDir $out
~~~

要同时生成 MSI 和 ZIP，传入 WiX 二进制目录。该目录需同时提供 WiX UI 扩展和 DTF 程序集。

~~~powershell
$wix = 'C:\Tools\wix3141'
$out = Join-Path (Split-Path $runtime) ('preview-' + [Guid]::NewGuid().ToString('N'))
& .\tools\native-win\installer\build.ps1 -Runtime $runtime -OutDir $out -Wix $wix
$zip = (Get-ChildItem -LiteralPath $out -Filter '*.zip' -File).FullName
$msi = (Get-ChildItem -LiteralPath $out -Filter '*.msi' -File).FullName
& .\tools\native-win\installer\check.ps1 -Runtime $runtime -Zip $zip -Msi $msi -Wix $wix
~~~

只读核对脚本使用 WiX DTF 以只读模式打开 MSI 数据库，在内存中逐文件比对内嵌 CAB、ZIP 和输入目录的 SHA-256。另查安装表中的独立产品族、目录选择、快捷方式、注册组件与卸载范围。它不会打开安装会话，也不会测试实际安装或卸载。仅交付输出目录里的 ZIP、可选 MSI 及校验文件。保留的 obj-preview-* 目录是构建中间文件。

## 安装与更新边界

- MSI 按当前用户安装。选中的上级目录下固定创建 PawCursorRustPreview 子目录，默认上级目录为 LocalAppData。显式选择优先于上次记录的位置。请勿让便携版和安装版共用这个子目录。
- 预览版使用独立的升级标识、三个组件标识、桌面及开始菜单快捷方式，以及 HKCU 下的 Software\miniongk\PawCursorRustPreview\Setup。安装向导只读取正式版已登记的路径，用于阻止误装到正式版目录。同一版本号可在预览产品族内更新。
- 卸载仅删除预览安装器拥有的文件、快捷方式、登记项和空的专用目录。安装器不创建或修改开机启动项。预览程序与正式版共用本机用户设置、卡册及启动项管理界面，请先退出其他版本再运行。
- 自动更新沿用公开的 stable/win-x64-msi 协议。更高版本的正式 MSI 需要用户确认并运行安装向导，不能替换便携 ZIP 或这个独立产品族。伙伴包仍通过原有的签名清单独立更新。预览压缩包和预览 MSI 不可用作正式更新清单附件。
- 这是本地预览构建流程。交付文件名含 RustPreview，许可沿用仓库的 PawCursor Noncommercial + NO CLAUDE License 1.0。随包保留 LICENSE、NOTICE.txt、Rust-THIRD-PARTY.txt 和 QuickStart.txt。
- 预览版沿用当前账号已保存的 AI 说话设置。关闭或忘记连接时会优先停止自动请求。若设置未能保存，旧版本可能仍读到旧授权，请在切回前确认存储可写并完成保存。
