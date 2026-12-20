# T0.5 安全规范

> 状态：已冻结（v1.0）。所有端按本规范实现；参考实现见 `src/backend/src/FamilyGuard.Security/`。
> 原则：全链路 TLS；私钥永不离开持有方；签名覆盖「谁、对什么、何时、防重放」。

## 1. 密钥体系总览

| 用途 | 算法 | 存储位置 | 说明 |
|---|---|---|---|
| 家长登录密码 | Argon2id | 服务端 `accounts.password_hash` | 加盐哈希，不存明文 |
| 设备解锁密码 | Argon2id | Agent 本地（DPAPI/libsecret 加密） | 每台独立，后台只存哈希副本 |
| TOTP 密钥 | 32 字节随机 | 服务端加密（AES-GCM） | 每账号独立 |
| 家长会话签名 | ECDSA P-256 | 服务端内存/安全存储 | 对策略与指令签名 |
| 设备身份 | X.509 证书 | 设备（TPM/密钥库保护私钥） | 双向 TLS |
| Windows Hello | 私钥在 TPM | Agent 只持有公钥与签名断言 | 应用不接触生物特征 |
| 本地密钥封装 | DPAPI (Win) / libsecret (Linux) | 系统密钥库 | 加密 Argon2id 参数与盐 |

## 2. 密码哈希 — Argon2id

参数（冻结）：

```text
memory:      64 MiB  (65536 KiB)
iterations:  3
parallelism: 4
salt:        16 字节 CSPRNG
hash length: 32 字节
```

编码格式（与 PHC 兼容字符串一致，存 `password_hash`）：

```text
$argon2id$v=19$m=65536,t=3,p=4$<base64url(salt)>$<base64url(hash)>
```

- 设备密码在家长端生成后经 TLS 下发，Agent 本地用相同参数哈希并加密存储；后台保留哈希副本用于一致性校验，不存明文。
- 校验用常量时间比较。
- 参数变更需升版本并支持旧哈希验证后平滑迁移。

参考实现：`Argon2PasswordHasher`（见 `PasswordHasher.cs`，依赖 `Konscious.Security.Cryptography.Argon2`）。

## 3. 家长会话签名 — ECDSA P-256

- 每个家长会话生成临时 ECDSA P-256 密钥对；公钥随会话绑定，私钥仅服务端持有。
- 签名对象 = 规范化 JSON（按字段名字典序、无空白）的 UTF-8 字节。
- 签名值 = `base64url(r || s)`，每个分量 32 字节定长（共 64 字节）。
- 验签方：Agent 从后台拉取会话公钥（经设备证书认证的通道），验签通过才执行。

### 3.1 策略签名

签名覆盖：`payload`（PolicyPayload 全部字段，含 version）。

```text
sign( session_private_key, canonical_json(payload) )
```

### 3.2 指令签名

签名覆盖以下字段拼接：

```text
deviceId + "|" + type + "|" + timestamp(unix ms) + "|" + nonce
```

- Agent 校验：时间戳与本地时间偏差 ≤ 5 分钟；nonce 未用过；签名有效。
- 防重放：nonce 集合 TTL 24h（见 ws-protocol 第 2.1 节）。

## 4. 设备证书

- 后台内置私有 CA（V1 自签根 CA，私钥 HSM/文件加密保存）。
- 绑定流程：Agent 生成密钥对（私钥受 TPM/密钥库保护）→ 发 CSR → 后台签发设备证书（CN=deviceId，TTL 1 年）。
- 双向 TLS：Agent 连接 WebSocket 时必须提供设备证书；服务端校验证书链、有效期、吊销列表，并比对 `device_secrets.cert_fingerprint`。
- 吊销：`devices.status=revoked` 时加入吊销列表并拒绝连接。

## 5. TOTP（RFC 6238）

```text
算法:     HMAC-SHA1
位数:     6
步长:     30 秒
窗口:     ±1 步（允许前后各 30 秒）
密钥:     20 字节 CSPRNG（base32 展示/存储加密）
URI:      otpauth://totp/FamilyGuard:<email>?secret=<base32>&issuer=FamilyGuard&algorithm=SHA1&digits=6&period=30
```

- 恢复码：10 个，每个 12 字节随机 base32，存哈希；用后即失效。
- 绑定：返回 secret + URI + 恢复码；用户提交首个正确 TOTP 后置 `totp_enabled=true`。
- 限流：单账号 TOTP 校验失败 5 次锁定 15 分钟。

参考实现：`Totp`。

## 6. 密钥派生与本地存储

- 服务端主密钥：`MASTER_KEY`（32 字节），由环境变量/密钥管理服务注入，用于加密 TOTP secret 等。
- AES-GCM：nonce 12 字节，随机，随密文存储；附加认证数据（AAD）绑定账号/设备 ID 防替换。
- Windows：本地密钥用 DPAPI（`ProtectedData`，用户/机器作用域）封装。
- Linux：本地密钥用 libsecret（GNOME Keyring / Secret Service）封装；无桌面环境时回退到受权限保护的文件（0600）。

参考实现：`AesGcmCipher`。

## 7. Windows Hello

- 通过 `Windows.Security.Credentials.KeyCredentialManager` 创建/访问受 TPM 保护的密钥。
- Agent 仅持有公钥与验证断言；生物识别由 Windows Hello 完成，应用永不接触指纹/面部数据。
- 解锁流程：Agent 发起挑战 → Hello 对挑战签名 → Agent 用已注册公钥验签 → 通过则解锁并审计 `hello_unlock`。
- 断言签名算法、挑战格式在 T5.6 spike 后补充到本文（V1 实现细节）。

## 8. 传输与通用

- 全链路 TLS 1.2+（生产强制 TLS 1.3），HSTS。
- 所有写操作需Bearer Token + （指令/策略）签名。
- 密码、TOTP、恢复码等敏感字段禁止写入日志；日志脱敏中间件在 T1 实现。
- 依赖漏洞扫描纳入 CI（T0.6 起）。

## 9. 参考实现清单

| 文件 | 内容 |
|---|---|
| `src/backend/src/FamilyGuard.Security/FamilyGuard.Security.csproj` | 项目文件（含 Argon2 依赖） |
| `src/backend/src/FamilyGuard.Security/PasswordHasher.cs` | Argon2id 哈希/校验 |
| `src/backend/src/FamilyGuard.Security/Totp.cs` | TOTP 生成/校验/恢复码 |
| `src/backend/src/FamilyGuard.Security/Signing.cs` | ECDSA P-256 签名/验签/规范化 JSON |
| `src/backend/src/FamilyGuard.Security/AesGcmCipher.cs` | AES-GCM 加解密 |
