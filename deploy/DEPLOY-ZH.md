# FamilyGuard 生产部署指南（宝塔面板 + Cloudflare + Docker Compose）

> 适用：Ubuntu 22.04/24.04、2 核 2G 服务器、域名托管在 Cloudflare。
> 全程约 30-60 分钟。命令可直接复制执行。

## 架构一览

```
用户的浏览器 / 手机 App / 设备 Agent
            ↓ HTTPS (443)
      Cloudflare 代理（橙云）
            ↓ HTTPS (443)
    宝塔 Nginx（你的服务器，自动签发 SSL 证书）
        ├── admin-familyguard.812669.xyz ──→ 127.0.0.1:8081  (web 容器：家长控制台)
        └── api-familyguard.812669.xyz  ──→ 127.0.0.1:8080  (api 容器：后端 + WebSocket)
                                  ├── postgres 容器（仅内网）
                                  └── redis 容器（仅内网）
```

关键设计：**宝塔 Nginx 只在本机反代**，Docker 容器端口绑定 `127.0.0.1`，公网无法绕过 Nginx 直连容器。

---

## 第 0 步：准备信息

| 需要什么 | 怎么获取 |
|---|---|
| 服务器公网 IP | 宝塔面板首页，或 `curl -4 ifconfig.me` |
| 主域名 | `812669.xyz`（Cloudflare 里添加两个子域记录，见第 1 步） |

本文档已按以下两个真实域名写好，命令可直接复制执行：

- API / WebSocket：`https://api-familyguard.812669.xyz`
- 家长控制台：`https://admin-familyguard.812669.xyz`

---

## 第 1 步：Cloudflare 添加 DNS 记录

登录 Cloudflare → 左侧 **DNS** → **添加记录**，添加两条：

| 类型 | 名称 | 内容 | 代理状态 | TTL |
|---|---|---|---|---|
| A | `api-familyguard` | 你的服务器公网 IP | **已代理（橙云）** | 自动 |
| A | `admin-familyguard` | 你的服务器公网 IP | **已代理（橙云）** | 自动 |

> ⚠️ **名称栏只填前缀，不要填完整域名**。Cloudflare 的"名称"是相对于你的域名 `812669.xyz` 的，所以填 `api-familyguard` 之后完整域名才是 `api-familyguard.812669.xyz`。
> 如果你把完整域名 `api-familyguard.812669.xyz` 填进去，Cloudflare 会理解成 `api-familyguard.812669.xyz.812669.xyz`，**解析不到**。

> **一定要开橙云（已代理）**：只有走 Cloudflare 代理，才能用 Cloudflare 自带的 Universal SSL 证书，省去在宝塔里折腾证书签发。橙云还能隐藏你的源站 IP、抵御 DDoS。
>
> **为什么用橙云而不是 DNS only（灰云）**：灰云意味着浏览器直连你的服务器，HTTPS 证书必须自己签。橙云的话 Cloudflare 负责边缘 TLS，回源时用宝塔的 Let's Encrypt 证书即可。

**验证解析生效**（在你自己电脑上执行）：

```bash
nslookup api-familyguard.812669.xyz
nslookup admin-familyguard.812669.xyz
```
两个都应解析到你的服务器 IP。

---

## 第 2 步：服务器基础设置

在宝塔面板 **终端** 里执行（或用 SSH）：

```bash
# 2.1 更新系统
apt update && apt upgrade -y

# 2.2 设置时区（影响"每日配额"和时段判断，必须正确！）
timedatectl set-timezone Asia/Shanghai
timedatectl   # 确认时间正确

# 2.3 关闭休眠 / 开启防火墙
apt install -y ufw
ufw allow 22/tcp      # SSH
ufw allow 80/tcp      # HTTP（证书签发 + 跳转 HTTPS）
ufw allow 443/tcp     # HTTPS
ufw enable

# 2.4 安装 Docker（宝塔面板的「Docker」模块也能装，这里用官方源更干净）
apt install -y ca-certificates curl gnupg
install -m 0755 -d /etc/apt/keyrings
curl -fsSL https://download.docker.com/linux/ubuntu/gpg | gpg --dearmor -o /etc/apt/keyrings/docker.gpg
chmod a+r /etc/apt/keyrings/docker.gpg
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.gpg] https://download.docker.com/linux/ubuntu $(lsb_release -cs) stable" > /etc/apt/sources.list.d/docker.list
apt update
apt install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin

# 2.5 验证
docker --version && docker compose version
```

**在宝塔面板里**：「设置 → 容器 / Docker」如果已安装 Docker，**跳过 2.4**，直接用面板自带的也行，但要把 Docker 镜像源改成国内源（面板里「Docker → 设置 → 镜像加速」）。

> ⚠️ **宝塔装的 Docker 通常不带 buildx**，构建时会看到告警：
> ```
> WARN[0138] Docker Compose is configured to build using Bake, but buildx isn't installed
> ```
> 原因：**Docker Compose v2.37.0 起默认改用 Bake 构建器，而 Bake 依赖 buildx 插件**。缺失时 compose 会回退到经典构建器，但 Bake 路径下的路径解析会先报错。
>
> **解决（推荐）**：用仓库自带的脚本装（自动识别架构、自动走国内镜像回退）：
> ```bash
> cd /opt/FamilyGuard
> git pull
> bash deploy/install-buildx.sh
> docker buildx version    # 应输出 github.com/docker/buildx v0.x.x
> ```
>
> **为什么 `apt install docker-buildx-plugin` 找不到**：宝塔装的 Docker 来自 Ubuntu 源或第三方源，官方源（download.docker.com）没配，所以 apt 里没有这个包。脚本直接下官方二进制放到 CLI 插件目录，**不碰 docker-ce 本体，不会和宝塔的 Docker 管理冲突**。
>
> **备选方案（不想装插件时）**：强制使用经典构建器，本项目的 Dockerfile 完全兼容（无多架构/secrets/additional contexts）：
> ```bash
> export COMPOSE_BAKE=false
> docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build
> ```
> 想永久生效：`echo 'export COMPOSE_BAKE=false' >> ~/.bashrc`
>
> **注意**：经典构建器没有层缓存导出，重复构建会慢一些，但功能完全够用。

---

## 第 2.6 步：校验部署配置（强烈建议）

compose 里的相对路径是**相对于 compose 文件所在目录**解析的，写错一层就会在构建时报很难懂的错：

```bash
cd /opt/FamilyGuard
python3 deploy/validate-compose-paths.py
```

输出「全部通过」再往下走。这个脚本会检查 build context、Dockerfile、volume 路径，以及 Dockerfile 里每条 `COPY` 的源是否真实存在。

> 如果服务器没装 Python3：`apt install -y python3 python3-yaml`

---

## 第 3 步：拉取代码

```bash
cd /opt
git clone https://github.com/ruoyan812/FamilyGuard.git
cd FamilyGuard
```

> 代码仓库是公开的，无需 SSH key。

---

## 第 4 步：生成密钥

```bash
cd /opt/FamilyGuard
bash deploy/generate-secrets.sh
```

> 脚本默认就用 `api-familyguard.812669.xyz` / `admin-familyguard.812669.xyz`。
> 换域名时用 `bash deploy/generate-secrets.sh --api-host xxx --admin-host yyy`。

这一步会生成：

| 文件 | 内容 | 作用 |
|---|---|---|
| `deploy/.env` | JWT 密钥、主密钥、数据库密码 | 权限 600，**绝不能提交 Git** |
| `deploy/secrets/device_ca_cert.pem` | 设备 CA 公钥证书 | 下发给设备做验签 |
| `deploy/secrets/device_ca_key.pem` | 设备 CA 私钥（PKCS#8） | 签发设备证书，**权限 640、属组 10001** |

> ⚠️ **CA 私钥权限必须是 `root:10001` + `0640`，不能是 0600**。
> api 容器以 uid/gid 10001 运行，密钥目录是 bind mount（保留宿主属主），
> 私钥若为 `0600 root:root`，容器内读不到 → `POST /v1/devices/bind` 直接 500，**设备绑定全线不可用**。
> `generate-secrets.sh` 会自动 `chgrp 10001` + `chmod 640`；手动修复：
> ```bash
> chgrp 10001 deploy/secrets/device_ca_key.pem && chmod 640 deploy/secrets/device_ca_key.pem
> ```

检查一下：

```bash
cat deploy/.env          # 确认里面是 api-familyguard.812669.xyz / admin-familyguard.812669.xyz
ls -l deploy/secrets/    # device_ca_key.pem 应为 root:10001 且 -rw-r-----
```

> ⚠️ **密钥只生成一次，务必备份**。把 `deploy/.env` 和 `deploy/secrets/` 打包下载到你的安全位置：
> ```bash
> tar czf familyguard-secrets-$(date +%F).tar.gz deploy/.env deploy/secrets/
> ```
> 丢了 `MASTER_KEY_B64` → 所有已存的 TOTP 密钥无法解密；丢了设备 CA 私钥 → 已签发的设备证书无法续期。

---

## 第 5 步：启动服务

```bash
cd /opt/FamilyGuard
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build
```

第一次会下载镜像并编译，约 5-10 分钟（2 核机器偏慢）。看日志：

```bash
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env logs -f api
```

看到 API 启动后，另开一个终端验证：

```bash
curl http://127.0.0.1:8080/health
# 期望：{"status":"healthy","utc":"..."}
```

**查看内存占用**（2C2G 要留意）：

```bash
docker stats --no-stream
```

---

## 第 6 步：宝塔面板建站 + 反向代理

### 6.0 先确认容器都起来了（别急着配宝塔）

```bash
cd /opt/FamilyGuard
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env ps
```
期望 4 个服务都是 `Up`：api / web / postgres / redis。

再从宿主机直连容器端口验证（**不经过宝塔**，先确认应用本身没问题）：
```bash
curl -s http://127.0.0.1:8080/health        # API
curl -sI http://127.0.0.1:8081/             # Web 控制台（应返回 200 + HTML）
```

如果这两个不通，先看日志：
```bash
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env logs --tail=50 api
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env logs --tail=50 postgres
```

> **数据库表没建出来？** `docker-entrypoint-initdb.d` 只在数据卷为空时执行。
> 如果之前起过容器，用已有数据卷，初始化脚本不会跑。手动执行：
> ```bash
> docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env exec -T postgres \
>   psql -U fg -d familyguard < src/backend/db/migrations/0001_initial.sql
> docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env exec -T postgres \
>   psql -U fg -d familyguard < src/backend/db/migrations/0002_t1_t2.sql
> ```

### 6.1 建两个站点

宝塔 **网站 → 添加站点**：

- 站点 1：域名填 `api-familyguard.812669.xyz`，根目录保持默认（不需要 PHP，纯反代）
- 站点 2：域名填 `admin-familyguard.812669.xyz`，根目录保持默认

> 添加时如果提示创建数据库，**取消**，数据库我们自己用 Docker 起。

### 6.2 给 api 站点配 SSL

选中 `api-familyguard.812669.xyz` 站点 → **SSL** 标签页：

1. 选择 **Let's Encrypt**，勾选域名 `api-familyguard.812669.xyz`
2. 验证方式选 **文件验证**（Cloudflare 代理不影响文件验证）
3. 点 **申请**，成功后打开 **强制 HTTPS**

> **免费证书 90 天有效期**，宝塔会自动续签，不用管。
>
> **申请失败的两个常见原因**：
> 1. **80 端口没放行** → 检查第 2 步的 `ufw allow 80/tcp`，另外宝塔面板本身也可能拦 80。
> 2. **Cloudflare 开了"始终使用 HTTPS"** → 导致 Let's Encrypt 的 `http://` 验证请求被 301 到 https，验证失败。
>    修复：Cloudflare → **SSL/TLS → 边缘证书 → 始终使用 HTTPS** → 先临时关成"关"，证书签发成功后再开。
>    或者在 Cloudflare → **SSL/TLS → 边缘证书 → 边缘证书** 里改用 **DNS 验证** 签发。
>
> **如果 6.2 申请失败，也可以完全不要宝塔的证书**：Cloudflare 橙云模式下，把 Cloudflare 的 SSL 模式设成 **Full**（而非 Full strict），回源就是纯 HTTP，由 Cloudflare 负责用户侧的 HTTPS。但 **Full (strict) 更安全**，建议还是把宝塔证书签下来。

### 6.3 给 admin 站点配 SSL

对 `admin-familyguard.812669.xyz` 重复 6.2。

### 6.4 配置 api-familyguard.812669.xyz 的反向代理

选中 `api-familyguard.812669.xyz` → **反向代理** → **添加反向代理**：

| 字段 | 填写 |
|---|---|
| 代理名称 | `api` |
| 目标 URL | `http://127.0.0.1:8080` |
| 发送域名 | `$host` |

然后点 **配置文件**，把内容替换成下面这段（**关键：多了 WebSocket 的 Upgrade 头和长超时**）：

```nginx
proxy_pass http://127.0.0.1:8080;
proxy_http_version 1.1;

# ===== WebSocket 支持（Agent 长连接必需）=====
proxy_set_header Upgrade $http_upgrade;
proxy_set_header Connection $connection_upgrade;
proxy_set_header Host $host;
proxy_set_header X-Real-IP $remote_addr;
proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
proxy_set_header X-Forwarded-Proto $scheme;

# WebSocket 连接要保持很久，不要超时断开
proxy_read_timeout 3600s;
proxy_send_timeout 3600s;
proxy_connect_timeout 60s;
proxy_buffering off;
client_max_body_size 10m;
```

> ⚠️ **`X-Forwarded-Proto` 千万别漏**。后端开了 `UseHttpsRedirection()`，如果拿不到这个头，
> 后端认为请求是 http 就会 307 跳 https，而浏览器已经在 https 上 → **无限重定向循环**。
> 同理 `Host` 也要传，否则 JWT 的 issuer 校验可能不通过。

> ⚠️ **宝塔版本的坑**：有些版本的反代模板写的是 `proxy_set_header Connection $http_upgrade;`
> （直接用 `$http_upgrade` 而不是 `$connection_upgrade`），普通请求会带上错误的 Connection 值。
> 用上面的 `map` 写法最稳。

### 6.4.1 确认 `$connection_upgrade` 变量已定义

`map` **只能写在 `http` 块里**，不能写在 `server` 里。先查宝塔有没有自带：

```bash
grep -n "connection_upgrade" /www/server/nginx/conf/nginx.conf
```

- **有输出** → 宝塔已定义好，跳过，直接用上面的配置。
- **无输出** → 需要自己加。宝塔的站点配置文件（`/www/server/panel/vhost/nginx/<域名>.conf`）
  是被 `nginx.conf` 的 `http { include ... }` 引入的，所以 **`map` 写在站点配置文件的最顶部是合法的**
  （它此时处于 http 上下文）。在 api 站点配置文件**第一行**插入：

```nginx
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}
```

> ⚠️ **只能定义一次**。如果 api 和 admin 两个站点都加，nginx 会报 `duplicate "connection_upgrade" variable`。
> 只在 api 站点加即可，admin 站点是静态页不需要 WebSocket。

### 6.4.2 站点级配置文件放哪

宝塔的站点配置文件路径：
```
/www/server/panel/vhost/nginx/api-familyguard.812669.xyz.conf
```
可以直接用编辑器改，也可以用命令行：

```bash
sudo vi /www/server/panel/vhost/nginx/api-familyguard.812669.xyz.conf
sudo nginx -t          # 语法检查
sudo bt reload         # 重载（宝塔的 reload 命令）
```

改完**必须**先 `nginx -t` 通过再 reload。宝塔 UI 保存时也会自动检查，检查失败会拒绝保存。

### 6.5 配置 admin-familyguard.812669.xyz 的反向代理

选中 `admin-familyguard.812669.xyz` → **反向代理** → **添加反向代理**：

| 字段 | 填写 |
|---|---|
| 代理名称 | `admin` |
| 目标 URL | `http://127.0.0.1:8081` |
| 发送域名 | `$host` |

配置文件内容（静态页，不需要 WebSocket，但同样要传 `X-Forwarded-Proto`）：

```nginx
proxy_pass http://127.0.0.1:8081;
proxy_http_version 1.1;
proxy_set_header Host $host;
proxy_set_header X-Real-IP $remote_addr;
proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
proxy_set_header X-Forwarded-Proto $scheme;
proxy_read_timeout 120s;
client_max_body_size 10m;
```

### 6.6 申请 SSL 证书（两个站点都要）

> **顺序很重要**：先配好反向代理的站点配置，**再**申请证书。
> 因为 Cloudflare 橙云模式下 Let's Encrypt 的验证请求会先打到你的站点，
> 如果站点配置里没有放行 ACME 路径，验证会失败。

宝塔 **SSL** 标签页 → **Let's Encrypt** → 勾选域名 → 验证方式选 **文件验证** → **申请**。

成功后打开 **强制 HTTPS**。

申请失败见 6.2 的说明（80 端口没放行 / Cloudflare 开了「始终使用 HTTPS」）。

> **申请证书时的 ACME 路径**：宝塔会往站点根目录 `/www/wwwroot/<域名>/.well-known/acme-challenge/` 写验证文件。
> 如果你的站点配置里 `location /` 是反代（会把验证请求转给后端），证书就签不下来。
> **解决**：在站点的 `location /` **之前**加一段（api 和 admin 都要）：
> ```nginx
> location ^~ /.well-known/acme-challenge/ {
>     root /www/wwwroot/api-familyguard.812669.xyz;   # admin 站点换成 admin 那个路径
>     allow all;
> }
> ```
> 宝塔某些版本的主配置里已内置 `include .../well-known/acme-challenge.conf;`，那种情况不用加。
> 可以先查：`grep -rn "acme-challenge" /www/server/nginx/conf/ /www/server/panel/vhost/nginx/`

---

## 第 7 步：验证全链路

在你自己电脑上执行（不是服务器上）：

```bash
# 7.1 两个域名都能访问
curl -I https://api-familyguard.812669.xyz/health
curl -I https://admin-familyguard.812669.xyz/

# 7.2 API 契约可访问
curl https://api-familyguard.812669.xyz/openapi.yaml | head -5
```

**7.3 测试 WebSocket 握手**（Agent 能不能连上的关键一步）

```bash
curl -i -N --max-time 10 \
  -H "Connection: Upgrade" \
  -H "Upgrade: websocket" \
  -H "Sec-WebSocket-Version: 13" \
  -H "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==" \
  "https://api-familyguard.812669.xyz/v1/ws?role=agent&deviceId=00000000-0000-0000-0000-000000000000"
```
期望看到 `HTTP/1.1 101 Switching Protocols`。如果返回 400/404，是反代没把 Upgrade 头透传过来。

**7.4 浏览器打开 `https://admin-familyguard.812669.xyz/`**
应该能看到「FamilyGuard 管理后台」页面（没有登录态时列表为空，正常）。

### 7.5 注册第一个账号（走完整流程）

```bash
curl -X POST https://api-familyguard.812669.xyz/v1/auth/register \
  -H "Content-Type: application/json" \
  -d '{"email":"you@812669.xyz","password":"你的强密码(≥12位含大小写数字符号)"}'
```

返回里的 `secret` 和 `otpauthUri` 就是你的 TOTP 密钥，用 Google Authenticator / 1Password 扫码绑定。然后登录：

```bash
curl -X POST https://api-familyguard.812669.xyz/v1/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"you@812669.xyz","password":"你的强密码"}'
```

返回 `challengeId` 和 `status: totp_required`，填入 6 位验证码：

```bash
curl -X POST https://api-familyguard.812669.xyz/v1/auth/totp/verify \
  -H "Content-Type: application/json" \
  -d '{"challengeId":"上一步的challengeId","code":"123456"}'
```

拿到 `accessToken` 后即可调用家长接口：

```bash
curl https://api-familyguard.812669.xyz/v1/devices \
  -H "Authorization: Bearer 你的accessToken"
```

---

## 第 8 步：日常运维

```bash
cd /opt/FamilyGuard

# 看日志
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env logs -f api

# 重启 API
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env restart api

# 更新代码后重新部署
git pull
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build

# 磁盘占用
docker system df
docker system prune -a --volumes   # ⚠️ 会删掉未使用的卷，别对 pgdata-prod 执行
```

**数据库备份**（重要，Postgres 在 Docker 卷里）：

```bash
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env exec postgres \
  pg_dump -U fg -d familyguard > backup_$(date +%F).sql
```

---

## 常见问题

**Q0: 构建时报 `resolve : lstat /opt/src: no such file or directory`**
compose 的 `build.context` 多跳了一层（`../..`），指到了仓库根的父目录，Dockerfile 里的 `COPY src/backend/...` 就去 `/opt/src` 找，自然找不到。

修复：确认 `deploy/docker-compose.prod.yml` 里 api 服务是
```yaml
    build:
      context: ..
      dockerfile: src/backend/src/FamilyGuard.Api/Dockerfile
```
（`..` = 仓库根；**不是** `../..`）

然后：
```bash
cd /opt/FamilyGuard
git pull
python3 deploy/validate-compose-paths.py    # 应输出「全部通过」
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build
```

**Q0b: 构建时报 `WARN[0138] ... buildx isn't installed` 或 `fork/exec ~/.docker/cli-plugins/docker-buildx: no such file or directory`**
Docker Compose v2.37.0+ 默认用 Bake 构建器，需要 buildx 插件；宝塔装的 Docker 不带。

```bash
cd /opt/FamilyGuard
git pull
bash deploy/install-buildx.sh          # 自动识别架构 + 国内镜像回退
docker buildx version                  # 确认输出版本号
```
下载不动就用经典构建器：
```bash
export COMPOSE_BAKE=false
```

**Q0c: `apt install docker-buildx-plugin` 报 `Unable to locate package`**
说明 Docker 不是从官方源（download.docker.com）装的，apt 源里没有 buildx 包。
**不要**为此改动 docker-ce 本体（会和宝塔的 Docker 管理冲突），直接用上面的 `install-buildx.sh` 装二进制即可。

**Q0e: 构建报 `npm error code ETIMEDOUT`（下载 tarball 超时）**
网络抖动导致个别 npm 包下载超时。Dockerfile 已内置应对措施（阿里云镜像源 + 放宽重试 + `/root/.npm` 缓存挂载），**先直接重跑一次**：

```bash
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build
```

已下载的包会留在 buildx 缓存里，重跑会快很多。

如果反复超时，手动指定更稳的源再构建：
```bash
cd /opt/FamilyGuard
docker build --build-arg NPM_REGISTRY=https://registry.npmmirror.com \
  -t familyguard/web:latest src/web
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d
```

**Q0f: 构建报 NuGet 还原超时 / `Unable to load the service index`**
Dockerfile 已默认走华为云 NuGet 镜像 + 官方源兜底。若仍超时：
```bash
docker build \
  --build-arg NUGET_SOURCES="https://mirrors.huaweicloud.com/repository/nuget/v3/index.json https://api.nuget.org/v3/index.json" \
  -t familyguard/api:latest -f src/backend/src/FamilyGuard.Api/Dockerfile .
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d
```

**Q0h: 构建报 `NETSDK1064: Package ... was not found`（在 publish 阶段）**
说明 NuGet 的 cache mount 挂错了目录——包被还原进了 cache mount（不进入镜像层），
随后的 `dotnet publish --no-restore` 看不到它们。

仓库里的 Dockerfile 已经修好（cache 只挂 `/root/.nuget/http-cache`）。如果你本地改过，
请确认还原那一行是：
```dockerfile
RUN --mount=type=cache,target=/root/.nuget/http-cache \
    dotnet restore ... --source ...
```
**不要**挂 `/root/.nuget/packages`。拉最新代码即可：
```bash
cd /opt/FamilyGuard && git pull
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build
```

> **为什么镜像源写在 Dockerfile 里而不是靠服务器配置**：构建是在容器里跑的，宿主机的 `~/.npmrc`、apt 源都不生效。源写死在 Dockerfile 里，换网络环境时用 `--build-arg` 覆盖即可。

**Q0g: 官方镜像拉取太慢（`mcr.microsoft.com` / Docker Hub）**
宝塔「Docker → 设置 → 镜像加速」里配置国内镜像加速器；或给 Docker daemon 配 registry mirror：
```bash
sudo tee /etc/docker/daemon.json >/dev/null <<'EOF'
{ "registry-mirrors": ["https://mirror.ccs.tencentyun.com"] }
EOF
sudo systemctl restart docker
```

**Q0d: 想完全绕开 compose 构建**
```bash
cd /opt/FamilyGuard
docker build -t familyguard/api:latest -f src/backend/src/FamilyGuard.Api/Dockerfile .
docker build -t familyguard/web:latest --build-arg VITE_API_BASE_URL=https://api-familyguard.812669.xyz/v1 src/web
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d   # 注意：去掉 --build
```
compose 里已配好 `image:` 标签，所以手工构建的镜像会被直接复用。

**Q1: `curl https://api-familyguard.812669.xyz/health` 返回 502**
宝塔 Nginx 连不上 `127.0.0.1:8080`。检查：
```bash
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env ps   # api 是否 Up
curl http://127.0.0.1:8080/health                                            # 本机通不通
```
如果本机通、宝塔不通，可能是宝塔 Nginx 装在 Docker 之外但用了不同网络——不影响，因为我们用的是回环地址。

**Q2: 浏览器报「重定向循环」/ `ERR_TOO_MANY_REDIRECTS`**
后端开了 `UseHttpsRedirection()`。如果反代没传 `X-Forwarded-Proto`，后端以为自己在 http 上，
就会 307 跳到 https → 浏览器再请求 → 后端再跳 → 死循环。

检查反代配置里有没有这一行：
```bash
sudo grep -n "X-Forwarded-Proto" /www/server/panel/vhost/nginx/api-familyguard.812669.xyz.conf
```
没有就加上 `proxy_set_header X-Forwarded-Proto $scheme;`。

同时确认 Cloudflare SSL 模式是 **Full (strict)** 或 **Full**，不要用 Flexible。

**Q3: 设备 Agent 连不上 WebSocket**
按顺序查：
1. 宝塔 Nginx 的 `Upgrade`/`Connection` 头配了没
2. `proxy_read_timeout` 调大到 3600s
3. Cloudflare 对 WebSocket 是支持的，但如果你的套餐限制了大文件/长连接，需要确认
4. `docker compose logs api | grep -i ws` 看服务端有没有收到连接

**Q4: 数据库表没建出来**
`docker-entrypoint-initdb.d` 只在**数据卷为空时**执行。若之前起过容器，卷里已经有库了。手动执行：
```bash
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env exec -T postgres \
  psql -U fg -d familyguard < src/backend/db/migrations/0001_initial.sql
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env exec -T postgres \
  psql -U fg -d familyguard < src/backend/db/migrations/0002_t1_t2.sql
```

**Q5: 内存不够（2G 机器）**
```bash
free -h
docker stats --no-stream
```
实在紧张可以：给 Postgres 加 `shared_buffers=64MB`、`max_connections=50`，或临时删掉 redis 容器（V1 单实例下 Redis 未被实际使用）。

---

## 安全清单（部署完逐条确认）

- [ ] `deploy/.env` 权限 600，且 `git status` 里看不到它
- [ ] `deploy/secrets/device_ca_key.pem` 权限 640、属组 10001（**不是 600** —— 否则设备绑定全挂）
- [ ] 密钥已备份到服务器之外的地方
- [ ] Cloudflare SSL 模式 = **Full (strict)**
- [ ] 服务器 SSH 禁止密码登录，改用密钥（`sudo sed -i 's/#PasswordAuthentication yes/PasswordAuthentication no/' /etc/ssh/sshd_config && sudo systemctl restart sshd`）
- [ ] 宝塔面板安全入口已修改，面板端口已改非 8888
- [ ] Cloudflare 开启了两步验证（2FA）
- [ ] `ufw` 已启用，只放行 22/80/443
