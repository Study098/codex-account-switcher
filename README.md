# Codex Account Switcher / Codex 账号切换器

A lightweight, single-file, zero-dependency Windows desktop switcher for OpenAI Codex (ChatGPT OAuth accounts), built with C# WinForms (.NET Framework 4.x).

一个轻量、单文件、零第三方依赖的 Windows 桌面端 OpenAI Codex 多账号切换与额度管理工具（基于 C# WinForms 与 .NET Framework 4.x 原生编译）。

<p align="center">
  <img src="docs/preview-dark.png" alt="Codex Account Switcher Preview" width="560" />
</p>

---

## Features / 核心功能

- **Multi-Account Safe Switching / 多账号安全切换**
  - Detects active Codex replies via local SQLite state and waits until in-progress turns finish before switching (cancellable anytime).
  - Gracefully closes Codex via Windows Restart Manager (`rstrtmgr.dll`), swaps credentials atomically, verifies login status, and relaunches Codex.
  - 通过本地 SQLite 检测当前回复状态，等待回复完成后再通过 Windows Restart Manager 优雅关闭并切换重启，支持随时取消。
- **One-Click Add, Reorder, Alias & Delete / 添加、排序、备注与删除**
  - Click **`+ Add` / `+ 添加账号`** to sign in via official `codex.exe login` in an isolated temporary directory — **no need to close your running Codex**.
  - Set custom **aliases / nicknames** (e.g., `Main`, `Work`, `Backup`), **move accounts up/down**, view **Account Details** by clicking any card, and safely delete unused accounts.
  - 支持在隔离临时目录拉起官方登录添加账号（无需关闭当前 Codex）、自定义账号备注名、上下排序、点击卡片查看详细信息以及安全删除非当前账号。
- **Real-Time Quota & Silent Token Refresh / 实时额度检测与静默令牌刷新**
  - Concurrently queries `https://chatgpt.com/backend-api/wham/usage` for **5h** and **7d** remaining quota progress bars and reset countdowns, with automatic background refresh every 5 minutes.
  - Automatically refreshes expired standby `access_token`s via `refresh_token` (`https://auth.openai.com/oauth/token`) and persists updated credentials back into DPAPI storage.
  - 并发展示所有账号的 `5h` 与 `7d` 剩余额度进度条与重置倒计时，支持每 5 分钟后台静默刷新；备用账号令牌过期时自动使用 `refresh_token` 静默续期并回写本地加密库。
- **System Tray & Quick Switch / 系统托盘与右键快切**
  - Minimizes cleanly to the Windows system tray; right-click the tray icon to view each account's live 5h remaining quota and switch with one click.
  - Launching a second instance automatically brings the existing window (even if hidden in tray) to the foreground.
  - 最小化隐藏到系统托盘，右键托盘菜单直接显示各账号 5h 剩余额度并一键切号；重复打开自动唤起已有窗口。
- **Dark / Light / System Theme, Always on Top & Bilingual UI / 深浅主题、置顶与双语**
  - Supports **Auto (Follow Windows)** / **Light** / **Dark** themes (including native Windows 10/11 dark title bar), **Always on Top (Pin)**, and one-click **Chinese / English** switching.
  - 支持跟随 Windows 系统 / 浅色 / 深色主题（含原生深色标题栏）、一键窗口置顶、以及中英文界面即时切换。
- **Import `auth.json` & Encrypted Backup / 导入与加密备份迁移**
  - Import standalone `auth.json` files or export/import password-protected `.codexbak` backups encrypted with **AES-256-CBC + PBKDF2 (100k iterations) + HMAC-SHA256**.
  - 支持手动导入 `auth.json`，以及带密码保护的 AES-256-CBC + HMAC-SHA256 加密备份导出与导入，方便换机或重装迁移。

---

## Security & Privacy / 安全与隐私

- Local credentials are encrypted with **Windows DPAPI (`DataProtectionScope.CurrentUser`)** at `%USERPROFILE%\.codex\account-switch.dpapi`.
- Preferences and aliases are stored locally at `%USERPROFILE%\.codex\account-switch.settings.json`.
- Zero telemetry, zero third-party dependencies. Network calls are only made directly to official OpenAI endpoints (`https://chatgpt.com/backend-api/wham/usage` for quota and `https://auth.openai.com/oauth/token` for token refresh).
- 所有本地账号凭据均使用 Windows DPAPI（当前用户作用域）加密保存，不上传任何第三方服务器。

---

## Build from Source / 从源码编译

Requires only Windows built-in `.NET Framework 4.x` (`csc.exe`, no Visual Studio or NuGet required):

仅需 Windows 自带的 `.NET Framework 4.x`（无需安装 Visual Studio 或外部依赖）：

```cmd
src\build.cmd
```

This compiles `src\Accounts.cs` into `CodexAccounts.exe`.

### CLI Self-Check / 命令行自检

```cmd
CodexAccounts.exe check
```

Verifies multi-account switching, upsert, reordering, DPAPI encryption, AES-256+HMAC backup round-trip, and `CODEX_HOME` configuration without modifying your live Codex login.

### Automated Releases / 自动构建发布

Pushing a version tag (e.g., `git tag v1.0.0 && git push origin v1.0.0`) automatically triggers `.github/workflows/release.yml` on `windows-latest` to compile `CodexAccounts.exe`, generate `CodexAccounts.exe.sha256`, and publish a GitHub Release.

---

## License

[MIT](LICENSE)
