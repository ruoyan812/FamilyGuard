--
-- PostgreSQL database dump
--

\restrict GJNFVpam9XKjP0rpGeLwXkeP4e5LaeNjUE113Y2hKcZNFyfOyr26yArzdT5cfyL

-- Dumped from database version 16.16
-- Dumped by pg_dump version 16.16

SET statement_timeout = 0;
SET lock_timeout = 0;
SET idle_in_transaction_session_timeout = 0;
SET client_encoding = 'UTF8';
SET standard_conforming_strings = on;
SELECT pg_catalog.set_config('search_path', '', false);
SET check_function_bodies = false;
SET xmloption = content;
SET client_min_messages = warning;
SET row_security = off;

ALTER TABLE IF EXISTS ONLY public.usage_daily DROP CONSTRAINT IF EXISTS usage_daily_device_id_fkey;
ALTER TABLE IF EXISTS ONLY public.sessions DROP CONSTRAINT IF EXISTS sessions_account_id_fkey;
ALTER TABLE IF EXISTS ONLY public.policies DROP CONSTRAINT IF EXISTS policies_owner_id_fkey;
ALTER TABLE IF EXISTS ONLY public.policies DROP CONSTRAINT IF EXISTS policies_device_id_fkey;
ALTER TABLE IF EXISTS ONLY public.limit_modes DROP CONSTRAINT IF EXISTS limit_modes_owner_id_fkey;
ALTER TABLE IF EXISTS ONLY public.devices DROP CONSTRAINT IF EXISTS devices_owner_id_fkey;
ALTER TABLE IF EXISTS ONLY public.device_secrets DROP CONSTRAINT IF EXISTS device_secrets_device_id_fkey;
ALTER TABLE IF EXISTS ONLY public.commands DROP CONSTRAINT IF EXISTS commands_issued_by_fkey;
ALTER TABLE IF EXISTS ONLY public.commands DROP CONSTRAINT IF EXISTS commands_device_id_fkey;
ALTER TABLE IF EXISTS ONLY public.binding_codes DROP CONSTRAINT IF EXISTS binding_codes_owner_id_fkey;
ALTER TABLE IF EXISTS ONLY public.binding_codes DROP CONSTRAINT IF EXISTS binding_codes_device_id_fkey;
ALTER TABLE IF EXISTS public.audit_events DROP CONSTRAINT IF EXISTS audit_events_owner_id_fkey;
ALTER TABLE IF EXISTS public.audit_events DROP CONSTRAINT IF EXISTS audit_events_device_id_fkey;
DROP INDEX IF EXISTS public.uq_policies_version;
DROP INDEX IF EXISTS public.idx_sessions_account;
DROP INDEX IF EXISTS public.idx_policies_latest;
DROP INDEX IF EXISTS public.idx_devices_owner;
DROP INDEX IF EXISTS public.idx_commands_device;
DROP INDEX IF EXISTS public.idx_binding_owner;
DROP INDEX IF EXISTS public.idx_audit_owner_time;
DROP INDEX IF EXISTS public.idx_audit_type_time;
DROP INDEX IF EXISTS public.idx_audit_device_time;
ALTER TABLE IF EXISTS ONLY public.usage_daily DROP CONSTRAINT IF EXISTS usage_daily_pkey;
ALTER TABLE IF EXISTS ONLY public.sessions DROP CONSTRAINT IF EXISTS sessions_refresh_token_hash_key;
ALTER TABLE IF EXISTS ONLY public.sessions DROP CONSTRAINT IF EXISTS sessions_pkey;
ALTER TABLE IF EXISTS ONLY public.policies DROP CONSTRAINT IF EXISTS policies_pkey;
ALTER TABLE IF EXISTS ONLY public.limit_modes DROP CONSTRAINT IF EXISTS limit_modes_pkey;
ALTER TABLE IF EXISTS ONLY public.devices DROP CONSTRAINT IF EXISTS devices_pkey;
ALTER TABLE IF EXISTS ONLY public.device_secrets DROP CONSTRAINT IF EXISTS device_secrets_pkey;
ALTER TABLE IF EXISTS ONLY public.commands DROP CONSTRAINT IF EXISTS commands_pkey;
ALTER TABLE IF EXISTS ONLY public.binding_codes DROP CONSTRAINT IF EXISTS binding_codes_pkey;
ALTER TABLE IF EXISTS ONLY public.binding_codes DROP CONSTRAINT IF EXISTS binding_codes_code_hash_key;
ALTER TABLE IF EXISTS ONLY public.audit_events_2027_01 DROP CONSTRAINT IF EXISTS audit_events_2027_01_pkey;
ALTER TABLE IF EXISTS ONLY public.audit_events_2026_12 DROP CONSTRAINT IF EXISTS audit_events_2026_12_pkey;
ALTER TABLE IF EXISTS ONLY public.audit_events DROP CONSTRAINT IF EXISTS audit_events_pkey;
ALTER TABLE IF EXISTS ONLY public.accounts DROP CONSTRAINT IF EXISTS accounts_pkey;
ALTER TABLE IF EXISTS ONLY public.accounts DROP CONSTRAINT IF EXISTS accounts_email_key;
DROP TABLE IF EXISTS public.usage_daily;
DROP TABLE IF EXISTS public.sessions;
DROP TABLE IF EXISTS public.policies;
DROP TABLE IF EXISTS public.limit_modes;
DROP TABLE IF EXISTS public.devices;
DROP TABLE IF EXISTS public.device_secrets;
DROP TABLE IF EXISTS public.commands;
DROP TABLE IF EXISTS public.binding_codes;
DROP TABLE IF EXISTS public.audit_events_2027_01;
DROP TABLE IF EXISTS public.audit_events_2026_12;
DROP TABLE IF EXISTS public.audit_events;
DROP TABLE IF EXISTS public.accounts;
DROP EXTENSION IF EXISTS pgcrypto;
DROP EXTENSION IF EXISTS citext;
--
-- Name: citext; Type: EXTENSION; Schema: -; Owner: -
--

CREATE EXTENSION IF NOT EXISTS citext WITH SCHEMA public;


--
-- Name: EXTENSION citext; Type: COMMENT; Schema: -; Owner: 
--

COMMENT ON EXTENSION citext IS 'data type for case-insensitive character strings';


--
-- Name: pgcrypto; Type: EXTENSION; Schema: -; Owner: -
--

CREATE EXTENSION IF NOT EXISTS pgcrypto WITH SCHEMA public;


--
-- Name: EXTENSION pgcrypto; Type: COMMENT; Schema: -; Owner: 
--

COMMENT ON EXTENSION pgcrypto IS 'cryptographic functions';


SET default_tablespace = '';

SET default_table_access_method = heap;

--
-- Name: accounts; Type: TABLE; Schema: public; Owner: fg
--

CREATE TABLE public.accounts (
    id uuid DEFAULT gen_random_uuid() NOT NULL,
    email public.citext NOT NULL,
    password_hash text NOT NULL,
    totp_secret bytea,
    totp_enabled boolean DEFAULT false NOT NULL,
    recovery_codes jsonb DEFAULT '[]'::jsonb NOT NULL,
    failed_login_count integer DEFAULT 0 NOT NULL,
    locked_until timestamp with time zone,
    role text DEFAULT 'parent'::text NOT NULL,
    created_at timestamp with time zone DEFAULT now() NOT NULL,
    updated_at timestamp with time zone DEFAULT now() NOT NULL,
    CONSTRAINT chk_accounts_role CHECK ((role = 'parent'::text))
);


ALTER TABLE public.accounts OWNER TO fg;

--
-- Name: audit_events; Type: TABLE; Schema: public; Owner: fg
--

CREATE TABLE public.audit_events (
    id uuid DEFAULT gen_random_uuid() NOT NULL,
    owner_id uuid NOT NULL,
    device_id uuid,
    event_type text NOT NULL,
    actor text NOT NULL,
    detail jsonb DEFAULT '{}'::jsonb NOT NULL,
    occurred_at timestamp with time zone NOT NULL,
    created_at timestamp with time zone DEFAULT now() NOT NULL
)
PARTITION BY RANGE (occurred_at);


ALTER TABLE public.audit_events OWNER TO fg;

--
-- Name: audit_events_2026_12; Type: TABLE; Schema: public; Owner: fg
--

CREATE TABLE public.audit_events_2026_12 (
    id uuid DEFAULT gen_random_uuid() NOT NULL,
    owner_id uuid NOT NULL,
    device_id uuid,
    event_type text NOT NULL,
    actor text NOT NULL,
    detail jsonb DEFAULT '{}'::jsonb NOT NULL,
    occurred_at timestamp with time zone NOT NULL,
    created_at timestamp with time zone DEFAULT now() NOT NULL
);


ALTER TABLE public.audit_events_2026_12 OWNER TO fg;

--
-- Name: audit_events_2027_01; Type: TABLE; Schema: public; Owner: fg
--

CREATE TABLE public.audit_events_2027_01 (
    id uuid DEFAULT gen_random_uuid() NOT NULL,
    owner_id uuid NOT NULL,
    device_id uuid,
    event_type text NOT NULL,
    actor text NOT NULL,
    detail jsonb DEFAULT '{}'::jsonb NOT NULL,
    occurred_at timestamp with time zone NOT NULL,
    created_at timestamp with time zone DEFAULT now() NOT NULL
);


ALTER TABLE public.audit_events_2027_01 OWNER TO fg;

--
-- Name: binding_codes; Type: TABLE; Schema: public; Owner: fg
--

CREATE TABLE public.binding_codes (
    id uuid DEFAULT gen_random_uuid() NOT NULL,
    owner_id uuid NOT NULL,
    code_hash text NOT NULL,
    display_name text NOT NULL,
    platform text NOT NULL,
    expires_at timestamp with time zone NOT NULL,
    used_at timestamp with time zone,
    device_id uuid,
    created_at timestamp with time zone DEFAULT now() NOT NULL,
    CONSTRAINT chk_binding_platform CHECK ((platform = ANY (ARRAY['windows'::text, 'linux'::text])))
);


ALTER TABLE public.binding_codes OWNER TO fg;

--
-- Name: commands; Type: TABLE; Schema: public; Owner: fg
--

CREATE TABLE public.commands (
    id uuid DEFAULT gen_random_uuid() NOT NULL,
    device_id uuid NOT NULL,
    issued_by uuid NOT NULL,
    type text NOT NULL,
    payload jsonb NOT NULL,
    signature text NOT NULL,
    status text DEFAULT 'pending'::text NOT NULL,
    ack_at timestamp with time zone,
    created_at timestamp with time zone DEFAULT now() NOT NULL,
    CONSTRAINT chk_command_status CHECK ((status = ANY (ARRAY['pending'::text, 'accepted'::text, 'rejected'::text, 'expired'::text]))),
    CONSTRAINT chk_command_type CHECK ((type = ANY (ARRAY['remote_unlock'::text, 'lock'::text, 'policy_update'::text, 'password_set'::text])))
);


ALTER TABLE public.commands OWNER TO fg;

--
-- Name: device_secrets; Type: TABLE; Schema: public; Owner: fg
--

CREATE TABLE public.device_secrets (
    device_id uuid NOT NULL,
    password_hash text,
    password_updated_at timestamp with time zone,
    cert_fingerprint text,
    cert_serial text,
    cert_expires_at timestamp with time zone,
    hello_public_key bytea,
    local_key_nonce bytea
);


ALTER TABLE public.device_secrets OWNER TO fg;

--
-- Name: devices; Type: TABLE; Schema: public; Owner: fg
--

CREATE TABLE public.devices (
    id uuid DEFAULT gen_random_uuid() NOT NULL,
    owner_id uuid NOT NULL,
    display_name text NOT NULL,
    platform text NOT NULL,
    status text DEFAULT 'pending'::text NOT NULL,
    last_seen_at timestamp with time zone,
    agent_version text,
    created_at timestamp with time zone DEFAULT now() NOT NULL,
    CONSTRAINT chk_devices_platform CHECK ((platform = ANY (ARRAY['windows'::text, 'linux'::text]))),
    CONSTRAINT chk_devices_status CHECK ((status = ANY (ARRAY['pending'::text, 'active'::text, 'revoked'::text])))
);


ALTER TABLE public.devices OWNER TO fg;

--
-- Name: limit_modes; Type: TABLE; Schema: public; Owner: fg
--

CREATE TABLE public.limit_modes (
    owner_id uuid NOT NULL,
    mode text DEFAULT 'per_device'::text NOT NULL,
    updated_at timestamp with time zone DEFAULT now() NOT NULL,
    CONSTRAINT chk_limit_mode CHECK ((mode = ANY (ARRAY['per_device'::text, 'global'::text])))
);


ALTER TABLE public.limit_modes OWNER TO fg;

--
-- Name: policies; Type: TABLE; Schema: public; Owner: fg
--

CREATE TABLE public.policies (
    id uuid DEFAULT gen_random_uuid() NOT NULL,
    owner_id uuid NOT NULL,
    scope text NOT NULL,
    device_id uuid,
    version integer NOT NULL,
    payload jsonb NOT NULL,
    signature text NOT NULL,
    signed_at timestamp with time zone NOT NULL,
    created_at timestamp with time zone DEFAULT now() NOT NULL,
    CONSTRAINT chk_policies_scope CHECK ((scope = ANY (ARRAY['global'::text, 'device'::text]))),
    CONSTRAINT chk_policies_scope_device CHECK (((scope <> 'device'::text) OR (device_id IS NOT NULL)))
);


ALTER TABLE public.policies OWNER TO fg;

--
-- Name: sessions; Type: TABLE; Schema: public; Owner: fg
--

CREATE TABLE public.sessions (
    id uuid DEFAULT gen_random_uuid() NOT NULL,
    account_id uuid NOT NULL,
    refresh_token_hash text,
    totp_pending boolean DEFAULT false NOT NULL,
    challenge_id text,
    expires_at timestamp with time zone NOT NULL,
    revoked_at timestamp with time zone,
    created_at timestamp with time zone DEFAULT now() NOT NULL,
    signing_key bytea,
    challenge_expires_at timestamp with time zone
);


ALTER TABLE public.sessions OWNER TO fg;

--
-- Name: usage_daily; Type: TABLE; Schema: public; Owner: fg
--

CREATE TABLE public.usage_daily (
    device_id uuid NOT NULL,
    date date NOT NULL,
    locked_minutes integer DEFAULT 0 NOT NULL,
    unlocked_minutes integer DEFAULT 0 NOT NULL,
    quota_minutes integer DEFAULT 0 NOT NULL,
    updated_at timestamp with time zone DEFAULT now() NOT NULL
);


ALTER TABLE public.usage_daily OWNER TO fg;

--
-- Name: audit_events_2026_12; Type: TABLE ATTACH; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.audit_events ATTACH PARTITION public.audit_events_2026_12 FOR VALUES FROM ('2026-12-01 00:00:00+00') TO ('2027-01-01 00:00:00+00');


--
-- Name: audit_events_2027_01; Type: TABLE ATTACH; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.audit_events ATTACH PARTITION public.audit_events_2027_01 FOR VALUES FROM ('2027-01-01 00:00:00+00') TO ('2027-02-01 00:00:00+00');


--
-- Data for Name: accounts; Type: TABLE DATA; Schema: public; Owner: fg
--

COPY public.accounts (id, email, password_hash, totp_secret, totp_enabled, recovery_codes, failed_login_count, locked_until, role, created_at, updated_at) FROM stdin;
1e01c087-c5c7-4864-b441-dae0e165a022	gunmu@gunmu.org	$argon2id$v=19$m=65536,t=3,p=4$NEduz7fun6qklG80wNrZAg$API1Eg5MrCHhgOIsphfpWJiqz4HglLYtu9hd33CqI_Q	\\xd754b6a56eaeebc4ab6b338704b6e56fab640cd3e8cf47bb7611d5ebecf3d9dc635fd39b616f7954ad2f1f84951394436d37b4923c0543fae3b2967d	f	["$argon2id$v=19$m=65536,t=3,p=4$9-OWye4qgSUdq6f4TkRcCA$CCQxP7X_nEgsgxX-KQ70FBA_yWPXBO070vlAeKQdMcM", "$argon2id$v=19$m=65536,t=3,p=4$_IuRlTdrcAZIuIsV4X_b9w$TKIMQDmDnOE99jGhQd-nbVt7Br22F9cds8kJlHHRI0c", "$argon2id$v=19$m=65536,t=3,p=4$7rD8mPK6CpU-XTuWxhtVUA$2v691NOtOhoqZ-xgYDAGk_dhnRIRpQ8YmRZX8l9tfa0", "$argon2id$v=19$m=65536,t=3,p=4$MxicpJf2-KB707scNy3sYg$2QpbF4n75KeV7sk6xcrXi8T5Hya48H1119ZrUDEXGPs", "$argon2id$v=19$m=65536,t=3,p=4$aLsQvRc_PafB5d8T8ihgvg$grXOLYN0eRqmlBtFhOx1QgPul674AApGCkXjTJqLqgk", "$argon2id$v=19$m=65536,t=3,p=4$EHAfcWxfGrg2mzfMY6V1Xg$s6ODzKZ_Fh1VSH0CyWDwvJjwaJ_VyRW43UxAj8llFMc", "$argon2id$v=19$m=65536,t=3,p=4$oUGLLwxSbic9vpdIPpj-fg$4MsKFHzn_9onUuljxEcIPav0n7RXOl3D-7dsVuMiKwI", "$argon2id$v=19$m=65536,t=3,p=4$zOcK9OF3a9f33xm80LPNWA$IlwInXkC2GWf_IYodjTP4KoCTBl-2-r1uSBg8iMCaQo", "$argon2id$v=19$m=65536,t=3,p=4$CxPCtoyB7bgGaZm4Za8BwA$_rg9jfOAWo-OOKPLwj8YgRA-0y-szU10brQatUggRWY", "$argon2id$v=19$m=65536,t=3,p=4$K_YMN5uHgCqxyzZO6hFcPQ$JMhKF2NBHV771v9nAG_XLyixx_iXYYM1WXkN9YtcYZA"]	0	\N	parent	2026-12-21 12:37:41.251148+00	2026-12-21 12:37:41.251148+00
25d06899-ec5e-454a-a977-2470a05ecf4e	2316574928@qq.com	$argon2id$v=19$m=65536,t=3,p=4$IaRdnwiQfaDmn1CYgclNHg$ee5cW6OGhD6mMCGbCwrboR68pDvvgz1sUuRB02hE7gA	\\xcb87cfd245b42153264cfc8f8baabeaeaf9db4eda9f8ff9ac8215dea9c3423680431fc23a7ff8972b720e014b82c068cd44e1d9a75956b5059c57624	t	["$argon2id$v=19$m=65536,t=3,p=4$dxEYUpzhepncznIkqS-V2A$7i_Eo_6vwjYON2RsyUvxBl-EA11OH0OvnHc1pHYz7GQ", "$argon2id$v=19$m=65536,t=3,p=4$Or3lEgg14GIpy3W87fZmng$kZ_xT8u4CW_V20P8S6CT89TM9eH0c7BRiSPSZgfi8oI", "$argon2id$v=19$m=65536,t=3,p=4$Po166amg0wLXJh9m1pvBXA$EfsrV_1rgm6ngrH2DPL2RHUgHotG-7gtUAHpkpHuby4", "$argon2id$v=19$m=65536,t=3,p=4$ou5A91QRwhxae51DkPk--g$o6qFZ99BHFo6MdyIIxafud5oJojV3lpYFp0nsPZRwu8", "$argon2id$v=19$m=65536,t=3,p=4$_w-kW94M0umEwerX3ZYnRQ$OMOgFlh4mxU6MTU9OfhZl923l4MisS8qPJm6Ak_w8Bo", "$argon2id$v=19$m=65536,t=3,p=4$ZUWc88sPsyNXth0-714XFg$n_0Dd1rhUIotmVG5hpYA1A8Iik8SR2KVdbm2FmdTZHg", "$argon2id$v=19$m=65536,t=3,p=4$IrVZMAlmEf2r6LOvvRaKFg$i6HHdYnbhKses4vkzysAFCPFc77YibvGPUUew28KtsQ", "$argon2id$v=19$m=65536,t=3,p=4$5BJ6knyJ1HPM8TtWR_RRvw$BG39ls1rJVTOUarxW28vVQsPtTq21ejvdtMSSintfLA", "$argon2id$v=19$m=65536,t=3,p=4$ktYUZX1vf3NEyAvKywZZfA$1eyz07osvHIDpS-mSHl789GJeEFxOghV8m68VrrGIB0", "$argon2id$v=19$m=65536,t=3,p=4$zHyCIrFk2LRMbQ4Y2u2P3Q$QKj6DY3dG25Ok6S7EdmB3A85tS7QVFiw2fZOwCZ8f60"]	0	\N	parent	2026-12-21 11:43:03.654131+00	2026-12-21 14:36:44.907082+00
3cbd281b-da24-4134-869c-898c7542130e	test@test.con	$argon2id$v=19$m=65536,t=3,p=4$PSjw4ZmVpTWx3qmj0UGeqw$7EYMgvTltnSF0von2yRByhs3ewwyzQiGt9BKTVYAs2Y	\\xfdfefaede3f8e3a985faf1b846158652829335405ad2335d0937ca44061736f12f1afe99ec59b00eb5156558efcaa65b0dc5ae4d977855e2c18ab899	f	["$argon2id$v=19$m=65536,t=3,p=4$_hEeeuKFKSZ01sExOp0ZxQ$vqOzOEXwvT-SeGWhdmTkZZ7qBtsxAuaAIeWgNTbW_GA", "$argon2id$v=19$m=65536,t=3,p=4$uMYxNr9w_t0PQHcRNKdwog$nbTyKW3lJzv79oYl7VPGUjhXkH4-9wnAuDoADbLIAIg", "$argon2id$v=19$m=65536,t=3,p=4$YcPjqGLeNOci-aYxGMasqQ$sRtCBbNh0zS4PJpOoWCHC7Vno9HD9v4swuWzPPPsrrs", "$argon2id$v=19$m=65536,t=3,p=4$3MnRYmkeFS9ZslrWInI1Jw$lAAiyjsK0swcLxq0nSPkVBByHAtrvtzk2XHCm-Qx2Is", "$argon2id$v=19$m=65536,t=3,p=4$e52b-R7SXuhyOl0CFQxMDA$OspFZ2K0UOVGPfOq8zrG_JD3UsG89XJuVnDNmVO60X4", "$argon2id$v=19$m=65536,t=3,p=4$Xjho_Z_K0qYzb9s-0cnTuw$kU8ChOJzbOgKdrBYzcbHzLiYzmira0BH_3dCo9R9QWU", "$argon2id$v=19$m=65536,t=3,p=4$XBDPR3Rjt8Ndxwb1zAZ3iA$cRumoXwOYSE0vqpv6ZCekN9tCLuBXrEtJDlmipsqnjE", "$argon2id$v=19$m=65536,t=3,p=4$1DSxUxwUHtkpq0GUd0BX2w$zDgJhQe2h4J_Jov0HU88KZ44nziUxFXqzHx4EXD7Tr0", "$argon2id$v=19$m=65536,t=3,p=4$Df7QgyS0EDkBdhUiH3Mi0g$Z7a70gEpuCJFlae4MzUi9JdggZZxDGdtk62mMizNsqI", "$argon2id$v=19$m=65536,t=3,p=4$bvipBiV3OGQRpyt6l88m-A$t9vppsHx5DH1VBYf4ZS1HTn4MBGqRywiJpK1tdDDGls"]	0	\N	parent	2026-12-21 12:03:53.093461+00	2026-12-21 12:04:02.76238+00
0747aed5-247d-4e45-acbb-cebf4b35c413	shabi@gunmu.org	$argon2id$v=19$m=65536,t=3,p=4$QglmaWgmyAbCKN3Wp3_Wxw$VfPopcaXEDAaXAWYnUcxxVXOn7nw2U8wLSmh5gHiAes	\\x9503ff785eaef1f66212550bda9b3bf544f40f72be0a2074dbe455184adb873fcd51d911fd583801607e332e9bfbb2739f6f1ad0bfc78612a73dacef	t	["$argon2id$v=19$m=65536,t=3,p=4$-O8b5s3hjTM-1Ae5D2o9og$lODM8pfgloLsYVOE0Ivd2Tw1oDmjWVfnEjHcIbQzBBM", "$argon2id$v=19$m=65536,t=3,p=4$luPakz_tFYtm5a6i7ffp0Q$za3MOBTwQaX702_zxzEcdTu1Y394vd7CVBGoc1538J0", "$argon2id$v=19$m=65536,t=3,p=4$zyxTUL7MK0yimR554e2B-A$n8qPB4tDGbynOwIqZ8KILOHpL-ETh6A1dpKGK2fBePQ", "$argon2id$v=19$m=65536,t=3,p=4$IdfrwDPn_W7uj2fAy7QAhQ$3lSdQyjt6otNzXwzFZlondJzFWWW4pD2wa-yddzyBHI", "$argon2id$v=19$m=65536,t=3,p=4$7cZQ2Sm3AXJf0Kl_XaWY-Q$MvJ6yN6o95gG4oP0p91fnd5WVcyP1vLe_JVutQn4_vM", "$argon2id$v=19$m=65536,t=3,p=4$YetGQ8ru180uGYeJ745apA$Y84koAQadIGvNd5f5S7rky4QJXTmrcLeq8mRhZepO4Y", "$argon2id$v=19$m=65536,t=3,p=4$4ZsCAEoO1tJwsBFzTeiwHQ$KzgtXTjQyYBpDXozBs4ymGv9yKgL58urth4WBp7rhFo", "$argon2id$v=19$m=65536,t=3,p=4$XBpNf9E4JQZN-YE93u_bVg$3sX59JVHK-WkkU1CwY5_Q5ZhFCJPYoSkTC4L-8OrFF0", "$argon2id$v=19$m=65536,t=3,p=4$lLv2kHK8sfWDGmo9UHj-6g$8D-AnNI4naQ8L32lAGegO9sxF-g82Pk-F1rAYkOlKPI", "$argon2id$v=19$m=65536,t=3,p=4$ZGIRX_7JUevUZXjUL1zr-Q$E24cWT7DU5A5l4nHyXR6pPH5sf42Bl5U30aHYNupxgA"]	0	\N	parent	2026-12-21 12:35:44.945839+00	2026-12-21 12:36:59.350103+00
1b6b5960-a7a1-4df7-b12a-207feccd39f8	gunmu@gunmu.com	$argon2id$v=19$m=65536,t=3,p=4$cXy5DuSTirHppDxtWV2gDw$7k_ugq3dkq6z02ddoKduFqCFyDf2L9epU-rp32cPHyo	\\xb7aa0b717aea982c8746863df59f1620afcad704cf5e58762b7b39497dfd62c457f14f1d8892590a81eef85e3b165ba9ce43ee1bec870f8587cca000	t	["$argon2id$v=19$m=65536,t=3,p=4$MDr66PgOVj1Y9-2U_Egd9Q$e6_WsRnlMjUb_C5cBsr2c2DFxQPdiS7HAmYuet9vgpw", "$argon2id$v=19$m=65536,t=3,p=4$Z24K9HplKu5St6SjFCO--g$HkjOn8iUQx2EDxit3xFLaS7ED32Vbtz-yfVIsPyC4n0", "$argon2id$v=19$m=65536,t=3,p=4$JCi2jZOMTZYn_aoMM8BvvQ$4Vk8aBjgsZMWQWKANZdBzZJgOqijuBKp-qhFFDmn-hk", "$argon2id$v=19$m=65536,t=3,p=4$ED-Rz_RhGCgLBpeLhSruSQ$T209EojoFNQxsR6zZX8chXLoi8f7myhbvnPaTdr53Gw", "$argon2id$v=19$m=65536,t=3,p=4$W5aXfM2jMryiWiMCV_shTA$CvYkmmJ6KTGsXjfAD_VqS_gBlM-IRSrnJj87h9SIhtI", "$argon2id$v=19$m=65536,t=3,p=4$efAD28pluqgKLySl_2oXxw$9Y736VAKsYxOKnblWoyLLS4-x00J4zF7C3JZ_OMAwnY", "$argon2id$v=19$m=65536,t=3,p=4$NCOMFrrBn6fWWYp7ds6E6Q$BXPeU0rt4I_nOZTo6JuJpTRsvGjRbmcn0jKECFcgKHY", "$argon2id$v=19$m=65536,t=3,p=4$LYr7bqNx7iqQoV0POw8RVQ$Jx1dkKMDjCAf5hN9bnIX2xa-xwImEwJ8C-wweGGJY4c", "$argon2id$v=19$m=65536,t=3,p=4$rUsOQN4Mje9KsQ3VPHfojw$3epRycHrkQhLHtC3k3i3LPe-H-Sv5iaIx_oNT2Yz-s0", "$argon2id$v=19$m=65536,t=3,p=4$fOHBwumkzDGKZoO-izNPeQ$zYamyZ1E4YLD-8QKFoBeG-Nd-HdUR-20JQIbvOnviJk"]	0	\N	parent	2026-12-21 12:09:59.923593+00	2026-12-21 13:16:59.287483+00
5287f091-c157-49a1-ac61-729d82114c60	shazi@gunmu.com	$argon2id$v=19$m=65536,t=3,p=4$ifbrYfo15vvWNls6CJRK5g$-JtjK6pGNw78cvadOtAa61JeU3cf9zutRTbOBjIs9kM	\\xd00100b7e60b6e95c85d410aea0f6b06b426544bfbbbb8a7577dff3a9988897c9a682605f933b8485e7bf686a58aad49b635c1fdc267ee610bad19dd	t	["$argon2id$v=19$m=65536,t=3,p=4$Crt259eFtALHllgGLn1ysQ$qEmzZ4UKFCtuPr_8k8B5QlQNyEhoygs2TMWUd1YBXfE", "$argon2id$v=19$m=65536,t=3,p=4$wxiuPTnkxCGMw855wSvvUg$R9ilDUEldObXhjTv5VPuS90rDUgzzNp4_mXfpaLO7kE", "$argon2id$v=19$m=65536,t=3,p=4$lco50dLRKDgL_EMRoaBvWw$r4hRrmLCzqD9rAbQ3BOgUrPJ0bYp6NhSlEDUv2Pgzjo", "$argon2id$v=19$m=65536,t=3,p=4$lJwxLqScyOU26O0DyApfQw$XDbukD6O6NYIzm8rnZS1007nVFDBSOFsHjsmIGh7_RQ", "$argon2id$v=19$m=65536,t=3,p=4$t2wA4SuKJl_sbz0JU3MI-Q$OmKlhcrbjn2_hiZUgh6dkZ0OgNIUzK_Pyg0i8l4pU0g", "$argon2id$v=19$m=65536,t=3,p=4$1Mvi03C4fP2dwHC1-boJJQ$2wghdm1_5aJE6db2_bP55XXSvVjmtuufLzbhqBT5C64", "$argon2id$v=19$m=65536,t=3,p=4$EcaKAXF_RuHg9-quW02E6w$LbXPndvdzA6cAjP8cnWdrmqqe0nTixvcfvQAW8pLEDU", "$argon2id$v=19$m=65536,t=3,p=4$eK3-t3uEnybd7ZnlazzGGQ$gSnhFr_RwdWB1jc9DsSrnJLfskb7543xbDt8sjOmVPI", "$argon2id$v=19$m=65536,t=3,p=4$48YVqu0F9sJVE4KXslF7Pw$TIKpJLKobnIsvNj7RL8i9fg3yahdHFM8V1466fFzaEg", "$argon2id$v=19$m=65536,t=3,p=4$4DfD4KlkDUCRUdX3FCt__w$jfOXv771YPU8fEhjT8Cno59mCjsK6Pxli_jloxj2b6A"]	0	\N	parent	2026-12-21 13:09:31.5682+00	2026-12-21 13:10:09.968332+00
0890e571-1fe0-41f1-bec8-1260eafb4f39	verify-0003-20261221@example.com	$argon2id$v=19$m=65536,t=3,p=4$Q8gddQjyO3_3uumKKuV4Jw$lKrVx4yKBFRrmpru8FF2n_fSn_QKmrj1KVPrKB4b97M	\\x1e28c4121bdf21a42355e61055d524983d6ecc9a99927410c6c9128cc2440cf0701b8ca12be16e966be65c8c261687d1bcab910b7dbd932cea60d5d3	f	["$argon2id$v=19$m=65536,t=3,p=4$ueAOpmQPTP2H4knW8b5UDw$AZH_Yoxz6oWiRZN3Mcp1p0fY4qX2eCy3Qbxi0rKnRcE", "$argon2id$v=19$m=65536,t=3,p=4$Crqq1zCtWHTAAj5wQVRGEQ$3U2FW4Owbm4ISxeHnx4uAigY1MWK9Voa6N9kc4UykZA", "$argon2id$v=19$m=65536,t=3,p=4$T0LIwyVAQYOtKx-MhuOvSg$t5jCi9_WI3nU5yW_Vz1tsOPjJLctZdwo0XoxAyHLkTM", "$argon2id$v=19$m=65536,t=3,p=4$fg9yZaD86W2-muObQjns7w$Hvhkd1sFhKC1XkcMQ_6g_Vj-pM8V1lkMLq1GLGlXC9g", "$argon2id$v=19$m=65536,t=3,p=4$z_4663S2mm2gjuvMIPJSxw$kYUT724hgTIDQs5S10ZIzEqXXo1s5PPsux6_YWAxVx8", "$argon2id$v=19$m=65536,t=3,p=4$HitfpIMGTknHiSgK8ROZBA$JUMo71rFBd5XsPovUzNA27h7jbYq0JMeGQ5CJiFMTgg", "$argon2id$v=19$m=65536,t=3,p=4$FAKdP4FXYiHoANIMEQ94xw$6gXrnKrzZFLSnG1VYJl0-uUI-FbIC98Vd7g78jlztm4", "$argon2id$v=19$m=65536,t=3,p=4$XHhNR5R9zRJOPhlAWNUtaQ$4HB7oRb0fqS8aMsl3nuJBlFBKq1eolqymN7ua8EHCwc", "$argon2id$v=19$m=65536,t=3,p=4$Hv2QXgTZKVmMM-VOTXw1-Q$ktO4suxdyXgVWR7pqydjLv1bSBS1eHJZEoAEzsP-WpI", "$argon2id$v=19$m=65536,t=3,p=4$qE09OtfTyqYrj3rKpCwsVA$H8w92Jklo3xVl4LjxrdBEjzJdaj60enqpvm7mM8I9lg"]	0	\N	parent	2026-12-21 14:37:09.522925+00	2026-12-21 14:37:09.522925+00
\.


--
-- Data for Name: audit_events_2026_12; Type: TABLE DATA; Schema: public; Owner: fg
--

COPY public.audit_events_2026_12 (id, owner_id, device_id, event_type, actor, detail, occurred_at, created_at) FROM stdin;
\.


--
-- Data for Name: audit_events_2027_01; Type: TABLE DATA; Schema: public; Owner: fg
--

COPY public.audit_events_2027_01 (id, owner_id, device_id, event_type, actor, detail, occurred_at, created_at) FROM stdin;
\.


--
-- Data for Name: binding_codes; Type: TABLE DATA; Schema: public; Owner: fg
--

COPY public.binding_codes (id, owner_id, code_hash, display_name, platform, expires_at, used_at, device_id, created_at) FROM stdin;
\.


--
-- Data for Name: commands; Type: TABLE DATA; Schema: public; Owner: fg
--

COPY public.commands (id, device_id, issued_by, type, payload, signature, status, ack_at, created_at) FROM stdin;
\.


--
-- Data for Name: device_secrets; Type: TABLE DATA; Schema: public; Owner: fg
--

COPY public.device_secrets (device_id, password_hash, password_updated_at, cert_fingerprint, cert_serial, cert_expires_at, hello_public_key, local_key_nonce) FROM stdin;
\.


--
-- Data for Name: devices; Type: TABLE DATA; Schema: public; Owner: fg
--

COPY public.devices (id, owner_id, display_name, platform, status, last_seen_at, agent_version, created_at) FROM stdin;
\.


--
-- Data for Name: limit_modes; Type: TABLE DATA; Schema: public; Owner: fg
--

COPY public.limit_modes (owner_id, mode, updated_at) FROM stdin;
5287f091-c157-49a1-ac61-729d82114c60	per_device	2026-12-21 13:10:18.878571+00
25d06899-ec5e-454a-a977-2470a05ecf4e	per_device	2026-12-21 13:57:27.592803+00
\.


--
-- Data for Name: policies; Type: TABLE DATA; Schema: public; Owner: fg
--

COPY public.policies (id, owner_id, scope, device_id, version, payload, signature, signed_at, created_at) FROM stdin;
\.


--
-- Data for Name: sessions; Type: TABLE DATA; Schema: public; Owner: fg
--

COPY public.sessions (id, account_id, refresh_token_hash, totp_pending, challenge_id, expires_at, revoked_at, created_at, signing_key, challenge_expires_at) FROM stdin;
1659b67f-e48e-4f06-8189-5bb26ea8d685	25d06899-ec5e-454a-a977-2470a05ecf4e	VgXnBzuoSEzRyBKpi518EWJhk2onqPvS9Z5QBSC2L6M=	f	\N	2027-01-20 11:43:16.990068+00	2026-12-21 12:02:58.7317+00	2026-12-21 11:43:16.990068+00	\\xe59ea1e907beae20b8d607cb19b4519b8c3cabcc2fbf51e6f2feb2c08fdc71ced7b5951e8d1ce160bb71c29cf77dfce941772d13b2211d9b275deec57058009ca132c8e2ee1396de926584db4a521250bdeb4af8d52d8b97057837d336442e05b57559daeab06963c4818bce114e5343221013ef93d2e18d58f01f5349c15ea5347875e9a042511bfcc990dd7cb91266e894d3d19993273d4397aaff234939004fed9617acf2e4e43eb33ad3029e1ed1a18f9fbb8bc205c7726b9b427bf1f3ac6e0160404c36d961d4ecd10c3cab446f79f7733b	\N
548b145f-6891-43d2-b863-23211b784dd5	3cbd281b-da24-4134-869c-898c7542130e	\N	t	83a016d620b64065a81ee9ee1d80f0ca	2027-01-20 12:04:02.76238+00	\N	2026-12-21 12:04:02.76238+00	\N	2026-12-21 12:09:02.76238+00
2984e4f6-6079-4297-aa4d-2a2de141137c	1b6b5960-a7a1-4df7-b12a-207feccd39f8	K+Dii1kUGXjAqNVDc11fPZW6SB/Cw8aRaCYAe9i1v4o=	f	\N	2027-01-20 12:33:08.208359+00	2026-12-21 12:35:28.726397+00	2026-12-21 12:33:08.208359+00	\\x69d4e06f9dbe955255c1c0256b02328d441a5fc368fe52f8fb0f088ddb5bf7bb919323fe2708566d023e3d7f321f4324a458492fc31a6a2e574ad4cb65cc89231fb75fb203ca6339ce62cc91654f5dbac4a4e0227265611396a8b0cf0a31d31214a560a854a911f67cd950f55d2a25c4278b8d0d38256c1a58b5bca8f13ce3b39d0148bccf0281fe205da2911fdf3ae95911abad940e42c0323bc3c6386ac6df4e75d0b629cd2ed77bac2027fc157348b14c690cfdf15f0775df98fd1a67e5e690f6cbcfb8f04c195d6601011eb660896f70a190	\N
a3fe2c21-0c6b-4cf3-99aa-ca1f77941f73	0747aed5-247d-4e45-acbb-cebf4b35c413	512Fosim321C6CQ/i/9eUri6T1P2T06UUisM3Mxn7Uw=	f	\N	2027-01-20 12:36:46.158481+00	2026-12-21 12:37:02.878714+00	2026-12-21 12:36:46.158481+00	\\x3a3d1b4148eb7633f46edd9eb659b652c06176bdeddb4946672821340e14857539163596ea5747ba35d0588e73ae7a360d0504ddef3828d81dbeeb293eafe425b688e52a3edceb3a21ae9625a176a775fcb3e7593b930e673b62ae9d9ec155fc6dbc1035afe27221db3caeafb9404c016ecbf805e3afb1a3ec242b4aac47fe9c3d0977c52147f3ff6d99386060e3823a798564825c9059dd4a29d7286ca994f80e2a4431a32813264ea80a1c4851beccf6e6f43d321e6872f19aa322c8549f590728ac566daceb798990e45c2fa4850d34376d38	\N
fdaa19f3-a371-4ed5-9727-a1e729d73249	5287f091-c157-49a1-ac61-729d82114c60	/MZ/IFVgYh4N7/6jZhDtqGev/fs35/lTpU1YrL8KPf8=	f	\N	2027-01-20 13:09:57.76233+00	2026-12-21 13:10:21.869127+00	2026-12-21 13:09:57.76233+00	\\x82f42d00dc2ab9ee2a4a9b69165aaa146dd7d7b7360ee9e9bae94bb608d0a235559c6f1b4069b0d723ea4c7a1d581415ee696a82a9049b3753fd4db8553c78b42ff8a5315150646656bfcb0ad619c67311a0d1fe626e9f0fac9ba5002565e16721d323e3feb8e3faeba59bb8b31a9169057f226c6926f782e76cada5645aac7ea085e4fe1c1bd333a188f6e31c6c6b842abe9efe77b7e1b4df1b7481c50770fca74ee8dbc9155fedbcb90e6b86219eb77d05213ddb9c4a40526e8c3b847f1ae2efa2ba14a5180e825b72a534a59b4113238bd48c	\N
1945c5c4-d732-4333-90d5-ad2d459abb98	1b6b5960-a7a1-4df7-b12a-207feccd39f8	\N	t	6968b1b572e14ced8db95bdf3b990499	2027-01-20 13:16:59.287483+00	\N	2026-12-21 13:16:59.287483+00	\N	2026-12-21 13:21:59.287483+00
544a4117-55dc-4d63-8ba0-8a87fe88f90b	25d06899-ec5e-454a-a977-2470a05ecf4e	\N	t	fa523a90c8b548de8922681a424473ca	2027-01-20 13:17:14.968969+00	\N	2026-12-21 13:17:14.968969+00	\N	2026-12-21 13:22:14.968969+00
7e7b6bf8-18fc-44f6-b2cb-ecfde347535b	25d06899-ec5e-454a-a977-2470a05ecf4e	\N	t	ff2c4f0437d640b0b0dd05885de7175b	2027-01-20 13:35:53.968883+00	\N	2026-12-21 13:35:53.968883+00	\N	2026-12-21 13:40:53.968883+00
f71f7f21-01a4-4fc1-9b99-4838a57ffcdb	25d06899-ec5e-454a-a977-2470a05ecf4e	7RgJ1XSPDH2kLhnzZ/TSoqprJWETfQ14baWhAGuFzxk=	f	\N	2027-01-20 13:57:17.449277+00	\N	2026-12-21 13:57:17.449277+00	\\x21d3548c93a504d20c6f4715e8666fc833efbe5b81927ca951a85e9f33c947cfcbc2d4ca6693b0d9206ccc2572045a7c79ab02fe784f68d1bf5fbadf88794beebb2f55b535416f2eecf7b4603438d668d911fd8da372a3615bbf6d2f861f75c4ee457456aca7b2ee81e1e0947144a93dded91ac986e501f30f33fcbf8cd8ab2fc200f0f61a7fc82a50732fab4087d95425096b0beeb1df5671c78ad7c2e01f2bdec6f3ef3eb5689dbe7c06aa66b0717257da353a3a56653a6ea646045adac593a3dd23186f7b02df8286c7bddb7af07352438746	\N
c57ed748-5014-415b-b3ba-8e2e4504631e	25d06899-ec5e-454a-a977-2470a05ecf4e	M5dK7F8roEQUGCHyMQuPfrJ2wRMhS+xPeX54BfSDKIg=	f	\N	2027-01-20 14:36:44.907082+00	\N	2026-12-21 14:36:44.907082+00	\\xdcb6a2dbb08f694d3a3823f6ce6d20b0fe2e7317f9a310860b4407e95089679da478d0d405f38c9f86674847553a5dae072d3d07b4e57ee9f92650c62aeac202228eff738e3c062fd5d89d8d079176bdf62db1a9e0997b3dc0828a62457f36233b2d69765244f3c5e3b790c40a46728ca578b5b109ab08214b688a8eb1756eba3f54e55b66ede4d5d633d1e1a308cb5511bfdbd11affe332e82bf548e1d7bfd311e50e3ee91162188e4f2d45d08d45ccc71c8c1396232e2b29dde7346a944d9e2897d65b037d131f834f16dabf63d2d9fa2d6e63	\N
9a0ce32d-78b0-4fcd-8a47-3b1a29bf64b2	0890e571-1fe0-41f1-bec8-1260eafb4f39	\N	t	08973a437d1b4efda663927e079f49d2	2027-01-20 14:37:09.522925+00	\N	2026-12-21 14:37:09.522925+00	\N	2026-12-21 14:42:09.522925+00
\.


--
-- Data for Name: usage_daily; Type: TABLE DATA; Schema: public; Owner: fg
--

COPY public.usage_daily (device_id, date, locked_minutes, unlocked_minutes, quota_minutes, updated_at) FROM stdin;
\.


--
-- Name: accounts accounts_email_key; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.accounts
    ADD CONSTRAINT accounts_email_key UNIQUE (email);


--
-- Name: accounts accounts_pkey; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.accounts
    ADD CONSTRAINT accounts_pkey PRIMARY KEY (id);


--
-- Name: audit_events audit_events_pkey; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.audit_events
    ADD CONSTRAINT audit_events_pkey PRIMARY KEY (id, occurred_at);


--
-- Name: audit_events_2026_12 audit_events_2026_12_pkey; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.audit_events_2026_12
    ADD CONSTRAINT audit_events_2026_12_pkey PRIMARY KEY (id, occurred_at);


--
-- Name: audit_events_2027_01 audit_events_2027_01_pkey; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.audit_events_2027_01
    ADD CONSTRAINT audit_events_2027_01_pkey PRIMARY KEY (id, occurred_at);


--
-- Name: binding_codes binding_codes_code_hash_key; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.binding_codes
    ADD CONSTRAINT binding_codes_code_hash_key UNIQUE (code_hash);


--
-- Name: binding_codes binding_codes_pkey; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.binding_codes
    ADD CONSTRAINT binding_codes_pkey PRIMARY KEY (id);


--
-- Name: commands commands_pkey; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.commands
    ADD CONSTRAINT commands_pkey PRIMARY KEY (id);


--
-- Name: device_secrets device_secrets_pkey; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.device_secrets
    ADD CONSTRAINT device_secrets_pkey PRIMARY KEY (device_id);


--
-- Name: devices devices_pkey; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.devices
    ADD CONSTRAINT devices_pkey PRIMARY KEY (id);


--
-- Name: limit_modes limit_modes_pkey; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.limit_modes
    ADD CONSTRAINT limit_modes_pkey PRIMARY KEY (owner_id);


--
-- Name: policies policies_pkey; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.policies
    ADD CONSTRAINT policies_pkey PRIMARY KEY (id);


--
-- Name: sessions sessions_pkey; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.sessions
    ADD CONSTRAINT sessions_pkey PRIMARY KEY (id);


--
-- Name: sessions sessions_refresh_token_hash_key; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.sessions
    ADD CONSTRAINT sessions_refresh_token_hash_key UNIQUE (refresh_token_hash);


--
-- Name: usage_daily usage_daily_pkey; Type: CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.usage_daily
    ADD CONSTRAINT usage_daily_pkey PRIMARY KEY (device_id, date);


--
-- Name: idx_audit_device_time; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX idx_audit_device_time ON ONLY public.audit_events USING btree (device_id, occurred_at DESC);


--
-- Name: audit_events_2026_12_device_id_occurred_at_idx; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX audit_events_2026_12_device_id_occurred_at_idx ON public.audit_events_2026_12 USING btree (device_id, occurred_at DESC);


--
-- Name: idx_audit_type_time; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX idx_audit_type_time ON ONLY public.audit_events USING btree (event_type, occurred_at DESC);


--
-- Name: audit_events_2026_12_event_type_occurred_at_idx; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX audit_events_2026_12_event_type_occurred_at_idx ON public.audit_events_2026_12 USING btree (event_type, occurred_at DESC);


--
-- Name: idx_audit_owner_time; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX idx_audit_owner_time ON ONLY public.audit_events USING btree (owner_id, occurred_at DESC);


--
-- Name: audit_events_2026_12_owner_id_occurred_at_idx; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX audit_events_2026_12_owner_id_occurred_at_idx ON public.audit_events_2026_12 USING btree (owner_id, occurred_at DESC);


--
-- Name: audit_events_2027_01_device_id_occurred_at_idx; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX audit_events_2027_01_device_id_occurred_at_idx ON public.audit_events_2027_01 USING btree (device_id, occurred_at DESC);


--
-- Name: audit_events_2027_01_event_type_occurred_at_idx; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX audit_events_2027_01_event_type_occurred_at_idx ON public.audit_events_2027_01 USING btree (event_type, occurred_at DESC);


--
-- Name: audit_events_2027_01_owner_id_occurred_at_idx; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX audit_events_2027_01_owner_id_occurred_at_idx ON public.audit_events_2027_01 USING btree (owner_id, occurred_at DESC);


--
-- Name: idx_binding_owner; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX idx_binding_owner ON public.binding_codes USING btree (owner_id);


--
-- Name: idx_commands_device; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX idx_commands_device ON public.commands USING btree (device_id, created_at DESC);


--
-- Name: idx_devices_owner; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX idx_devices_owner ON public.devices USING btree (owner_id);


--
-- Name: idx_policies_latest; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX idx_policies_latest ON public.policies USING btree (owner_id, scope, device_id, version DESC);


--
-- Name: idx_sessions_account; Type: INDEX; Schema: public; Owner: fg
--

CREATE INDEX idx_sessions_account ON public.sessions USING btree (account_id);


--
-- Name: uq_policies_version; Type: INDEX; Schema: public; Owner: fg
--

CREATE UNIQUE INDEX uq_policies_version ON public.policies USING btree (owner_id, scope, COALESCE(device_id, '00000000-0000-0000-0000-000000000000'::uuid), version);


--
-- Name: audit_events_2026_12_device_id_occurred_at_idx; Type: INDEX ATTACH; Schema: public; Owner: fg
--

ALTER INDEX public.idx_audit_device_time ATTACH PARTITION public.audit_events_2026_12_device_id_occurred_at_idx;


--
-- Name: audit_events_2026_12_event_type_occurred_at_idx; Type: INDEX ATTACH; Schema: public; Owner: fg
--

ALTER INDEX public.idx_audit_type_time ATTACH PARTITION public.audit_events_2026_12_event_type_occurred_at_idx;


--
-- Name: audit_events_2026_12_owner_id_occurred_at_idx; Type: INDEX ATTACH; Schema: public; Owner: fg
--

ALTER INDEX public.idx_audit_owner_time ATTACH PARTITION public.audit_events_2026_12_owner_id_occurred_at_idx;


--
-- Name: audit_events_2026_12_pkey; Type: INDEX ATTACH; Schema: public; Owner: fg
--

ALTER INDEX public.audit_events_pkey ATTACH PARTITION public.audit_events_2026_12_pkey;


--
-- Name: audit_events_2027_01_device_id_occurred_at_idx; Type: INDEX ATTACH; Schema: public; Owner: fg
--

ALTER INDEX public.idx_audit_device_time ATTACH PARTITION public.audit_events_2027_01_device_id_occurred_at_idx;


--
-- Name: audit_events_2027_01_event_type_occurred_at_idx; Type: INDEX ATTACH; Schema: public; Owner: fg
--

ALTER INDEX public.idx_audit_type_time ATTACH PARTITION public.audit_events_2027_01_event_type_occurred_at_idx;


--
-- Name: audit_events_2027_01_owner_id_occurred_at_idx; Type: INDEX ATTACH; Schema: public; Owner: fg
--

ALTER INDEX public.idx_audit_owner_time ATTACH PARTITION public.audit_events_2027_01_owner_id_occurred_at_idx;


--
-- Name: audit_events_2027_01_pkey; Type: INDEX ATTACH; Schema: public; Owner: fg
--

ALTER INDEX public.audit_events_pkey ATTACH PARTITION public.audit_events_2027_01_pkey;


--
-- Name: audit_events audit_events_device_id_fkey; Type: FK CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE public.audit_events
    ADD CONSTRAINT audit_events_device_id_fkey FOREIGN KEY (device_id) REFERENCES public.devices(id) ON DELETE SET NULL;


--
-- Name: audit_events audit_events_owner_id_fkey; Type: FK CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE public.audit_events
    ADD CONSTRAINT audit_events_owner_id_fkey FOREIGN KEY (owner_id) REFERENCES public.accounts(id);


--
-- Name: binding_codes binding_codes_device_id_fkey; Type: FK CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.binding_codes
    ADD CONSTRAINT binding_codes_device_id_fkey FOREIGN KEY (device_id) REFERENCES public.devices(id) ON DELETE SET NULL;


--
-- Name: binding_codes binding_codes_owner_id_fkey; Type: FK CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.binding_codes
    ADD CONSTRAINT binding_codes_owner_id_fkey FOREIGN KEY (owner_id) REFERENCES public.accounts(id) ON DELETE CASCADE;


--
-- Name: commands commands_device_id_fkey; Type: FK CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.commands
    ADD CONSTRAINT commands_device_id_fkey FOREIGN KEY (device_id) REFERENCES public.devices(id) ON DELETE CASCADE;


--
-- Name: commands commands_issued_by_fkey; Type: FK CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.commands
    ADD CONSTRAINT commands_issued_by_fkey FOREIGN KEY (issued_by) REFERENCES public.accounts(id);


--
-- Name: device_secrets device_secrets_device_id_fkey; Type: FK CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.device_secrets
    ADD CONSTRAINT device_secrets_device_id_fkey FOREIGN KEY (device_id) REFERENCES public.devices(id) ON DELETE CASCADE;


--
-- Name: devices devices_owner_id_fkey; Type: FK CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.devices
    ADD CONSTRAINT devices_owner_id_fkey FOREIGN KEY (owner_id) REFERENCES public.accounts(id) ON DELETE CASCADE;


--
-- Name: limit_modes limit_modes_owner_id_fkey; Type: FK CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.limit_modes
    ADD CONSTRAINT limit_modes_owner_id_fkey FOREIGN KEY (owner_id) REFERENCES public.accounts(id) ON DELETE CASCADE;


--
-- Name: policies policies_device_id_fkey; Type: FK CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.policies
    ADD CONSTRAINT policies_device_id_fkey FOREIGN KEY (device_id) REFERENCES public.devices(id) ON DELETE CASCADE;


--
-- Name: policies policies_owner_id_fkey; Type: FK CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.policies
    ADD CONSTRAINT policies_owner_id_fkey FOREIGN KEY (owner_id) REFERENCES public.accounts(id) ON DELETE CASCADE;


--
-- Name: sessions sessions_account_id_fkey; Type: FK CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.sessions
    ADD CONSTRAINT sessions_account_id_fkey FOREIGN KEY (account_id) REFERENCES public.accounts(id) ON DELETE CASCADE;


--
-- Name: usage_daily usage_daily_device_id_fkey; Type: FK CONSTRAINT; Schema: public; Owner: fg
--

ALTER TABLE ONLY public.usage_daily
    ADD CONSTRAINT usage_daily_device_id_fkey FOREIGN KEY (device_id) REFERENCES public.devices(id) ON DELETE CASCADE;


--
-- PostgreSQL database dump complete
--

\unrestrict GJNFVpam9XKjP0rpGeLwXkeP4e5LaeNjUE113Y2hKcZNFyfOyr26yArzdT5cfyL

