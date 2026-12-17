# 版本总索引

本仓库收录了校园网登录工具从早期脚本到 1.0.6.1 的全部版本。各版本文件分布在不同目录，下表统一列出位置、日期和状态。

| 版本 | 日期 | 发行文件 | 说明 | 状态 |
| --- | --- | --- | --- | --- |
| 1.0 | 2026-09 | `legacy/releases/v1.0.zip`（内部 EXE 版本为 0.0.0.0，无更新说明） | 早期发行包 | 历史 |
| 1.0.1 | 2026-09-22 | `legacy/releases/v1.0/`、`legacy/releases/v1.0-diagnostic.zip` | 诊断版；同目录的 `启动诊断结果.txt` 为 1.0.1 实机诊断 | 历史 |
| 1.0.2 | — | 无归档文件，仅 `docs/release-1.0.2.md` | 修正开机成功后不退出窗口 | 历史（文档） |
| 1.0.4 | 2026-10-15 | `legacy/releases/v1.0.4/`、`legacy/releases/v1.0.4.zip` | 开机延迟热点、窗口模式 | 历史 |
| 1.0.5 | — | 无独立归档，源码与 `docs/release-1.0.5.md` | 开机屏蔽浏览器登录页 | 已并入 1.0.5.1 源码 |
| 1.0.5.1 | 2026-12-16 | `release-1.0.5.1/CampusLogin.exe`、`release-1.0.5.1/CampusLogin.exe.config` | 修正计划任务创建方式（schtasks） | 历史 |
| 1.0.5.2 | 2026-12-17 | `release-1.0.5.2/CampusLogin.exe`、`release-1.0.5.2/CampusLogin.exe.config` | 计划任务改用 XML 注册，取消电池限制并校验任务创建 | 历史 |
| 1.0.6 | 2026-12-17 | `release-1.0.6/CampusLogin.exe`、`release-1.0.6/CampusLogin.exe.config` | 中英文名称“校园网登录 · CampusLogin”，新增 Wi-Fi 对勾图标 | 历史 |
| 1.0.6.1 | 2026-12-17 | `release-1.0.6.1/CampusLogin.exe`、`release-1.0.6.1/CampusLogin.exe.config` | 修正计划任务 XML 中非法的 `LogonType=ServiceAccount`，恢复计划任务创建 | 当前最新 |

## 目录一览

| 目录 | 内容 |
| --- | --- |
| `src/`、`tests/`、`build.ps1` | 当前 1.0.6.1 源码与测试 |
| `release-1.0.6.1/` | 1.0.6.1 发行程序（当前版本） |
| `release-1.0.6/` | 1.0.6 发行程序（历史） |
| `release-1.0.5.2/` | 1.0.5.2 发行程序（历史） |
| `release-1.0.5.1/` | 1.0.5.1 发行程序（历史） |
| `legacy/` | 1.0、1.0.1、1.0.4 旧版发行包与诊断记录（桌面独立 .bat 脚本不收录） |
| `docs/` | 各版本发布说明、设计文档、验证记录 |
| `tools/` | 日志收集辅助脚本 |

## 重复与注意

- `legacy/releases/v1.0/` 与 `legacy/releases/v1.0.4/` 的散文件与其各自 zip 内容一致，仅为解压态留存。
- `legacy/releases/v1.0/启动诊断结果.txt` 与 `legacy/releases/v1.0-diagnostic.zip` 内的诊断文件、`legacy/diagnostics/启动诊断结果-1.0.1.txt` 三者中后两者一致；文件夹版为另一次实机采集。
- 桌面上的登录/注销/热点等独立 .bat 脚本不是本软件的一部分，不收录在本仓库。
