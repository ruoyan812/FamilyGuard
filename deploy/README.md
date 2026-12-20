# Deploy / Environments (T0.6)

Three environments are configured. The backend is a single ASP.NET Core 10 container; TLS is terminated by Kestrel dev cert locally and by a reverse proxy with ACME certs in staging/prod.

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

Provide a `.env` file (gitignored) with:

```text
PG_CONNECTION_STRING=Host=...;Port=5432;Database=familyguard;Username=...;Password=...
REDIS_HOST=redis:6379
MASTER_KEY_BASE64=<32-byte base64>
```

Then:

```bash
docker compose -f deploy/docker-compose.staging.yml up --build -d
# or
docker compose -f deploy/docker-compose.prod.yml up --build -d
```

Staging/prod must be behind a reverse proxy terminating TLS 1.2+ (TLS 1.3 enforced) with HSTS. The API sets `UseHsts` and `UseHttpsRedirection`; forwarded headers are trusted so the proxy's proto is honored.

## CI

`.github/workflows/ci.yml` builds and tests the solution on every push/PR to `main` and `develop`. Auto-deploy hooks are added in Phase 1 once environments have hosts.
