# FamilyGuard — 需要你修改/决策的事项汇总（T0–T10 执行后）

> 本文件汇总所有**代码无法代替你完成**的事项。按优先级排序。T0–T10 的代码、契约、测试均已完成并推送 GitHub（`main`）。

## A. 必须修改才能上线（生产阻塞项）

### A1. 域名与服务器地址 —— ✅ 已替换为真实域名
已使用你的实际域名完成替换（2026-12-20）：

| 位置 | 现在的值 |
|---|---|
| `contracts/openapi.yaml` | `https://api-familyguard.812669.xyz/v1` |
| `contracts/ws-protocol.md` | `wss://api-familyguard.812669.xyz/v1/ws` |
| `appsettings.Production.json` → `Cors:AllowedOrigins` | `https://admin-familyguard.812669.xyz` |
| `appsettings.Staging.json` → `Cors:AllowedOrigins` | `https://admin-familyguard.812669.xyz` |
| `DeviceOptions.WsEndpoint`（默认值） | `wss://api-familyguard.812669.xyz/v1/ws` |
| `src/android/app/build.gradle.kts` → `API_BASE_URL` | `https://api-familyguard.812669.xyz/v1` |
| `deploy/generate-secrets.sh`（默认 host） | `api-familyguard` / `admin-familyguard` |

**仍需你手动完成的（Cloudflare + 宝塔侧，代码无法代替）**：

1. Cloudflare DNS 添加 A 记录：名称 `api-familyguard` 和 `admin-familyguard` → 服务器公网 IP，**代理状态开橙云**。
   （名称栏只填前缀，不要填完整域名）
2. Cloudflare SSL/TLS 模式设为 **Full (strict)**。
3. 宝塔为两个站点申请 Let's Encrypt 证书并开启强制 HTTPS。
4. 宝塔建两个反向代理：`api-familyguard` → `http://127.0.0.1:8080`（**必须带 WebSocket 头 + 3600s 超时**）、`admin-familyguard` → `http://127.0.0.1:8081`。
5. `src/backend/deploy/packaging/build-deb.sh` 的 `Maintainer` 目前填的是 `admin@812669.xyz`，如果这不是你的真实邮箱请改掉。

逐步操作手册见 [`deploy/DEPLOY-ZH.md`](./deploy/DEPLOY-ZH.md)。

### A2. 生产密钥（当前是开发固定值，绝不能上生产）
`appsettings.Development.json` 里的 `Auth:JwtSigningKey`、`Auth:MasterKey`、`Device:CaCertificatePem/CaPrivateKeyPem` 是固定测试密钥。生产必须通过环境变量/密钥管理服务注入：

```text
Auth__JwtSigningKey=<base64 32+ 字节随机>
Auth__MasterKey=<base64 32 字节随机>
Device__CaCertificateFile=/run/secrets/device_ca_cert.pem
Device__CaPrivateKeyFile=/run/secrets/device_ca_key.pem
ConnectionStrings__Postgres=<真实连接串>
ConnectionStrings__Redis=<真实地址>
```

生成命令（在装有 openssl 的机器）：
```bash
openssl rand -base64 48   # JwtSigningKey
openssl rand -base64 32   # MasterKey
```

### A3. 真实 PostgreSQL 验证
本地无 PostgreSQL/Redis，所有测试用 EF Core InMemory。部署前必须在真实 PG 上执行迁移：
```bash
psql -d familyguard -f src/backend/db/migrations/0001_initial.sql
psql -d familyguard -f src/backend/db/migrations/0002_t1_t2.sql
```
重点验证：`jsonb` 列、按月分区的 `audit_events`、`COALESCE` 唯一索引。

### A4. 反向代理 TLS 与证书
staging/prod 需部署反向代理（Caddy/Nginx）终止 TLS 1.2+（建议 1.3）并配置 ACME 证书。API 的 `UseHsts`/`UseHttpsRedirection` 已就位，但需确认 `ForwardedHeaders` 与代理的 `X-Forwarded-Proto` 一致。

## B. 平台相关实现（本环境无法构建，需你在目标平台完成）

### B1. T5 Windows Agent（V1 关键路径，风险最高）
骨架与核心逻辑在 `src/backend/src/FamilyGuard.Agent.Core/`，但以下必须在真实 Windows 上实现并验证：
- **T5.1 防绕过弹窗 spike**（最优先）：实测屏蔽 Esc/Alt+F4/Alt+Tab 且不可关闭。若不可行，改用半透明遮罩或驱动级方案——会牵动 Windows/Linux 弹窗全部返工。
- Windows Service + 托盘（`NotifyIcon`/WPF）
- 全屏置顶弹窗（无关闭按钮、多显示器）
- 应用监控（`SetWinEventHook`/WMI）→ 已接 `ExemptionRules`
- DPAPI 封装 `ILocalKeyStore`
- **Windows Hello/TPM**（T5.6）：`KeyCredentialManager`，私钥在 TPM，应用只拿签名断言

### B2. T6 Linux Agent
- systemd 服务 + X11 全屏弹窗（Wayland 深度支持排 V2）
- `/proc`/D-Bus 应用监控 → 已接 `ExemptionRules`
- libsecret 封装 `ILocalKeyStore`
- 打包脚本已生成：`src/backend/deploy/packaging/build-deb.sh`、`build-rpm.sh`（需填入真实目录与 GPG 签名）

### B3. T7 Android 遥控端
骨架在 `src/android/`，需 Android Studio 环境：
- 生成 Gradle wrapper 并真机/模拟器构建
- 扫码绑定（QR）、BiometricPrompt 快捷登录
- 完整 UI（设备添加向导、报表图表、模式切换）

## C. 需要你拍板的产品/架构决策

1. **技术栈变更确认**：原清单假设后台 Go + Linux Agent Go，因本环境无 Go SDK 已冻结为全 C#/.NET 10 栈。若你坚持 Go，需在阶段 1 前回退并重估（详见 `docs/00-tech-stack.md`）。
2. **Windows Hello 是否 V1 必做** —— ✅ **已定（2026-12-21）**：非 V1 必做，后移到 V1.1，在开发 Windows app 时再做。V1 先用设备密码 + 远程解锁。
3. **多实例部署** —— ✅ **已定（2026-12-21）**：采用 Redis backplane。已于 2026-12-22 完成 A6：连接注册表、幂等注册表已切到 Redis，会话签名私钥本就存 DB 天然跨实例共享；生产双实例验证通过（跨实例指令投递 / 在线状态一致 / 幂等去重 / Redis 故障降级）。
4. **设备证书 CA** —— ✅ **已定（2026-12-21）**：沿用私有自签 CA，不采购商业 CA、不买硬件 HSM，零额外成本。生产 CA 为 RSA-4096。

## D. 已知限制（不影响 V1 核心，但需知晓）

- **"只弹窗不杀进程"**：应用被锁后仍在后台运行，可能产生声音/流量，这是设计预期。
- **时间同步**：指令验签要求设备与后台时钟偏差 ≤5 分钟，需确保设备 NTP 正常。
- **审计分区**：`audit_events` 按月分区，只预建了 2026-12 与 2027-01；需加定时任务按月建分区。
- **V2/V3 功能未实现**：申请解锁审批流、条件锁定、Wi-Fi/位置触发、多成员、CSV 导出、开放 API、国际化等均在路线图中，未在本次 V1 范围。

## E. 验证状态

- **91 个自动化测试全部通过**（含端到端：注册→登录→TOTP→设备绑定→设密码→策略→远程解锁→审计→报表）。
- Web 管理后台 `npm run build` 通过。
- 后端从零清理 `bin/obj` 后干净构建通过。
- 所有提交已推送 GitHub `main`，本地与远端一致。
- **生产已部署并验证**（2026-12-22）：真实 PG 12 表 + 按月分区、密码登录直发 token、Redis backplane 双实例跨实例投递、设备绑定（ECDSA 设备证书签发）全部通过；公网 `https://api-familyguard.812669.xyz/healthz` 200。

## F. 部署注意事项（因生产缺陷修复产生）

1. **CA 私钥权限**：`deploy/secrets/device_ca_key.pem` 必须是 `root:10001` + `0640`（不是 0600）。容器以 uid/gid 10001 运行，bind mount 保留宿主属组，属组不对则容器读不到私钥，**设备绑定全线失败**。`deploy/generate-secrets.sh` 已自动处理；手动修：
   ```bash
   chgrp 10001 deploy/secrets/device_ca_key.pem && chmod 640 deploy/secrets/device_ca_key.pem
   ```
2. **多实例部署**：api 服务可 `--scale api=N`（同一 compose 项目内共享 Redis + Postgres），需给每个实例配不同宿主端口或经同一反代做负载均衡。
3. **设备端 CSR 密钥算法**：修复后 RSA 与 ECDSA 均可被生产 CA 签发，不再要求与 CA 同算法。

## 建议的执行顺序

1. 先做 **B1 的 T5.1 spike**（决定整个 V1 可行性）
2. 确认 **C1/C2** 决策
3. 准备 **A1/A2** 的域名与密钥
4. 部署 staging → 执行 **A3** 迁移验证 → **A4** TLS
5. 再分派 **B1/B2/B3** 平台实现
