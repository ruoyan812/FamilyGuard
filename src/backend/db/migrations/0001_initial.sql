-- FamilyGuard initial schema (PostgreSQL 16)
-- T0.4 core data model. See contracts/data-model.md.

BEGIN;

CREATE EXTENSION IF NOT EXISTS "pgcrypto";     -- gen_random_uuid()
CREATE EXTENSION IF NOT EXISTS "citext";       -- case-insensitive email

-- ---------------------------------------------------------------- accounts
CREATE TABLE accounts (
    id                  uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    email               citext      NOT NULL UNIQUE,
    password_hash       text        NOT NULL,
    totp_secret         bytea,
    totp_enabled        boolean     NOT NULL DEFAULT false,
    recovery_codes      jsonb       NOT NULL DEFAULT '[]'::jsonb,
    failed_login_count  integer     NOT NULL DEFAULT 0,
    locked_until        timestamptz,
    role                text        NOT NULL DEFAULT 'parent',
    created_at          timestamptz NOT NULL DEFAULT now(),
    updated_at          timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT chk_accounts_role CHECK (role IN ('parent'))
);

-- ---------------------------------------------------------------- devices
CREATE TABLE devices (
    id            uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    owner_id      uuid        NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
    display_name  text        NOT NULL,
    platform      text        NOT NULL,
    status        text        NOT NULL DEFAULT 'pending',
    last_seen_at  timestamptz,
    agent_version text,
    created_at    timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT chk_devices_platform CHECK (platform IN ('windows', 'linux')),
    CONSTRAINT chk_devices_status CHECK (status IN ('pending', 'active', 'revoked'))
);
CREATE INDEX idx_devices_owner ON devices(owner_id);

-- ---------------------------------------------------------- device_secrets
CREATE TABLE device_secrets (
    device_id          uuid        PRIMARY KEY REFERENCES devices(id) ON DELETE CASCADE,
    password_hash      text,
    password_updated_at timestamptz,
    cert_fingerprint   text,
    cert_serial        text,
    cert_expires_at    timestamptz,
    hello_public_key   bytea,
    local_key_nonce    bytea
);

-- ----------------------------------------------------------- binding_codes
CREATE TABLE binding_codes (
    id           uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    owner_id     uuid        NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
    code_hash    text        NOT NULL UNIQUE,
    display_name text        NOT NULL,
    platform     text        NOT NULL,
    expires_at   timestamptz NOT NULL,
    used_at      timestamptz,
    device_id    uuid        REFERENCES devices(id) ON DELETE SET NULL,
    created_at   timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT chk_binding_platform CHECK (platform IN ('windows', 'linux'))
);
CREATE INDEX idx_binding_owner ON binding_codes(owner_id);

-- ---------------------------------------------------------------- policies
CREATE TABLE policies (
    id         uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    owner_id   uuid        NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
    scope      text        NOT NULL,
    device_id  uuid        REFERENCES devices(id) ON DELETE CASCADE,
    version    integer     NOT NULL,
    payload    jsonb       NOT NULL,
    signature  text        NOT NULL,
    signed_at  timestamptz NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT chk_policies_scope CHECK (scope IN ('global', 'device')),
    CONSTRAINT chk_policies_scope_device CHECK (scope <> 'device' OR device_id IS NOT NULL)
);
CREATE UNIQUE INDEX uq_policies_version
    ON policies(owner_id, scope, COALESCE(device_id, '00000000-0000-0000-0000-000000000000'::uuid), version);
CREATE INDEX idx_policies_latest
    ON policies(owner_id, scope, device_id, version DESC);

-- -------------------------------------------------------------- limit_modes
CREATE TABLE limit_modes (
    owner_id   uuid        PRIMARY KEY REFERENCES accounts(id) ON DELETE CASCADE,
    mode       text        NOT NULL DEFAULT 'per_device',
    updated_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT chk_limit_mode CHECK (mode IN ('per_device', 'global'))
);

-- ---------------------------------------------------------------- sessions
CREATE TABLE sessions (
    id                uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    account_id        uuid        NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
    refresh_token_hash text       UNIQUE,  -- challenge 阶段为 null，验证通过后才写入
    totp_pending      boolean     NOT NULL DEFAULT false,
    challenge_id      text,
    expires_at        timestamptz NOT NULL,
    revoked_at        timestamptz,
    created_at        timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX idx_sessions_account ON sessions(account_id);

-- ---------------------------------------------------------------- commands
CREATE TABLE commands (
    id         uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    device_id  uuid        NOT NULL REFERENCES devices(id) ON DELETE CASCADE,
    issued_by  uuid        NOT NULL REFERENCES accounts(id),
    type       text        NOT NULL,
    payload    jsonb       NOT NULL,
    signature  text        NOT NULL,
    status     text        NOT NULL DEFAULT 'pending',
    ack_at     timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT chk_command_type CHECK (type IN ('remote_unlock', 'lock', 'policy_update', 'password_set')),
    CONSTRAINT chk_command_status CHECK (status IN ('pending', 'accepted', 'rejected', 'expired'))
);
CREATE INDEX idx_commands_device ON commands(device_id, created_at DESC);

-- ------------------------------------------------------------ audit_events
-- Partitioned by month on occurred_at.
CREATE TABLE audit_events (
    id          uuid        DEFAULT gen_random_uuid(),
    owner_id    uuid        NOT NULL REFERENCES accounts(id),
    device_id   uuid        REFERENCES devices(id) ON DELETE SET NULL,
    event_type  text        NOT NULL,
    actor       text        NOT NULL,
    detail      jsonb       NOT NULL DEFAULT '{}'::jsonb,
    occurred_at timestamptz NOT NULL,
    created_at  timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (id, occurred_at)
) PARTITION BY RANGE (occurred_at);

-- Initial partitions: 2026-12 and 2027-01. Add monthly via maintenance job.
CREATE TABLE audit_events_2026_12 PARTITION OF audit_events
    FOR VALUES FROM ('2026-12-01T00:00:00Z') TO ('2027-01-01T00:00:00Z');
CREATE TABLE audit_events_2027_01 PARTITION OF audit_events
    FOR VALUES FROM ('2027-01-01T00:00:00Z') TO ('2027-02-01T00:00:00Z');

CREATE INDEX idx_audit_owner_time ON audit_events(owner_id, occurred_at DESC);
CREATE INDEX idx_audit_device_time ON audit_events(device_id, occurred_at DESC);
CREATE INDEX idx_audit_type_time ON audit_events(event_type, occurred_at DESC);

-- -------------------------------------------------------------- usage_daily
CREATE TABLE usage_daily (
    device_id       uuid    NOT NULL REFERENCES devices(id) ON DELETE CASCADE,
    date            date    NOT NULL,
    locked_minutes  integer NOT NULL DEFAULT 0,
    unlocked_minutes integer NOT NULL DEFAULT 0,
    quota_minutes   integer NOT NULL DEFAULT 0,
    updated_at      timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (device_id, date)
);

COMMIT;
