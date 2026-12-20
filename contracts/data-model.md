# T0.4 核心数据模型

> 状态：已冻结（v1.0）。数据库 PostgreSQL 16。迁移脚本：`src/backend/db/migrations/`。
> 原则：后台为唯一状态源；密码只存 Argon2id 哈希；策略以版本化 JSONB 存储；审计表按月分区。

## 1. 实体关系

```text
accounts (家长)
   | 1:N
   v
devices ---- 1:1 ---- device_secrets (密码哈希/证书指纹)
   |                 
   +-- 1:N -- policies (scope=global 或 scope=device)
   +-- 1:N -- audit_events
   +-- 1:N -- usage_daily
   +-- 1:N -- commands

accounts -- 1:N -- sessions
accounts -- 1:N -- binding_codes
```

## 2. 表清单

### 2.1 accounts — 家长账号

| 列 | 类型 | 约束 | 说明 |
|---|---|---|---|
| id | uuid | PK | |
| email | citext | UNIQUE, NOT NULL | 登录邮箱 |
| password_hash | text | NOT NULL | Argon2id 哈希 |
| totp_secret | bytea | NULL | 加密存储（AES-GCM，密钥来自服务端主密钥） |
| totp_enabled | boolean | NOT NULL DEFAULT false | |
| recovery_codes | jsonb | NOT NULL DEFAULT '[]' | 一次性恢复码哈希数组 |
| failed_login_count | integer | NOT NULL DEFAULT 0 | 锁定策略 |
| locked_until | timestamptz | NULL | |
| role | text | NOT NULL DEFAULT 'parent' | 预留角色细分 |
| created_at | timestamptz | NOT NULL | |
| updated_at | timestamptz | NOT NULL | |

### 2.2 devices — 设备档案

| 列 | 类型 | 约束 | 说明 |
|---|---|---|---|
| id | uuid | PK | |
| owner_id | uuid | FK→accounts, NOT NULL | |
| display_name | text | NOT NULL | |
| platform | text | NOT NULL CHECK IN ('windows','linux') | |
| status | text | NOT NULL DEFAULT 'pending' | pending/active/revoked |
| last_seen_at | timestamptz | NULL | |
| agent_version | text | NULL | |
| created_at | timestamptz | NOT NULL | |

### 2.3 device_secrets — 设备密钥与密码哈希（1:1）

| 列 | 类型 | 约束 | 说明 |
|---|---|---|---|
| device_id | uuid | PK, FK→devices | |
| password_hash | text | NULL | Argon2id 哈希，家长未设密码时为 NULL |
| password_updated_at | timestamptz | NULL | |
| cert_fingerprint | text | NULL | 设备证书 SHA-256 指纹 |
| cert_serial | text | NULL | |
| cert_expires_at | timestamptz | NULL | |
| hello_public_key | bytea | NULL | Windows Hello 公钥（V1） |
| local_key_nonce | bytea | NULL | DPAPI/libsecret 派生用 |

> 明文密码任何时刻都不落库；下发走 TLS + 签名。

### 2.4 binding_codes — 绑定码

| 列 | 类型 | 约束 | 说明 |
|---|---|---|---|
| id | uuid | PK | |
| owner_id | uuid | FK→accounts, NOT NULL | |
| code_hash | text | NOT NULL UNIQUE | 绑定码哈希（类似令牌） |
| display_name | text | NOT NULL | |
| platform | text | NOT NULL | |
| expires_at | timestamptz | NOT NULL | TTL 10 分钟 |
| used_at | timestamptz | NULL | 一次性 |
| device_id | uuid | NULL FK→devices | 绑定后回填 |

### 2.5 policies — 策略（版本化）

| 列 | 类型 | 约束 | 说明 |
|---|---|---|---|
| id | uuid | PK | |
| owner_id | uuid | FK→accounts, NOT NULL | |
| scope | text | NOT NULL CHECK IN ('global','device') | |
| device_id | uuid | NULL FK→devices | scope=device 时必填 |
| version | integer | NOT NULL | 每个 scope 内递增 |
| payload | jsonb | NOT NULL | TimeWindow[] + dailyQuotaMinutes + exemptions |
| signature | text | NOT NULL | 家长会话签名 |
| signed_at | timestamptz | NOT NULL | |
| created_at | timestamptz | NOT NULL | |

唯一约束：`(owner_id, scope, coalesce(device_id, zero-uuid), version)`。
查询最新：`ORDER BY version DESC LIMIT 1`。

### 2.6 limit_modes — 限时模式

| 列 | 类型 | 约束 | 说明 |
|---|---|---|---|
| owner_id | uuid | PK, FK→accounts | |
| mode | text | NOT NULL DEFAULT 'per_device' | per_device/global |
| updated_at | timestamptz | NOT NULL | |

### 2.7 sessions — 会话

| 列 | 类型 | 约束 | 说明 |
|---|---|---|---|
| id | uuid | PK | |
| account_id | uuid | FK→accounts, NOT NULL | |
| refresh_token_hash | text | NOT NULL UNIQUE | |
| totp_pending | boolean | NOT NULL DEFAULT false | 待二步验证 |
| challenge_id | text | NULL | |
| expires_at | timestamptz | NOT NULL | |
| revoked_at | timestamptz | NULL | |
| created_at | timestamptz | NOT NULL | |

### 2.8 commands — 指令（审计与离线补发）

| 列 | 类型 | 约束 | 说明 |
|---|---|---|---|
| id | uuid | PK | |
| device_id | uuid | FK→devices, NOT NULL | |
| issued_by | uuid | FK→accounts, NOT NULL | |
| type | text | NOT NULL | remote_unlock / lock / policy_update / password_set |
| payload | jsonb | NOT NULL | |
| signature | text | NOT NULL | |
| status | text | NOT NULL DEFAULT 'pending' | pending/accepted/rejected/expired |
| ack_at | timestamptz | NULL | |
| created_at | timestamptz | NOT NULL | |

### 2.9 audit_events — 审计（按月分区）

| 列 | 类型 | 约束 | 说明 |
|---|---|---|---|
| id | uuid | PK | |
| owner_id | uuid | FK→accounts, NOT NULL | |
| device_id | uuid | NULL FK→devices | |
| event_type | text | NOT NULL | 见 ws-protocol 第 4.3 节 |
| actor | text | NOT NULL | parent/child/system |
| detail | jsonb | NOT NULL DEFAULT '{}' | |
| occurred_at | timestamptz | NOT NULL | 分区键 |
| created_at | timestamptz | NOT NULL | |

索引：`(owner_id, occurred_at DESC)`、`(device_id, occurred_at DESC)`、`(event_type, occurred_at DESC)`。

### 2.10 usage_daily — 每日使用时长（报表源）

| 列 | 类型 | 约束 | 说明 |
|---|---|---|---|
| device_id | uuid | FK→devices, NOT NULL | |
| date | date | NOT NULL | 设备本地日期 |
| locked_minutes | integer | NOT NULL DEFAULT 0 | |
| unlocked_minutes | integer | NOT NULL DEFAULT 0 | |
| quota_minutes | integer | NOT NULL DEFAULT 0 | 当日配额快照 |
| updated_at | timestamptz | NOT NULL | |

PK：`(device_id, date)`。

## 3. 数据留存与合规

- 审计事件保留 12 个月，按月分区便于归档/删除。
- 会话过期 30 天后可清理。
- 绑定码过期 24 小时后清理。
- 所有时间字段存 UTC（timestamptz）；设备本地日期在 `usage_daily.date` 单独记录。

## 4. 迁移脚本

- `src/backend/db/migrations/0001_initial.sql`：建表、约束、索引、初始分区。
- 迁移工具：Phase 1 引入 EF Core Migrations 时对齐本模型；V1 先用 SQL 脚本。
