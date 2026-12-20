# Deploy / Environments (T0.6)

Three environments are configured. The backend is a single ASP.NET Core 10 container; TLS is terminated by Kestrel dev cert locally and by a reverse proxy with ACME certs in staging/prod.

> **生产部署（宝塔面板 + Cloudflare）请看 [`DEPLOY-ZH.md`](./DEPLOY-ZH.md)** —— 逐步操作手册，含 DNS 记录、密钥生成、反代配置（含 WebSocket 头）、验证命令与常见问题。

## dev

```bash
docker compose -f deploy/docker-compose.dev.yml up --build
# API: http://localhost:5080  (health: /health)
# Postgres: localhost:5432, Redis: localhost:6379
```

For HTTPS on the host, run once:

```bash
dotnet dev-certs https --trust
```

then `dotnet run --launch-profile https` from `src/backend/src/FamilyGuard.Api/`.
Dev certs are for local use only.

## staging / prod

密钥由脚本生成，不要手写：

```bash
bash deploy/generate-secrets.sh
# → deploy/.env (600) + deploy/secrets/device_ca_{cert,key}.pem
# 换域名：--api-host api.xxx.com --admin-host admin.xxx.com
```

然后：

```bash
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build
# 或
docker compose -f deploy/docker-compose.staging.yml up --build -d
```

`.env` 需要的键见 [`./.env.example`](./.env.example)。注意配置节前缀为 `Auth__`（对应 `AuthOptions.SectionName`），不是 `Security__`。

Staging/prod must be behind a reverse proxy terminating TLS 1.2+ (TLS 1.3 enforced) with HSTS. The API sets `UseHsts` and `UseHttpsRedirection`; forwarded headers are trusted so the proxy's proto is honored.

WebSocket (`/v1/ws`) 需要反代透传 `Upgrade` / `Connection` 头，并把 `proxy_read_timeout` 调到 3600s，否则 Agent 长连接会被掐断。

## 构建镜像的国内网络适配

镜像源写在 Dockerfile 里（容器内不继承宿主机 apt/npm 配置）：

| 构建 | 可覆盖的 build arg | 默认值 |
|---|---|---|
| `src/web/Dockerfile` | `NPM_REGISTRY` | `https://registry.npmmirror.com` |
| `src/backend/src/FamilyGuard.Api/Dockerfile` | `NUGET_SOURCES` | 华为云镜像 + nuget.org 兜底 |

两个 Dockerfile 都做了缓存优化：

| 构建 | 可覆盖的 build arg | 默认值 | 缓存 |
|---|---|---|---|
| `src/web/Dockerfile` | `NPM_REGISTRY` | `https://registry.npmmirror.com` | `--mount=type=cache,target=/root/.npm` |
| `src/backend/src/FamilyGuard.Api/Dockerfile` | `NUGET_SOURCES` | 华为云镜像 + nuget.org 兜底 | `--mount=type=cache,target=/root/.nuget/http-cache` |

> ⚠️ **NuGet 的 cache mount 只能挂在 `http-cache`（.nupkg 下载缓存）上，不能挂 `/root/.nuget/packages`。**
> 后者会让还原出来的包只存在于 cache 里、不进入镜像层，紧接着的 `dotnet publish --no-restore`
> 看不到这些包，直接报 `NETSDK1064: Package ... was not found`。
> 挂在 http-cache 上则既有下载加速（改 csproj 触发重新还原时只解包不重下），包本体又留在层里。

`package-lock.json` 的 `resolved` 统一指向 `registry.npmjs.org`（不绑定任何特定镜像），实际下载源由 `NPM_CONFIG_REGISTRY` 在安装时决定 —— 这样 CI（GitHub Actions）和国内服务器都能用同一份 lockfile。

## CI

`.github/workflows/ci.yml` builds and tests the solution on every push/PR to `main` and `develop`. Auto-deploy hooks are added in Phase 1 once environments have hosts.
