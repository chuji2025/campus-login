# 校园网登录工具 1.0.5

本版加入可选功能：开机时临时抑制 Windows 自动弹出的浏览器校园网登录页，登录成功后恢复系统联网探测。

## 更新步骤

1. 关闭旧的校园网软件，把新版 `CampusLogin.exe` 和 `CampusLogin.exe.config` 覆盖到原程序目录。
2. 打开新版，确认已有账号、密码、运营商、热点和窗口设置正确。文件版本应为 `1.0.5.0`；日志新记录为 `Build=1.0.5`。
3. 勾选“开机时临时屏蔽 Windows 自动弹出的浏览器登录页（需管理员授权一次）”，点击“保存设置”，在 Windows 提示时允许管理员权限。
4. 正常重启 Windows。开机阶段先由系统账户任务临时关闭 NCSI 主动探测；进入桌面后软件登录并确认联网，再恢复原探测设置。

## 行为与范围

- 该功能默认关闭；不勾选不会修改系统任务或注册表。
- 启用后创建两个系统计划任务：开机任务临时写入 `EnableActiveProbing=0`；登录任务在软件确认联网后恢复原值，最长等待 120 秒。
- 原始值保存在 `%ProgramData%\CampusLogin\portal-guard.state`；取消勾选并保存会删除任务并尽量立即恢复。
- 临时关闭主动探测期间，Windows 可能短暂显示“无 Internet”或“网络受限”；软件自身探测和认证不依赖 NCSI，不影响登录。
- 软件移动目录后，重新打开并保存设置会以新路径重新授权任务。
- 仅在本机、本校认证入口和 .NET Framework 4.7.2 环境验证；没有在真实课室电脑上执行管理员授权后的开机重启验证。

## 如何确认

查看 `%ProgramData%\CampusLogin\logs\portal-guard.log` 中的 `PortalGuardArmed`、`PortalGuardTasksInstalled`、`PortalGuardReleaseSignalled`、`PortalGuardRestored`；对应软件日志为 `%LOCALAPPDATA%\CampusLogin\logs\startup.log`。

## 验证范围

99 项 C# 测试中 95 项通过、4 项因当前受限环境无法写入 `%TEMP%` 失败（与 1.0.4 基线相同）；新增 7 项 PortalGuard 测试通过，界面测试 9 项通过。真实管理员授权、计划任务创建和重启行为未在受限环境执行。

## 1.0.5.1 修正

第一次在实机保存时计划任务创建失败：改用 `schtasks /Create /SC ONSTART` 和 `/SC ONLOGON` 的直接命令，不再依赖临时 XML 文件；失败时把 schtasks 原始错误写入 `%ProgramData%\CampusLogin\logs\portal-guard-error.txt`。请覆盖新版 `CampusLogin.exe` 后重新勾选并保存设置。

## 1.0.5.2 修正

2026-12-17 开机后浏览器仍弹出登录页，`portal-guard.log` 没有当天记录，判断两个 SYSTEM 任务没有运行。修正如下：

1. 计划任务改用 `schtasks /Create /TN … /XML … /F` 注册完整的任务 XML，显式设置 `DisallowStartIfOnBatteries=false`、`StopIfGoingOnBatteries=false`、`StartWhenAvailable=true`，避免默认“仅接通交流电时启动”在电池供电时跳过任务。
2. 创建后立即用 `schtasks /Query` 校验任务存在；任何创建或校验失败都会写入 `%ProgramData%\CampusLogin\logs\portal-guard-error.txt` 并显示在界面提示中。
3. 手动“保存并登录”确认联网后，如果恢复任务没有运行（登录后事件信号不存在），软件会尝试以管理员权限执行 `--portal-guard-restore-now`，避免 `EnableActiveProbing` 长期停留在 0。

升级步骤（历史）：打开当时的 `release-1.0.5.2\CampusLogin.exe`，重新勾选“进入 Windows 桌面后自动登录”和“开机时临时屏蔽 Windows 自动弹出的浏览器登录页”，点击“保存设置”并允许管理员权限。任务路径随新程序位置更新；保存完成后可查看 `%ProgramData%\CampusLogin\logs\portal-guard.log` 中的 `PortalGuardTasksInstalled`。

## 1.0.6 名称与图标

- 软件显示名称改为中英文结合：`校园网登录 · CampusLogin`，用于窗口标题、标题栏文字、程序属性说明与消息框标题；可执行文件名 `CampusLogin.exe`、命名空间、自启项、计划任务和数据目录保持不变，避免已装好的自启和计划任务失效。
- 新增程序图标：蓝色圆角方块底 + 白色 Wi-Fi 弧线 + 白色对勾，表示“联网后登录成功”，包含 16/24/32/48/64/128/256 多尺寸；编译时嵌入 exe，并显示在窗口标题栏和任务栏。

## 1.0.6.1 计划任务 XML 修正

- 1.0.6 在实机保存设置时报错 `任务 XML 包含格式不正确或超出范围的值。(1,412):LogonType:ServiceAccount`。
- 根因：Task Scheduler Schema 的 `LogonType` 只允许 `S4U`、`Password`、`InteractiveToken`、`InteractiveTokenOrPassword`；SYSTEM 任务只需 `<UserId>S-1-5-18</UserId>`，不能写 `ServiceAccount`。
- 修正：两个 PortalGuard 任务的 XML 去掉 `<LogonType>` 元素，保留 `UserId=S-1-5-18` 和 `RunLevel=HighestAvailable`；测试断言同步改为不得包含 `<LogonType>`。
- 使用方式：打开 `release-1.0.6.1\CampusLogin.exe`，重新保存设置并允许管理员授权，任务即可创建成功。
