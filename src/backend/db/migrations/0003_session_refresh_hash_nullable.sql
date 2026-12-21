-- 修复登录 challenge 阶段 session 的 refresh_token_hash 唯一约束冲突。
-- LoginAsync 创建的 session 在 TOTP 验证前没有 refresh token，应允许多个 null；
-- 旧版本写入空字符串，第二次登录即违反唯一约束（23505）。
-- 注意：/docker-entrypoint-initdb.d 仅在空数据卷时执行，已有库需手动执行本脚本。

BEGIN;

-- 必须先放开 NOT NULL，再把历史空字符串改成 null；
-- 否则 UPDATE 会先触发 23502（null value violates not-null constraint）。
ALTER TABLE sessions ALTER COLUMN refresh_token_hash DROP NOT NULL;

-- 历史脏数据：把空字符串统一改成 null（null 不参与唯一约束）
UPDATE sessions SET refresh_token_hash = NULL WHERE refresh_token_hash = '';

COMMIT;
