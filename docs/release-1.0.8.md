# 校园网登录工具 1.0.8

本版把 1.0.7 的后台驻留监听改为 **Windows 事件触发的一次性自动检测**：宿舍断电恢复并重新接通电源、插好网线后，由系统计划任务在事件发生、且电源与物理有线网卡同时就绪并稳定 5 秒时启动一次登录并退出，不再常驻后台。

## 更新步骤

1. 退出正在运行的旧版校园网登录程序（任务栏/任务管理器确认无 `CampusLogin.exe`）。
2. 用本目录的 `CampusLogin.exe`、`CampusLogin.exe.config` 覆盖原程序目录中的同名文件；不要删除 `%LOCALAPPDATA%\CampusLogin\config.json`，账号密码会保留。
3. 打开新版确认版本为 `1.0.8.0`，核对“接通电源且网线已连好时自动检测并登录”已勾选，点击“保存设置”。保存时会检查并按需注册（或更新）事件触发计划任务；若创建失败，程序会提示且不启用该功能。
4. 若启用了“开机时临时屏蔽浏览器登录页”且程序路径未变，无需重新授权；移动了目录则重新保存一次。

## 行为

- 不再在后台常驻监听。自动检测由用户级计划任务 `CampusLogin-PowerEthernet-Auto` 触发：`Microsoft-Windows-Kernel-Power` 事件 105（接通/切换电源）和 `Microsoft-Windows-NetworkProfile` 事件 10000（网络连接变化）。
- 每次触发只运行一次短时检测进程（`--power-ethernet-check`），用户登录桌面后以当前用户身份运行，不需要管理员权限。同一时刻只允许一个检测实例；多事件同时到达时由任务计划程序忽略新实例。
- 触发后先确认：`GetSystemPowerStatus` 报告已接通交流电（`ACStatus=1`），且至少一块**物理有线网卡**（排除虚拟、VPN/TAP、Wi-Fi、蓝牙）的报告状态、管理状态均为 Up 且介质已连接。**任一条件不满足立即退出，不发起外网探测、不提交认证。**
- 两个条件同时连续满足 5 秒才发起一次现有登录流程（探测外网 + 认证 + 确认联网）；等待期间每 100 毫秒复核一次，条件一旦掉线立即放弃，不进行探测。
- 成功联网后记录 `Online` 状态（`%LOCALAPPDATA%\CampusLogin\power-ethernet.state`），之后条件持续满足时不再探测；再次触发时若状态仍为 `Online` 直接跳过。
- 账号或密码错误、认证被拒绝时记录停止状态，条件不再次变化前不重试。临时网络失败时程序返回临时失败码，由任务计划程序按 1 分钟间隔最多重试 2 次；其他情况一次检测后即退出。
- 手动点击“保存并登录”不经过该条件门控，立即尝试。关闭软件不会注销校园网，也不会关闭已开启的热点。
- 该功能默认启用（旧配置缺少字段按启用处理）；在界面取消勾选并保存即可关闭并卸载事件触发任务。

## 兼容与未验证项

- 计划任务 XML 显式关闭电池限制（`DisallowStartIfOnBatteries=false`、`StopIfGoingOnBatteries=false`、`RunOnlyIfNetworkAvailable=false`），`ExecutionTimeLimit` 为 5 分钟，`MultipleInstancesPolicy` 为 `IgnoreNew`。
- 复用现有登录流程（`startup=true` 语义），仍按设置执行开机热点延迟与临时屏蔽浏览器登录页的恢复信号；一次性检测进程同样不显示窗口，结果写入 `%LOCALAPPDATA%\CampusLogin\logs\power-ethernet.log`。
- 自动化测试 `power-ethernet` 组 14 项，完整测试 `./build.ps1 -TestGroup all`：115 项 C# 全部通过，另 8 项 PowerShell 热点函数测试通过。
- 未验证：真实宿舍断电/恢复电源和网线插拔下 Windows 计划任务的实际触发；真实校园网认证；新版本尚未替换桌面安装并重启验证。
