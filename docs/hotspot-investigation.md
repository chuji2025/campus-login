# 热点启动问题排查与 1.0.3 更新

## 证据

用户确认：重启后，稍后手动打开软件点击“保存并登录”，热点可以正常开启。

将用户提供的运行日志与本机只读 Windows NCSI/Operational 事件对齐：

| 时间（2026-09-22） | 事件 |
| --- | --- |
| 20:32:36.348 | 程序外网探测成功（ProbeOnline） |
| 20:32:36.350 | 程序开始开启热点（HotspotStarted） |
| 20:32:37.073 | 热点返回失败（HotspotFailed） |
| 20:32:38.299 | Windows NCSI 事件 4042：该接口从本地连接变为 Internet，原因 ActiveHttpProbeSucceeded |

事件的接口 GUID 已在本地与当前唯一的 10.160.* 校园网接口匹配；未将 GUID、IP 或账号写入本记录。开机期间先前的 NCSI 记录显示该接口仍为 Local。当前 SharedAccess、icssvc 和 WlanSvc 正在运行；此当前状态不能反推故障时状态。

这些证据表明程序开热点时，Windows 的联网状态还未更新。这是本次最有证据支持的原因；旧版将具体 Windows 返回状态丢弃，只留下 HotspotFailed，不能声称已取得当时的准确 WinRT 错误码。NCSI 事件中的 HotspotDetected 指其网络探测分类，不等于本软件开启移动热点。

微软文档说明 [GetNetworkConnectivityLevel 的状态可能需要时间更新](https://learn.microsoft.com/en-us/uwp/api/windows.networking.connectivity.connectionprofile.getnetworkconnectivitylevel?view=winrt-26100)，并定义 [NetworkLimitedConnectivity 等热点操作返回值](https://learn.microsoft.com/en-us/uwp/api/windows.networking.networkoperators.tetheringoperationstatus?view=winrt-26100)。

## 改动

- 重新查询并只匹配已验证校园网接口的 Windows 连接配置，达到 InternetAccess 后才调用热点启动；不采用 VPN 或其他接口的联网状态。
- 接口配置尚未出现、None/LocalAccess/ConstrainedInternetAccess、NetworkLimitedConnectivity、OperationInProgress/InTransition 时才重试。每次间隔 2 秒，最多 10 次等待，另设约 30 秒的重试窗口；单次辅助进程仍有 15 秒上限，关闭软件立即取消。
- Wi-Fi 被关闭、系统策略、硬件限制及未知异常不重试。保留固定状态名及数字 HRESULT，过滤任意文本，不记录账号、密码、热点名称或网卡标识。
- 保留登录成功后后台退出的行为。热点已开启时不主动关闭或重启它；不修改服务、网卡驱动、系统策略及热点名称密码。

## 更新与确认

关闭旧软件，解压 1.0.3 并将包内“校园网登录工具”文件夹中的文件覆盖到原程序目录。原位置不变时无需重新设置自启，账号配置保留。确认“联网后开启移动热点”已勾选，下次正常重启后检查手机能否找到并使用热点。

若仍失败，运行“收集启动日志.cmd”并提供新报告。新版会出现 HotspotReason 和可用时的 HResult，可区分网络就绪、Wi-Fi、策略和系统错误。

## 验证范围

70 项 C# 测试和 6 项 PowerShell 函数测试通过。新增回归在修改前失败，修改后通过：Windows 状态稍后就绪、网络受限等待耗尽、等待中取消、Wi-Fi/策略错误不重试、错误码保留与敏感文本过滤，以及其他网卡已联网时仍等待指定校园网接口。

测试仅调用纯函数和测试替身，未切换实际热点或重启电脑。真实 DPAPI 平台测试依然在构建账户中单独排除。本版是否解决实际开机热点失败，还需一次正常用户重启验证。
