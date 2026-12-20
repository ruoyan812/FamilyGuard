-- T1.4 session signing key + T2 device columns alignment.
-- 0001_initial.sql already created devices/device_secrets/binding_codes tables;
-- this migration adds the signing_key column introduced in T1.4.

BEGIN;

ALTER TABLE sessions ADD COLUMN IF NOT EXISTS signing_key bytea;

COMMIT;
