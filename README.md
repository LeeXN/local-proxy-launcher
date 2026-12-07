# MyProxyer

MyProxyer 是个 Windows 应用代理启动器，适合**想关闭 TUN，又不想额外运行 Proxyer 一类进程代理工具**的人。它把 Clash Verge、Mihomo 等客户端的本地 HTTP 或混合代理端口传给选定的程序。你可以让 AGY 或 Codex 继续走代理，其他应用仍按各自的网络设置连接。

需要一个已经在运行的本地代理客户端，由它提供监听端口和上游连接。MyProxyer 只负责启动应用，无需管理员权限，也无需修改 Windows 系统代理。

## 双击使用

1. 从 [GitHub Releases](https://github.com/LeeXN/my-proxyer/releases/latest) 下载 `MyProxyer.exe`，双击打开。
2. 保持 Clash 运行，关闭 **TUN 模式**和**系统代理**。将 MyProxyer 的 **混合端口**填成 Clash 实际使用的 HTTP 或混合端口。启动器默认使用 `127.0.0.1:7897`。
3. 选择 **AGY CLI**、**Codex CLI**、**Codex / ChatGPT 桌面版**或 **Antigravity IDE**，点 **代理启动**。如果桌面程序在运行，先完全退出（包括托盘里的进程），以免它复用原来的网络环境。CLI 会打开自己的控制台。

使用 **AGY CLI** 时，点 **选项目…**，或把文件夹路径粘贴、拖入 **项目目录**。启动器会显示实际使用的目录，并记住上次的选择。Codex CLI 可在 **工作目录**里选择项目。

## 适用范围

- 点击 **添加程序**可以保存其他 `.exe`。程序需支持 `HTTP_PROXY`、`HTTPS_PROXY` 或 `ALL_PROXY`。使用 Chromium 或 Electron 网络栈的程序也可尝试对应选项，它会传入 `--proxy-server`。
- 应用内部的代理设置、外部登录浏览器和独立后台服务可能走各自的网络路径。可以在 Clash 的连接列表里确认具体请求是否经过代理。
- 已验证 AGY CLI 的额度查询、Codex CLI 的 HTTP 和 WebSocket，以及 Chromium 的显式代理连接。桌面应用预设的完整登录和会话流程尚未验证。

## 源码与诊断

在 Windows 下运行 `build.ps1`，使用系统的 .NET Framework C# 编译器生成 `dist\MyProxyer.exe`。如需在 PowerShell 7.2 或更高版本中诊断 CLI 连接，可以运行：

```powershell
.\Run-WithProxy.ps1 agy usage
.\Run-WithProxy.ps1 codex doctor --network-only --summary
```

诊断脚本支持用 `$env:MY_PROXYER_PORT` 指定端口。两个启动入口都为 Codex CLI 使用 `--no-daemon`，让交互会话继承本次启动的代理配置。
