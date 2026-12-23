# T5.1 spike：Windows 守护服务 + 透明罩子 + 开机自启

> 状态：**代码已按实测反馈修复，待你在真实 Windows 桌面复验（GO/NO-GO）**。
> 日期：2026-12-22
> 环境：Windows 11 26H1，直接登录主机桌面，管理员账号，单显示器。

## 一、需求变更（相对原 T5.1）

原 T5.1 验收标准是「屏蔽 Esc / Alt+F4 / Alt+Tab 且窗口不可关闭」。
你重新定义后，**取消防绕过按键屏蔽**，改为：

1. 应用上加一层**透明罩子**，写「时间已到」即可，其它不用管；
2. **不能从任务管理器关闭 FamilyGuard 应用**；
3. 后台添加**开机启动**功能；
4. 堵住触控板三指手势漏洞：三指上滑把选定应用置顶、三指下滑显示桌面；
5. 测试阶段双击屏幕任意位置弹出密码框，输入 `520812cc` 后解锁，用来验证密码流程。

## 二、技术现实与方案（为什么这么做）

### 2.1 「关不掉」的真实含义（已按实测修正）

实测结论：以管理员运行的任务管理器**可以**结束 SYSTEM 服务进程，不会有「权限禁止访问」提示；
旧版 `CanStop=true` 时，`services.msc` 也能正常点「停止」。
因此**不再以「任务管理器拒绝访问」为验收标准**，改为「关掉立刻恢复 + 堵住正常停止」。

四层策略叠加：

| 层 | 机制 | 效果 |
|---|---|---|
| a | `CanStop=false` | `services.msc` 停止按钮灰掉，`sc stop` 直接报错；堵住「正常停止」这条不触发 SCM 恢复的路径 |
| b | SCM failure actions | 服务进程被任务管理器结束 → SCM 判定异常退出 → 1s/2s/3s 自动重启服务 |
| c | SYSTEM 计划任务 + `FamilyGuard.Watchdog.exe --watchdog` | 独立进程每 2 秒检查服务；自身被结束也由每分钟任务拉回，最长 1 分钟 |
| d | 服务内 2 秒看门狗 | 罩子被结束 → 2 秒内跨会话重新拉起 |

**边界（必须知晓）**：管理员仍可用 `taskkill /F` 结束任意用户态进程，包括看门狗。
没有签名内核驱动就做不到「绝对不可结束」。本方案保证的是「结束后会回来」，
以及「常规入口无法停止」。

### 2.2 罩子为什么要是独立进程

服务运行在 Session 0（隔离会话），**无法直接显示窗口到用户登录的 Session 1+**。
所以：

- 服务负责：守护、看门狗、跨会话拉起；
- 罩子作为独立进程，由服务用 `WTSQueryUserToken` + `CreateProcessAsUser`
  启动到用户的交互会话里；
- `C:\ProgramData\FamilyGuard\overlay.pid` 记录罩子 PID，服务重启时用它判断
  「罩子还活着」，避免重复盖两层。

罩子进程本身在用户会话、可被任务管理器结束 —— 但服务内看门狗每 2 秒检查一次，
发现被关就重新拉起。**效果上同样关不掉**。

### 2.3 三指手势怎么堵

三指滑动是 Windows Shell / 精密触控板驱动直接处理的操作，普通置顶窗口拦不住。
罩子出现时临时改当前用户注册表：

- `HKCU\Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad\ThreeFingerSlideEnabled = 0`
  → 同时禁掉三指上滑（任务视图）、下滑（显示桌面）、左右滑（切换应用）；
- `HKCU\Control Panel\Desktop\TouchGestureSetting = 0`
  → 同时禁掉触摸屏的三指/四指手势。

原值备份在 `HKCU\Software\FamilyGuard\Agent\GestureBackup`，罩子退出或解锁时恢复。
若罩子被强杀来不及恢复，**下次罩子启动时先恢复再重新禁用**，不会把备份越改越乱；
卸载时 `uninstall.cmd` 还会显式调用 `--restore-gestures` 兜底恢复。
注册表改完会广播 `WM_SETTINGCHANGE`，让 Shell 立即刷新手势设置。

另外罩子进程安装了低级键盘钩子，兜底拦截手势对应的 `Win+Tab` / `Alt+Tab` /
`Ctrl+Alt+Tab` / `Win+D` / `Win+←/→`；即使注册表没即时生效也切不走应用。

同时，罩子每秒用 `SetWindowPos(HWND_TOPMOST)` 重申置顶（不再每秒强抢前台，
否则豁免应用拿不到焦点），启动时加 `STARTF_USESHOWWINDOW / SW_SHOW` 并抢一次前台，
解决“装完躲在任务视图里、要上滑选一下才出现”的问题。

### 2.4 测试密码解锁

双击罩子任意位置 → 弹出密码框 → 输入 `520812cc` → 罩子消失 **30 秒**，
到期后服务看门狗自动重新上锁，方便反复测试。输错会提示「密码错误，请重试」。

- 这是**测试钩子**，密码硬编码在 `OverlayForm.cs`，不是正式 T5.5 密码实现；
- 正式版仍按 T5.5 做 Argon2id + DPAPI + 错误次数限制；
- 30 秒暂停状态写在 `C:\ProgramData\FamilyGuard\unlocked-until.txt`，
  看门狗检查到未到期就不重新盖罩子。
- 密码框打开期间会暂停抢前台和键盘拦截，保证输入框能正常聚焦和输入。

## 三、文件清单

```
src/backend/src/FamilyGuard.Agent.Windows/
├── FamilyGuard.Agent.Windows.csproj   # net10.0-windows + WinForms（独立于 slnx，CI 在 ubuntu 不能纳入）
├── Program.cs                          # 六种模式：服务 / --overlay / --tray / --standalone / --watchdog / --restore-gestures
├── OverlayForm.cs                      # 半透明黑罩 + 密码框 + 手势禁用/恢复（GestureGuard）
├── TrayApp.cs                          # T5.2 托盘图标 + 登录框 + 登录态菜单
├── ParentAuth.cs                       # T5.2 家长 API 客户端 + DPAPI token 存储
├── ExemptApps.cs                       # T5.2 豁免清单：FamilyGuard 自身/系统工具 + exempt-apps.json 热加载
├── AgentService.cs                     # LocalSystem 服务 + 2 秒罩子/托盘看门狗 + CanStop=false
├── SessionLauncher.cs                  # 跨会话启动 + overlay.pid / tray.pid 去重 + 解锁暂停状态
├── NativeMethods.cs                    # Win32 P/Invoke
├── publish.cmd                         # 发布
├── install.cmd                         # 安装服务 + 复制 watchdog + 建两个 SYSTEM 计划任务
└── uninstall.cmd                       # 恢复手势 + 删计划任务 + 删服务 + 清状态文件
```

**未加入 `FamilyGuard.slnx`**：CI 跑在 `ubuntu-latest`，Windows-only 工程进去会挂。
本工程单独 `dotnet build/publish`。

`install.cmd` 还会在 `publish\` 下生成 `FamilyGuard.Watchdog.exe`（同一个二进制、不同文件名），
并创建两个 SYSTEM 计划任务：

- `FamilyGuardAgentWatchdogBoot`：开机启动长驻看门狗；
- `FamilyGuardAgentWatchdogMinute`：每分钟再触发一次，用 Mutex 保证只有一个长驻实例，
  长驻实例被结束后最多 1 分钟被拉回。

## 四、编译状态

修复后的代码已按下列命令重新编译 / 发布，结果记录在本文件末尾「复核记录」。

## 五、验证步骤（需要你在桌面操作）

### 步骤 1：看罩子效果和密码框（不需要装服务）

直接双击运行：

```
src\backend\src\FamilyGuard.Agent.Windows\publish\FamilyGuard.Agent.Windows.exe --standalone
```

- 期望：全屏半透明黑罩 + 「时间已到」白字；双击任意位置弹出密码框。
- 输错密码 → 提示「密码错误，请重试」，罩子仍在。
- 输入 `520812cc` → 罩子退出（standalone 下没有看门狗，不会自动回来）。
- 记录：罩子文字位置、透明度、是否盖满整屏；密码框是否正确置顶。

### 步骤 2：装服务（管理员 CMD）

**先卸载旧版**（否则旧 SYSTEM 进程会锁住 `publish\...dll`，导致发布失败、罩子错位）：

```
src\backend\src\FamilyGuard.Agent.Windows\uninstall.cmd
```

然后右键「以管理员身份运行」：

```
src\backend\src\FamilyGuard.Agent.Windows\publish.cmd
src\backend\src\FamilyGuard.Agent.Windows\install.cmd
```

- 期望：`services.msc` 里出现 `FamilyGuard Agent`，状态「正在运行」，启动类型「自动」，登录身份「本地系统」。
- 罩子应**立刻**出现在桌面，不需要上滑去任务视图里选。
- `install.cmd` 还会生成 `publish\FamilyGuard.Watchdog.exe` 并创建上面两个计划任务。

### 步骤 3：验证「关闭后自动恢复」（按实测修正）

1. 任务管理器 → 详细信息 → 找到 `FamilyGuard.Agent.Windows.exe`（有两个同名进程；
   加「命令行」列可区分：带 `--overlay` 的是罩子，不带的是服务）。
   结束**罩子进程** → 期望：**2 秒内自动重新出现**。
2. 结束**服务进程** → 期望：SCM 按失败恢复立即重启服务，罩子随之回来；
   **不会**出现「权限禁止访问」——这是预期，不是失败。真正的判据是「它回来了」。
3. `services.msc` → 找到 `FamilyGuard Agent` → 「停止」应为**灰色不可点**；
   `sc stop FamilyGuardAgent` 应直接报错。若被强制停止，最多 1 分钟后由计划任务拉回。
4. 任务管理器结束 `FamilyGuard.Watchdog.exe` → 期望：最多 1 分钟后由
   `FamilyGuardAgentWatchdogMinute` 重新拉起。
5. 触控板三指上滑 / 下滑 / 左右滑 → 期望：**均无反应**，罩子不被切到后台、不显示桌面；
   注册表即时刷新失败时，键盘钩子也会拦掉对应的 `Win+Tab` / `Win+D` / `Alt+Tab`。
6. 双击罩子任意位置 → 密码框 → 输入 `520812cc` → 罩子消失；**30 秒后自动重新出现**。
7. 截图 / 录屏留证：罩子重现、服务仍在运行、两个计划任务存在。

### 步骤 4：验证开机自启

重启电脑，登录后期望：罩子自动出现，无需手动运行任何东西。

### 步骤 5：卸载（验证完或需要恢复时）

管理员 CMD 运行 `uninstall.cmd`。它会先恢复手势注册表、删计划任务、禁用服务恢复、
杀进程、删服务，避免「卸载后手势没恢复」或「卸载后又被看门狗拉回」。

## 六、看日志

- 事件查看器 → Windows 日志 → 应用程序 → 来源 `FamilyGuard` / `FamilyGuardAgent`：
  服务启停、罩子启动失败原因。
- `C:\ProgramData\FamilyGuard\watchdog.log`：独立看门狗拉起服务的记录。
- `C:\ProgramData\FamilyGuard\overlay.pid`：当前罩子 PID，用于跨进程去重。
- `C:\ProgramData\FamilyGuard\unlocked-until.txt`：测试解锁暂停到期时间。
- `HKCU\Software\FamilyGuard\Agent\GestureBackup`：手势原值备份。

## 七、GO / NO-GO 判定

- **GO**：步骤 2–4 全部符合「自动恢复」期望；`services.msc` 停止被禁用；
  三指手势无效；测试密码解锁 30 秒后自动上锁；重启后罩子自动出现。
- **NO-GO**：任一不符 → 立即上报，按你的新需求重新评估。
  注意不再以「任务管理器拒绝访问」为判据。

## 八、复核记录

- `dotnet build src/backend/src/FamilyGuard.Agent.Windows/FamilyGuard.Agent.Windows.csproj -c Release --verbosity minimal`
  → **0 警告 / 0 错误**（2026-12-22，含置顶强化、手势注册表广播与键盘钩子兜底）。
- `dotnet publish ... -o publish --verbosity minimal`
  → 本次因机器上仍有旧版 SYSTEM 服务/罩子进程锁定 `publish\...dll` 而失败；
  **先以管理员运行 `uninstall.cmd` 清掉旧进程后再 publish 即可**。
- **真机验证仍待你执行**：按上面步骤 2–4 复验后，再决定是否 GO 并提交推送。

## 九、T5.2：系统托盘与家长登录

### 9.1 实现要点

- 服务 `OnStart` / 2 秒看门狗同时调用 `TryLaunchTray()`，把 `<exe> --tray` 启动到用户交互会话；
  `C:\ProgramData\FamilyGuard\tray.pid` 用于去重，托盘被结束后自动拉回。
- 托盘图标、登录窗 Logo 和任务栏图标统一为**纯 🏠 emoji**（`Segoe UI Emoji` 直接渲染，无蓝底、无圆圈、无其它图案）。
- 任务栏图标采用 `TaskbarIconForm`：最小化窗口 + `ShowInTaskbar=true`，由 Windows 显示在任务栏本身，
  不会被托盘折叠隐藏、也不会浮在屏幕右下角；点击任务栏按钮拦截还原动作并打开登录页。
- 罩子左上角新增「🔓 关闭锁定」按钮：点击写 `open-login.flag`，托盘每 800ms 轮询后自动弹出登录页。
- 罩子只覆盖所有屏幕的 `WorkingArea`，**不盖任务栏**；整窗半透明用 `Opacity = 0.38`
  （不要用 `AllowTransparency` + Alpha BackColor，WinForms 下会导致窗口不可见）。
- 家长登录入口为任务栏 🏠 图标（点击弹登录页）与托盘右键菜单；不额外在罩子上放按钮。
- 托盘右键菜单：**登录家长账号**、当前登录态（只读）、**立即上锁**、关于。
  **不提供退出入口**，避免绕过守护体系。
- 登录流程：`POST /v1/auth/login`（邮箱 + 密码，无 TOTP）→ `GET /v1/auth/me` 校验 `role=parent`。
  默认 API 地址 `https://api-familyguard.812669.xyz/v1`，可用环境变量 `FAMILYGUARD_API_BASE` 覆盖。
  登录页**锁定 API 地址**（只读展示），只保留邮箱/密码两个输入框，并改为蓝色标题栏 + 紧凑输入框样式。
- 登录态：`accessToken / refreshToken / expiresIn / email` 序列化后用 DPAPI `CurrentUser`
  保护写入 `C:\ProgramData\FamilyGuard\parent-token.bin`；托盘每 60 秒检查，令牌快过期自动
  `POST /v1/auth/token/refresh`；刷新失败则清除登录态。
- 登录框打开时写 `tray-dialog-open.flag`，罩子的强制置顶定时器暂停，避免输入框拿不到焦点；
  窗口关闭后自动清除标记。
- 登录页按 720×460 基准随 DPI 等比缩放，字体再次调小：标题 12pt、服务器 8pt、标签 9pt、输入框 10pt、按钮 9pt。
- 「立即上锁」删除 `unlocked-until.txt`，看门狗 2 秒内重新盖罩子。

### 9.3 豁免应用适配

- 内置豁免：FamilyGuard 自身进程 + `SystemSettings / ControlPanel / cmd / powershell / pwsh /
  WindowsTerminal / Taskmgr / mmc / services / explorer / ApplicationFrameHost / ShellExperienceHost / SearchHost`。
- 动态豁免：管理后台写入 `%ProgramData%\FamilyGuard\exempt-apps.json`（进程名数组，可带 `.exe`），
  罩子每秒检测前台进程时自动热加载，**无需重启服务**；例如 `["chrome.exe", "msedge", "WeChat"]`。
- 命中豁免时：**薄膜始终 `HWND_TOPMOST` 可见、绝不隐藏也不降级**，只把豁免窗口提到薄膜之上
  （`SetWindowPos(hwnd, HWND_TOPMOST)`），并卸载键盘钩子、恢复手势；豁免窗口全部关闭后
  薄膜恢复唯一最上层并重新拦截。非豁免窗口始终被薄膜挡住。
- 判定改用 `EnumWindows` 枚举所有可见顶层窗口，而不是 `GetForegroundWindow`：
  避免「薄膜自己抢回前台→前台进程变成 FamilyGuard→误判非豁免→豁免应用刚点开能开、之后锁死」。
- 管理后台窗口按标题识别：标题含 `FamilyGuard 管理后台` 或 `admin-familyguard.812669.xyz`
  即豁免（浏览器打开管理后台网页时只放行该窗口，不放行整个浏览器）；也支持 `exempt-apps.json` 进程名清单。
- 桌面与任务栏窗口（`Progman / WorkerW / Shell_TrayWnd / Shell_SecondaryTrayWnd`）不算豁免，
  否则空闲桌面会盖过薄膜。
- 进程名归一化只去掉末尾的 `.exe`，不会把 `chrome` 误截成 `chrom`。

> 边界：T5.2 只完成「家长账号登录态」，**尚未做设备绑定与 WebSocket 上线**，那部分属于 T5.7。

### 9.2 真机验证清单

1. 安装后任务栏出现纯 🏠 图标（非右下角浮动按钮），点击 → 登录页完整显示、字体适中、API 地址只读；罩子上无多余按钮。
2. 输入真实家长邮箱/密码 → 提示成功，托盘菜单显示「已登录：邮箱」；错误密码显示后台 `message`。
3. 注销/重启后托盘仍显示已登录（当前用户可解密 DPAPI 文件）。
4. 登录框打开期间罩子不再抢焦点，能正常输入邮箱密码。
5. 打开管理后台（`https://admin-familyguard.812669.xyz`）→ 该窗口持续显示在薄膜上层，能一直操作；
   切走或关闭后薄膜自动回到上层。
6. 打开内置豁免应用（如任务管理器、设置、终端）→ 薄膜仍在但应用显示在上层，手势/快捷键可用；
   关闭该应用后薄膜自动回到上层，且普通应用仍被薄膜挡住。
7. 写入 `%ProgramData%\FamilyGuard\exempt-apps.json` 增加进程名 → 无需重启，热加载生效。
8. 任务管理器结束托盘进程 → **2 秒内自动回来**；T5.1 的自动恢复、密码解锁等行为保持不变。

构建状态：`dotnet build/publish ... -c Release` → **0 警告 / 0 错误**（含任务栏 🏠 图标、基于窗口枚举的豁免层级切换）；
`--tray` 模式短时运行未崩溃（定时器/托盘初始化正常）。
