# Agent 平台骨架说明（T5 / T6）

`FamilyGuard.Agent.Core` 包含两平台共享且可验证的核心逻辑：

- `LocalUnlockService`：断网本地密码校验（Argon2id）
- `ExemptionRules`：系统设置/终端/自定义应用豁免
- `PolicyEnforcer`：时段 + 每日配额判定
- `CommandVerifier`：家长指令验签、防重放、时戳偏差

平台相关的 **不可在此环境构建/验证** 的部分，按以下清单在对应平台工程实现（Windows 用 C#/.NET 10，Linux 用 .NET 10 自包含单文件）：

## Windows Agent（T5）

| 组件 | 实现要点 | 状态 |
|---|---|---|
| Windows Service | `BackgroundService` / `Worker Service` 模板，开机自启、崩溃自重启 | 待平台实现 |
| 托盘 | `System.Windows.Forms.NotifyIcon` 或 WPF `TaskbarIcon` | 待平台实现 |
| 全屏置顶弹窗 | 无关闭按钮；屏蔽 Esc/Alt+F4/Alt+Tab（LowLevelKeyboardHook + WS_EX_TOOLWINDOW） | 待平台实现（T5.1 spike） |
| 应用监控 | Win32 `SetWinEventHook` / WMI 进程创建事件 → `ExemptionRules.FilterTriggering` | 核心逻辑已就绪 |
| 本地密钥 | DPAPI `ProtectedData` 封装 `ILocalKeyStore` | 接口已定义 |
| Windows Hello | `KeyCredentialManager` + TPM 私钥，挑战签名断言 → `CommandVerifier` 同款验签 | 待平台实现（T5.6 spike） |
| 策略缓存 | 接收 `command.policy_update` → 验签 → 落本地 → `PolicyEnforcer` | 核心逻辑已就绪 |

## Linux Agent（T6）

| 组件 | 实现要点 | 状态 |
|---|---|---|
| systemd 服务 | `.service` 单元，自包含单文件二进制 | 待平台实现 |
| 全屏弹窗 | X11：`xdotool`/EWMH 全屏 +  grabs；Wayland：需合成器协议（V2 深度支持） | 待平台实现（V1 支持 X11 会话） |
| 应用监控 | `/proc` 轮询 / D-Bus → `ExemptionRules` | 核心逻辑已就绪 |
| 本地密钥 | libsecret (Secret Service) 封装 `ILocalKeyStore` | 接口已定义 |
| 打包 | deb/rpm 脚本见 `src/backend/deploy/packaging/` | 脚本已生成 |
| 生物识别 | V2（fprintd/howdy） | 未在 V1 |

> 平台 GUI/服务代码必须在真实 Windows / Linux 桌面环境构建与验证，本工作区（无 GUI/SDK）只交付可移植核心库与接口契约。
