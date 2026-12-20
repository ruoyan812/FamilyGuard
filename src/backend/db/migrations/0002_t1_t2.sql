-- T1.2/T1.4 session columns alignment.
-- 0001_initial.sql created devices/device_secrets/binding_codes tables;
-- this migration adds columns introduced during T1 that were not in the initial schema.

BEGIN;

ALTER TABLE sessions ADD COLUMN IF NOT EXISTS signing_key bytea;
ALTER TABLE sessions ADD COLUMN IF NOT EXISTS challenge_expires_at timestamptz;

COMMIT;
