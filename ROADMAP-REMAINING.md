# FamilyGuard 后续进度表（从当前进度起）

> **基线**：`894140a`（2026-12-21），工作区干净，已推送 `main`。
> **已完成**：T0–T10 的契约、后台、Web 控制台、审计报表、共享核心库 `FamilyGuard.Agent.Core`、各端骨架、打包脚本、生产域名/反代/TLS 均已落地。详见 `List.md` 与 `NEEDS-YOUR-ACTION.md`，本表不再重复。
> **最终目标不变**：V1 全链路交付——后台上线 + Windows/Linux Agent 可安装运行 + Android 遥控端 + Windows 家长控制台 + 四产物打包发布。
> **口径**：单人全职人天；平台 GUI/服务代码必须在真实 Windows / Linux 桌面 / Android Studio 完成，本仓库环境无法构建验证的部分已标注。
> **已拍板决策（2026-12-21）**：① Windows Hello 非 V1 必做，后移到 V1.1（开发 Windows app 时再做）；② 采用 Redis backplane 支持多实例；③ 私有自签 CA，不采购商业 CA/HSM，零额外成本。

---

## 阶段 A：上线收口（立即，约 7 人天）

| ID | 任务 | 依赖 | 验收标准 | 人天 | 状态 |
|---|---|---|---|---|---|
| A1 | 部署最新代码 | 894140a | 宝塔终端 `git pull` + `up -d --build api web`；`/health` 200；用新流程验证「密码登录直接进控制台」 | 0.5 | ✅ 已验证（2026-12-21：公网登录直接返回 token，无 challengeId/enroll） |
| A2 | 生产库执行 0003 迁移 | A1 | `refresh_token_hash` 列可空、历史空串已转 NULL；连续两次登录不再 500 | 0.5 | ✅ 已确认生效（列 is_nullable=YES、空串残留 0、新注册可创建 challenge session） |
| A3 | 真实 PostgreSQL 迁移验证 | A1 | 0001/0002/0003 在真实 PG 执行通过；jsonb 列、按月分区 `audit_events`、`COALESCE` 唯一索引均生效 | 1 | ✅ 已验证（12 表齐全、jsonb 列 6 个、分区 2026_12/2027_01、`uq_policies_version` COALESCE 索引在位） |
| A4 | 生产密钥核对 | A1 | `deploy/.env` 中 JwtSigningKey/MasterKey/设备 CA 为生成值而非开发固定值；确认无明文入库 | 0.5 | ✅ 已核对（JWT/Master/PG 密码均非开发固定值，域名为真实生产值） |
| A5 | 拍板产品决策 C2/C3/C4 | — | ✅ 已定：Hello 后移 V1.1；采用 Redis backplane；自签 CA 零成本 | 0 | ✅ 已完成 |
| A6 | Redis backplane 替换 | A5 | WebSocket 连接注册表、幂等注册表、会话签名由单实例内存实现改为 Redis；接口已抽象，双实例部署验证跨实例连接与指令可达 | 4 | ✅ 已完成（2026-12-22：双实例生产验证通过，跨实例指令投递 / 在线状态一致 / 幂等去重 / Redis 故障降级 四项全绿） |

> A2 是 A1 之后的第一优先级：不做则第二次登录仍会撞唯一约束。
> A6 在正式多实例/负载均衡上线前完成；若 V1 先按单实例部署，可与阶段 B 并行推进。
> **备份（2026-12-21）**：服务器 `/opt/fg-backups/20261221-223939/`（DB dump + Redis dump + `.env` + 设备 CA + git bundle），本机异地副本 `.codebuddy/backups/20261221-223939/`。
> **备份（2026-12-22，A6 跨实例验证前）**：服务器 `/opt/fg-backups/pre-a6-crossinstance-20261222-174711/`（DB dump + Redis RDB + `.env` + secrets + git bundle）。

### A6 交付明细（2026-12-22）

**实现**（`658091a`）：`IRedisBus`/`RedisBus`/`RedisOptions`/`RedisConnectionRegistry`/`RedisIdempotencyRegistry` + `PresenceRefreshService`；`DependencyInjection` 按是否配置 Redis 选 Redis/内存实现，单实例回退路径完全保留。连接委托无法跨进程，故本机连接留内存、跨实例投递走 Redis 频道广播（只有持有连接的实例才投递）；presence 用有序集合（member=deviceId，score=心跳时间）；幂等用 `SET NX` 跨实例原子。

**生产双实例验证**（起第二个 api 容器，共用同一 Redis + Postgres）：

| 验证项 | 结果 |
|---|---|
| `PUBSUB NUMSUB familyguard:bus` | 2（两实例均订阅同一频道） |
| 跨实例指令投递 | 实例 B 下发 `command.remote_unlock` → 实例 A 上的 agent 收到（含签名，commandId 一致） |
| 跨实例在线状态 | 实例 B 看到连在实例 A 的设备 `online=True`，presence 共享于 Redis |
| 跨实例幂等去重 | 同一 (id,nonce) 发给两实例 → 第二个判定 `DUPLICATE` |
| presence 生命周期 | 连接期间 `fg:presence:agents` 存在（TTL 120s），断开后自动清理 |
| Redis 故障降级 | 暂停 Redis 期间登录仍 200，恢复后 PONG / 接口正常 |

**顺带修掉三个真实生产缺陷**（`9b3dbe8`，均为阶段 A 验收未覆盖设备绑定链路所致）：

1. **CA 私钥权限**：宿主机 `0600 root:root`、容器以 uid/gid 10001 运行 → 读不到私钥，`POST /v1/devices/bind` 抛 `UnauthorizedAccessException` 返回 500，**设备绑定全线不可用**。修复：容器固定 gid 10001；密钥属组 10001 + 权限 640；读取失败给出可操作错误。
2. **CSR 算法必须与 CA 一致**：`CertificateRequest.Create(X509Certificate2)` 要求叶子公钥算法与 CA 相同；生产 CA 是 RSA-4096，设备端通常用 ECDSA P-256 → 全部绑定失败。修复：改用 `X509SignatureGenerator` 重载，CA 用自身私钥签任意公钥算法的叶子证书。
3. **EF 外键关系缺失**：模型只声明 2 个外键（数据库 14 个）。缺关系时 EF 无法建立命令依赖图，`UPDATE binding_codes` 被排到 `INSERT devices` 之前 → 23503 外键约束错误。修复：补全全部外键关系，DeleteBehavior 与数据库一致。

另修 WebSocket 断连时 `TaskCanceledException` 逃出 `HandleAsync` 被记为 500 错误。

> CI 未发现上述缺陷的原因：单测用 InMemory provider（不校验外键、不排命令顺序），证书测试只用 RSA CSR 恰好与 RSA CA 同算法。已补 6 个回归测试（`ProductionDefectTests.cs`），后端 **91 passed / 0 failed**。


---

## 阶段 B：Windows Agent（V1 关键路径，风险最高，约 20 人天）

| ID | 任务 | 依赖 | 验收标准 | 人天 | 状态 |
|---|---|---|---|---|---|
| T5.1 | 守护服务 + 透明罩子 + 开机自启 spike（**需求已重定义**） | A5 | **GO/NO-GO 闸门**：① 透明罩子写「时间已到」；② 任务管理器结束服务/罩子后**自动恢复**（不以「拒绝访问」为判据）；③ `services.msc` 停止被禁用（`CanStop=false`）；④ 开机自启后罩子自动出现；⑤ 触控板三指上滑/下滑/左右滑被禁用；⑥ 测试密码 `520812cc` 解锁后 30 秒自动重新上锁。**原「屏蔽 Esc/Alt+F4/Alt+Tab」已取消** | 3 | 🟡 已按实测反馈修复（`CanStop=false` + SCM 恢复 + SYSTEM 计划任务看门狗 + 手势禁用 + 测试密码钩子），待真机复验（详见 `src/backend/src/FamilyGuard.Agent.Windows/SPIKE-README.md`） |
| T5.2 | Windows Service + 托盘 | T5.1 | 开机自启、崩溃自重启、托盘可登录家长账号；托盘由服务跨会话拉起，登录走 `POST /v1/auth/login` + `GET /v1/auth/me`，refresh token 以 DPAPI 保护；纯 🏠 emoji 任务栏图标、罩子不盖任务栏、登录页锁定 API 地址且小字体；FamilyGuard 自身/系统工具/后台下发应用豁免 + 管理后台窗口按标题豁免（热加载，基于窗口枚举，豁免窗口显示在薄膜上层、关闭后薄膜回顶层） | 3 | 🟡 已实现（编译/发布 0 警告 0 错误），待真机验证 |
| T5.3 | 全屏置顶弹窗 | T5.1 | 无关闭按钮、多显示器置顶、屏蔽系统快捷键，截图留证 | 4 | 待做（原验收可能随 T5.1 结论调整——你已明确不做按键屏蔽） |
| T5.4 | 应用监控与豁免 | T5.2 | 命中策略触发弹窗；系统设置/终端/自定义应用豁免；接 `ExemptionRules.FilterTriggering` | 4 | 待做 |
| T5.5 | 本地密码校验 | T2.4 | Argon2id + DPAPI 封装 `ILocalKeyStore`；断网可解锁；错误次数限制 | 3 | 待做（T5.1 的 `520812cc` 仅为测试钩子，非正式实现） |
| T5.7 | 策略接收/验签/缓存 | T3.3, T4.2 | 验签通过才应用；断网用最后有效策略；恢复联网后同步 | 3 | 待做 |

> T5.6（Windows Hello/TPM）已按决策后移到 V1.1，见文末「V1.1 后移项」。
> **T5.1 需求变更与修正（2026-12-22，你拍板 + 实测反馈）**：取消「屏蔽 Esc/Alt+F4/Alt+Tab」，改为「透明罩子写时间已到 + 关闭后自动恢复 + 开机自启 + 堵住三指手势 + 测试密码解锁」。实测管理员任务管理器可结束 SYSTEM 进程、旧版 `CanStop=true` 也能被 `services.msc` 停止，故修正为四层策略：`CanStop=false` 堵正常停止 + SCM failure actions 异常重启 + SYSTEM 计划任务 `FamilyGuard.Watchdog.exe --watchdog` 每 2 秒兜底 + 服务内 2 秒罩子看门狗。触控板三指手势由罩子临时写 `ThreeFingerSlideEnabled=0` / `TouchGestureSetting=0` 并广播 `WM_SETTINGCHANGE` 禁用，退出或解锁时恢复原值；另有低级键盘钩子兜底拦截 `Win+Tab` / `Win+D` / `Alt+Tab`。罩子启动加 `SW_SHOW` 并每秒重申 `HWND_TOPMOST`，避免装完躲在任务视图里。测试密码 `520812cc` 硬编码于 `OverlayForm.cs`，解锁 30 秒后自动重新上锁，**仅是验证钩子，不是 T5.5 正式密码实现**。升级前必须先以管理员 `uninstall.cmd` 清掉旧 SYSTEM 进程，否则 publish 会被锁。**不再以「任务管理器拒绝访问」为验收标准**。边界：无签名内核驱动时管理员仍可强杀用户态进程，本方案保证「关掉会回来」；绝对不可关闭需内核驱动+签名，与零成本决策冲突，不做。

---

## 阶段 C：Linux Agent（约 10 人天）

| ID | 任务 | 依赖 | 验收标准 | 人天 | 状态 |
|---|---|---|---|---|---|
| T6.1 | systemd 服务 + 全屏弹窗 | T5.1 | 开机自启；X11 全屏置顶（Wayland 深度支持排 V2）；弹窗不可绕过 | 3 | 待做（等 T5.1 结论再启动，避免返工） |
| T6.2 | 应用监控与豁免 | T6.1 | `/proc`/D-Bus 监控 → 命中触发、豁免不触发，行为与 Windows 一致 | 3 | 待做 |
| T6.3 | libsecret 密码校验 | T2.4 | 密码加密存于 libsecret，断网可解锁 | 2 | 待做 |
| T6.4 | deb / rpm 双包 | T6.1 | Debian/Ubuntu 与 Fedora/RHEL 可安装、升级、卸载干净；填真实目录与 GPG 签名 | 2 | 待做（脚本已生成，未验证） |

---

## 阶段 D：Android 遥控端（约 13 人天）

| ID | 任务 | 依赖 | 验收标准 | 人天 | 状态 |
|---|---|---|---|---|---|
| T7.0 | Gradle wrapper + 构建环境 | — | 生成 `gradlew`，Android Studio 真机/模拟器构建通过（`src/android` 目前无 wrapper） | 1 | 待做（前置） |
| T7.1 | 登录 + 找回密码 | T1 | **按新认证流程**：登录只需邮箱+密码；TOTP 仅用于找回（当前验证码+新密码→重置并重新绑定）；token 安全存储 | 3 | 待做（原「登录+TOTP」验收已作废） |
| T7.2 | 设备列表 + 添加设备 | T2.1, T2.3 | 扫码/绑定码添加成功，列表状态实时 | 3 | 待做 |
| T7.3 | 设密码、限时锁、远程解锁 | T2.4, T4.2 | 三项可下发、有回执、全程审计 | 4 | 待做 |
| T7.4 | 全局/分设备切换 | T3.2 | 切换生效并与其他端同步 | 1 | 待做 |
| T7.5 | 报表查看 | T9.2 | 家长可看使用时长报表，无越权数据 | 2 | 待做 |

---

## 阶段 E：Windows 家长控制台（约 4 人天）

| ID | 任务 | 依赖 | 验收标准 | 人天 | 状态 |
|---|---|---|---|---|---|
| T8.1 | Windows 家长控制台 | T1, T2.3, T3.2 | 登录后可管理设备、切换模式、查看报表（Web 端 T8.2 已完成） | 4 | 待做 |

---

## 阶段 F：联调与安全收口（约 8 人天）

| ID | 任务 | 依赖 | 验收标准 | 人天 | 状态 |
|---|---|---|---|---|---|
| T10.1 | 端到端联调 | 阶段 B–E 全部 | 策略下发→拦截→密码/远程两种解锁（Hello 后移 V1.1）→审计→报表全链路通过 | 3 | 待做 |
| T10.2 | 安全测试 | T10.1 | 签名验签、防绕过、TOTP 找回、密码存储、越权五项无高危 | 3 | 待做 |
| T10.3 | 打包发布 | T10.2 | 后台上线；exe / deb / rpm / apk 四产物可安装运行 | 2 | 待做 |

---

## 关键路径与排期

- **关键路径**：A1→A2→A5→**T5.1（GO/NO-GO）**→T5.2→T5.5→T5.7→T10.1→T10.3。阶段 A（A1–A6）已于 2026-12-22 全部完成。
- **最高风险闸门**：T5.1。结论出来前不要启动 T5.3 与 T6.1，否则防绕过方案一变就要返工。
- **可并行**：T5.1 做完后，阶段 B（Windows）与阶段 C（Linux）、阶段 D（Android）三线并行；阶段 E 可在 Web 后台基础上同步做。
- **剩余总量**：约 **58 人天**（B 20 + C 10 + D 13 + E 4 + F 8），阶段 A 的 7 人天已全部交付。
- **V1.1 后移项**：T5.6 Windows Hello/TPM 解锁（约 5 人天），在开发 Windows app 阶段再做；V1 先用设备密码 + 远程解锁。
- **不计入 V1**：V2/V3 的申请解锁审批流、条件锁定、Wi-Fi/位置触发、多成员、CSV 导出、国际化等（`NEEDS-YOUR-ACTION.md` D 类）。
- **阶段 B 前置约束（来自 A6 修复）**：设备端生成 CSR 的密钥算法必须能被后台 CA 签发 —— 修复后 RSA 与 ECDSA 均可，不再要求与 CA 同算法。生产 CA 为 RSA-4096。

## 每阶段完成定义（DoD）

1. 代码推送 `main`，CI 构建通过；
2. 对应平台真机/真实桌面验证并留截图或日志；
3. 契约 `contracts/openapi.yaml`、`contracts/ws-protocol.md` 若有变更同步更新；
4. `NEEDS-YOUR-ACTION.md` 中对应「待你操作/拍板」项已勾销；
5. 新增或修改的行为有自动化测试覆盖（平台层至少留手工验证记录）。
