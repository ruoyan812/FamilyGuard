# T5.1 spike：Windows 守护服务 + 透明罩子 + 开机自启

> 状态：**代码已编译通过，待你在真实 Windows 桌面验证（GO/NO-GO）**。
> 日期：2026-12-22
> 环境：Windows 11 26H1，直接登录主机桌面，管理员账号，单显示器。

## 一、需求变更（相对原 T5.1）

原 T5.1 验收标准是「屏蔽 Esc / Alt+F4 / Alt+Tab 且窗口不可关闭」。
你重新定义后，**取消防绕过按键屏蔽**，改为：

1. 应用上加一层**透明罩子**，写「时间已到」即可，其它不用管；
2. **不能从任务管理器关闭 FamilyGuard 应用**；
3. 后台添加**开机启动**功能。

## 二、技术现实与方案（为什么这么做）

### 2.1 「任务管理器关不掉」的真实含义

普通应用进程在你这个管理员账号下，任务管理器一定能结束（同完整性级别，`TerminateProcess` 拦不住）。
要做到任务管理器点「结束任务」被拒绝，唯一不买签名驱动的办法是：

> **把守护核心做成以 LocalSystem 运行的 Windows Service。**

SYSTEM 完整性级别高于管理员，任务管理器（哪怕以管理员运行）对 SYSTEM 进程点结束会被拒绝访问。
服务设为 `Automatic` → 开机自启。

**边界（必须知晓）**：管理员仍可用 `services.msc` 或 `sc stop FamilyGuardAgent` 停服务；
这是「服务管理」而非「任务管理器」。真正的「绝对关不掉」需要内核驱动 + 代码签名证书，
与已拍板的「自签 CA 零成本」冲突，故不做。

### 2.2 罩子为什么要是独立进程

服务运行在 Session 0（隔离会话），**无法直接显示窗口到用户登录的 Session 1+**。
所以：

- 服务负责：守护、看门狗、跨会话拉起；
- 罩子作为独立进程，由服务用 `WTSQueryUserToken` + `CreateProcessAsUser`
  启动到用户的交互会话里。

罩子进程本身在用户会话、可被任务管理器结束 —— 但看门狗每 2 秒检查一次，
发现被关就重新拉起。**效果上同样关不掉**。

## 三、文件清单

```
src/backend/src/FamilyGuard.Agent.Windows/
├── FamilyGuard.Agent.Windows.csproj   # net10.0-windows + WinForms（独立于 slnx，CI 在 ubuntu 不能纳入）
├── Program.cs                          # 三种模式：服务 / --overlay / --standalone
├── OverlayForm.cs                      # 半透明黑罩 + 「时间已到」大字
├── AgentService.cs                     # LocalSystem 服务 + 2 秒看门狗
├── SessionLauncher.cs                  # 跨会话启动罩子（WTSQueryUserToken + CreateProcessAsUser）
├── NativeMethods.cs                    # Win32 P/Invoke
├── publish.cmd                         # 发布
├── install.cmd                         # 安装服务（需管理员，需你显式运行）
└── uninstall.cmd                       # 卸载服务（需管理员）
```

**未加入 `FamilyGuard.slnx`**：CI 跑在 `ubuntu-latest`，Windows-only 工程进去会挂。
本工程单独 `dotnet build/publish`。

## 四、编译状态

- `dotnet build FamilyGuard.Agent.Windows.csproj -c Release` → **0 警告 / 0 错误**
- `dotnet publish ... -o publish` → 成功，`publish/FamilyGuard.Agent.Windows.exe` 已生成
- standalone 模式实测：进程在 Session 2 正常运行（窗口已显示，本环境无法截图留证）

## 五、验证步骤（需要你在桌面操作）

### 步骤 1：看罩子效果（不需要装服务）

直接双击运行：

```
src\backend\src\FamilyGuard.Agent.Windows\publish\FamilyGuard.Agent.Windows.exe --standalone
```

- 期望：全屏半透明黑罩 + 「时间已到」白字；**双击罩子任意位置可退出**（仅 standalone 模式）。
- 记录：罩子文字位置、透明度是否合适、是否盖满整屏。

### 步骤 2：装服务（管理员 CMD）

右键「以管理员身份运行」：

```
src\backend\src\FamilyGuard.Agent.Windows\publish.cmd
src\backend\src\FamilyGuard.Agent.Windows\install.cmd
```

- 期望：`services.msc` 里出现 `FamilyGuard Agent`，状态「正在运行」，启动类型「自动」，登录身份「本地系统」。
- 罩子应自动出现在桌面。

### 步骤 3：验证「任务管理器关不掉」

1. 任务管理器 → 详细信息 → 找到 `FamilyGuard.Agent.Windows.exe`（有两个：服务进程 + 罩子进程）。
2. 结束**罩子进程** → 期望：**2 秒内自动重新出现**（看门狗）。
3. 结束**服务进程** → 期望：**拒绝访问**（SYSTEM 完整性级别）。
4. 截图留证。

### 步骤 4：验证开机自启

重启电脑，登录后期望：罩子自动出现，无需手动运行任何东西。

### 步骤 5：卸载（验证完或需要恢复时）

管理员 CMD 运行 `uninstall.cmd`。

## 六、看日志

若罩子没出现，看事件查看器 → Windows 日志 → 应用程序 → 来源 `FamilyGuard` / `FamilyGuardAgent`。
常见失败原因都写进了事件日志（`SessionLauncher.TryLaunch` 的 error）。

## 七、GO / NO-GO 判定

- **GO**：步骤 2–4 全部符合期望 → 进入 T5.2（正式工程化：服务 + 托盘 + 登录家长账号），
  并把罩子接入策略引擎（命中锁定时才显示）。
- **NO-GO**：任一不符 → 立即上报，按你的新需求重新评估。
  可能的退路：PPL（受保护进程，需签名）、或改为「关掉也能自恢复」的弱保证并明确告知用户。
