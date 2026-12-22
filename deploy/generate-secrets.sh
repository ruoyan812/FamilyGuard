#!/usr/bin/env bash
# 生成 FamilyGuard 生产环境所需的全部密钥，输出 deploy/.env 与 deploy/secrets/。
#
#   bash deploy/generate-secrets.sh
#   bash deploy/generate-secrets.sh --api-host api.my.com --admin-host admin.my.com
#
# 幂等：已存在的文件不会被覆盖（避免误轮换导致设备证书失效）。

set -euo pipefail

# 默认即本项目实际使用的域名；换成自己的域名时用 --api-host/--admin-host 覆盖。
API_HOST="api-familyguard.812669.xyz"
ADMIN_HOST="admin-familyguard.812669.xyz"
FORCE=0
while [[ $# -gt 0 ]]; do
  case "$1" in
    --api-host)   API_HOST="$2"; shift 2 ;;
    --admin-host) ADMIN_HOST="$2"; shift 2 ;;
    --force)      FORCE=1; shift ;;
    *) echo "未知参数: $1"; exit 1 ;;
  esac
done

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ENV_FILE="$SCRIPT_DIR/.env"
SECRET_DIR="$SCRIPT_DIR/secrets"
mkdir -p "$SECRET_DIR"

# API 容器以 uid/gid 10001 运行（见 src/backend/src/FamilyGuard.Api/Dockerfile）。
# CA 私钥通过 bind mount 进容器，bind mount 保留宿主属主 —— 若私钥是 0600 root:root，
# 容器内 appuser 就读不到，签发设备证书会抛 UnauthorizedAccessException（设备绑定全挂）。
# 因此私钥设为 root:10001 + 0640：宿主 root 可读写，容器内 appuser 按组可读。
API_GID="${API_GID:-10001}"

if [[ -f "$ENV_FILE" && $FORCE -eq 0 ]]; then
  echo "!! $ENV_FILE 已存在。如需重新生成请加 --force（注意：会更换 JWT/主密钥，导致已登录设备全部掉线）。"
  exit 1
fi

b64() { openssl rand -base64 "$1" | tr -d '\n'; }

JWT_SIGNING_KEY_B64="$(b64 48)"
MASTER_KEY_B64="$(b64 32)"
PG_PASSWORD="$(b64 24 | tr '/+' '_-')"

# ---- 设备 CA（自签，10 年有效）----
# 用配置文件提供 subject / extensions：避免 "/CN=..." 这类参数被 Git Bash 当成路径转换。
# 全部在 secrets 目录内用相对路径执行。
if [[ ! -f "$SECRET_DIR/device_ca_cert.pem" || ! -f "$SECRET_DIR/device_ca_key.pem" || $FORCE -eq 1 ]]; then
  (
    cd "$SECRET_DIR" || exit 1
    cat > .ca.cnf <<'EOF'
[req]
distinguished_name = dn
x509_extensions    = v3_ca
prompt             = no

[dn]
CN = FamilyGuard Device CA
O  = FamilyGuard

[v3_ca]
basicConstraints = critical,CA:TRUE
keyUsage         = critical,keyCertSign,cRLSign
subjectKeyIdentifier = hash
EOF
    openssl req -x509 -newkey rsa:4096 -sha256 -days 3650 -nodes \
      -keyout device_ca_key.pem -out device_ca_cert.pem -config .ca.cnf 2>/dev/null
    # RSA 私钥转 PKCS#8，.NET CreateFromPem 直接支持
    openssl pkcs8 -topk8 -nocrypt -in device_ca_key.pem -out device_ca_key.pkcs8.pem 2>/dev/null \
      && mv device_ca_key.pkcs8.pem device_ca_key.pem
    rm -f .ca.cnf device_ca_key.pkcs8.pem
  )
  echo "已生成设备 CA。"
else
  echo "复用已有设备 CA。"
fi
chmod 640 "$SECRET_DIR/device_ca_key.pem"
chmod 644 "$SECRET_DIR/device_ca_cert.pem"
# 属组设为容器内 appuser 的 gid（默认 10001）。组不存在时 chgrp 会失败，
# 此时提示用户手动执行，但不阻断密钥生成。
if ! chgrp "$API_GID" "$SECRET_DIR/device_ca_key.pem" 2>/dev/null; then
  echo "!! 未能把 CA 私钥属组设为 $API_GID（该组在宿主机上可能不存在）。"
  echo "   设备绑定会失败，请手动执行： chgrp $API_GID '$SECRET_DIR/device_ca_key.pem' && chmod 640 '$SECRET_DIR/device_ca_key.pem'"
fi

cat > "$ENV_FILE" <<EOF
# FamilyGuard 生产密钥 —— 由 generate-secrets.sh 生成，请勿提交到 Git
# 权限已设为 600

# 应用签名密钥（JWT）。轮换会让所有已登录设备掉线。
JWT_SIGNING_KEY_B64=$JWT_SIGNING_KEY_B64

# 主密钥：加密 TOTP 密钥 / 会话签名密钥。丢失将无法解密已存数据。
MASTER_KEY_B64=$MASTER_KEY_B64

JWT_ISSUER=https://$API_HOST
JWT_AUDIENCE=familyguard-clients

# 数据库
POSTGRES_DB=familyguard
POSTGRES_USER=fg
POSTGRES_PASSWORD=$PG_PASSWORD

# 对外地址
PUBLIC_API_BASE_URL=https://$API_HOST/v1
ADMIN_ORIGIN=https://$ADMIN_HOST
WS_ENDPOINT=wss://$API_HOST/v1/ws
EOF
chmod 600 "$ENV_FILE"

echo
echo "完成。"
echo "  密钥文件 : $ENV_FILE (600)"
echo "  设备 CA  : $SECRET_DIR/"
echo
echo "  API  地址 : https://$API_HOST"
echo "  控制台   : https://$ADMIN_HOST"
echo
echo "下一步：执行"
echo "  docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build"
