# T0.3 WebSocket 消息协议

> 状态：已冻结（v1.0）。所有端按本协议实现；新增消息类型需递增协议版本并更新本文。
> 关联：REST 契约见 `contracts/openapi.yaml`，签名格式见 `docs/05-security-spec.md`。

## 1. 连接与握手

- 端点：`wss://api.familyguard.example.com/v1/ws`（生产）/ `ws://localhost:5000/v1/ws`（本地）
- 设备以**设备证书**双向 TLS 认证；家长控制台以 **Bearer JWT** 认证（Query `?token=` 或首帧 auth）。
- 子协议：`familyguard.v1`（Sec-WebSocket-Protocol）。
- 单设备只允许一个活跃连接；新连接踢掉旧连接（旧连接收到 `connection.replaced` 后关闭）。

### 1.1 首帧（客户端 → 服务端）

```json
{
  "type": "hello",
  "protocol": "familyguard.v1",
  "role": "agent",
  "deviceId": "3f6b2c1e-...",
  "agentVersion": "1.0.0",
  "capabilities": ["hello", "exemption", "offline_cache"]
}
```

`role` 取值：`agent`（Windows/Linux 被控端）、`parent`（家长控制台）。

### 1.2 首帧响应（服务端 → 客户端）

```json
{
  "type": "hello.ack",
  "protocol": "familyguard.v1",
  "serverTime": "2026-12-20T09:00:00Z",
  "heartbeatIntervalMs": 30000
}
```

## 2. 消息信封（Envelope）

所有业务消息共享以下公共字段。`id` 与 `nonce` 一起构成幂等键。

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| `id` | string(uuid v4) | 是 | 消息唯一 ID，客户端生成 |
| `type` | string | 是 | 消息类型，见第 4 节 |
| `ts` | string(date-time) | 是 | 发送方 UTC 时间 |
| `nonce` | string | 是 | 随机串（≥16 字节 base64url），防重放 |
| `correlationId` | string(uuid) | 否 | 关联请求/响应，回执必须带回 |
| `signature` | string | 条件 | 指令类消息必填，见安全规范 |
| `payload` | object | 是 | 业务负载，随 type 变化 |

示例：

```json
{
  "id": "9c1d0f2a-...",
  "type": "command.remote_unlock",
  "ts": "2026-12-20T09:01:00Z",
  "nonce": "sN0pQm...",
  "correlationId": "b12e...",
  "signature": "base64url...",
  "payload": {
    "deviceId": "3f6b2c1e-...",
    "reason": "parent_remote"
  }
}
```

### 2.1 幂等规则

- 服务端与客户端各自维护最近 `N=1000` 个 `(id, nonce)` 集合（TTL 24h）。
- 收到重复 `id` 直接丢弃并回 `ack`（不重复执行）。
- 指令消息额外校验 `signature`，验签失败回 `error` 并记录审计 `signature_invalid`。

### 2.2 回执约定

- 所有 `type` 以 `command.` 开头的消息，接收方必须回 `ack`：

```json
{
  "id": "new-uuid",
  "type": "ack",
  "ts": "...",
  "nonce": "...",
  "correlationId": "原消息 id",
  "payload": {
    "status": "accepted",
    "code": "OK"
  }
}
```

- `status` 取值：`accepted` | `rejected`；`rejected` 时 `code` 说明原因（如 `SIGNATURE_INVALID`、`DEVICE_OFFLINE`、`POLICY_VERSION_STALE`）。

## 3. 心跳

- 服务端每 `heartbeatIntervalMs`（默认 30s）发 `ping`：

```json
{ "id": "...", "type": "ping", "ts": "...", "nonce": "..." }
```

- 客户端回 `pong`（带回相同 `correlationId`）。
- 服务端连续 3 次未收到 `pong` 判定离线，更新设备在线状态并触发审计 `device_offline`。
- 客户端连续 3 次未收到 `ping` 主动重连（指数退避 1s→30s）。

## 4. 消息类型清单

### 4.1 指令下发（服务端 → Agent，需签名）

| type | 触发源 | payload | 说明 |
|---|---|---|---|
| `command.remote_unlock` | Android 家长点击 | `{ deviceId, reason }` | 免审批，验签通过即解锁，审计 `remote_unlock` |
| `command.lock` | 家长限时锁 | `{ deviceId, durationMinutes }` | 到期自动恢复 |
| `command.policy_update` | 策略变更 | `{ deviceId?, policy: PolicyPayload, version, signature }` | `deviceId` 缺省表示全局；版本落后则忽略 |
| `command.password_set` | 家长设密码 | `{ deviceId, encryptedPassword, kdfParams }` | 密文，Agent 本地解密存储 |
| `command.mode_changed` | 模式切换 | `{ mode }` | `per_device` / `global` |

### 4.2 状态上报（Agent → 服务端）

| type | payload | 说明 |
|---|---|---|
| `state.locked` | `{ deviceId, appId, reason, policyVersion }` | 弹窗触发，审计 `locked` |
| `state.unlocked` | `{ deviceId, method, policyVersion }` | `method`: `password`/`hello`/`remote`/`timeout` |
| `state.online` | `{ deviceId, agentVersion, ip }` | 上线，更新最后在线时间 |
| `state.policy_applied` | `{ deviceId, version, status }` | 策略落地回执 |

### 4.3 审计事件（Agent → 服务端，落库）

| type | payload | 对应审计类型 |
|---|---|---|
| `audit.event` | `{ deviceId, eventType, actor, detail, occurredAt }` | 见 openapi.yaml `AuditEvent.type` |

`eventType` 取值：`locked`、`unlocked`、`password_unlock`、`hello_unlock`、`remote_unlock`、`policy_changed`、`mode_changed`、`bind`、`unbind`、`signature_invalid`、`device_offline`。

> 注：`state.locked` / `state.unlocked` 与 `audit.event` 可同时上报；前者驱动实时 UI，后者保证全量落库。服务端按 `id` 去重。

### 4.4 家长端实时同步（服务端 → 家长控制台）

| type | payload | 说明 |
|---|---|---|
| `sync.device_state` | `{ deviceId, online, locked }` | 设备状态变化广播 |
| `sync.policy_changed` | `{ scope, version }` | 策略版本变化，客户端重新拉取 |
| `sync.audit_new` | `{ event: AuditEvent }` | 新审计事件推送 |

## 5. 错误帧

```json
{
  "id": "...",
  "type": "error",
  "ts": "...",
  "nonce": "...",
  "correlationId": "原消息 id",
  "payload": {
    "code": "SIGNATURE_INVALID",
    "message": "..."
  }
}
```

错误码：`SIGNATURE_INVALID`、`REPLAY_DETECTED`、`UNKNOWN_TYPE`、`BAD_ENVELOPE`、`RATE_LIMITED`、`UNAUTHORIZED`。

## 6. 版本演进

- 协议版本通过 `hello.protocol` 协商；不匹配时服务端回 `hello.ack` 并携带 `protocol: "familyguard.v2"`，客户端需升级。
- 新增可选字段不破坏兼容；删除/改名字段必须升主版本。
- 客户端能力通过 `hello.capabilities` 声明，服务端据能力下发（如无 `hello` 能力不下发 Hello 相关指令）。
