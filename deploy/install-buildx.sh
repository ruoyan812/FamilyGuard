#!/usr/bin/env bash
# 安装 Docker Buildx CLI 插件。
#
#   bash deploy/install-buildx.sh
#
# 背景：Docker Compose v2.37.0 起默认使用 Bake 构建器，而 Bake 依赖 buildx 插件。
# 缺失时会出现：
#   WARN[0138] Docker Compose is configured to build using Bake, but buildx isn't installed
#
# 宝塔安装的 Docker 通常来自 Ubuntu 源或第三方源，apt 里没有 docker-buildx-plugin，
# 所以这里直接下载官方二进制放到 CLI 插件目录（不碰 docker-ce 本体，无冲突风险）。

set -euo pipefail

# 按新到旧尝试；任一成功即可。compose 要求 >= 0.17.0
VERSIONS=(v0.39.1 v0.29.1 v0.19.3 v0.17.1)

case "$(uname -m)" in
  x86_64|amd64) ARCH=amd64 ;;
  aarch64|arm64) ARCH=arm64 ;;
  *) echo "不支持的架构: $(uname -m)"; exit 1 ;;
esac

# 官方源 + 国内镜像（GitHub 直连慢/断时自动回退）
MIRRORS=(
  "https://github.com/docker/buildx/releases/download"
  "https://ghfast.top/https://github.com/docker/buildx/releases/download"
  "https://gh-proxy.com/https://github.com/docker/buildx/releases/download"
)

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

echo "==> 架构: $ARCH"

BUILT=""
for v in "${VERSIONS[@]}"; do
  for m in "${MIRRORS[@]}"; do
    url="$m/$v/buildx-$v.linux-$ARCH"
    echo "==> 尝试 $url"
    if curl -fSL --connect-timeout 10 --max-time 180 -o "$TMP/buildx" "$url" 2>/dev/null \
       && [ -s "$TMP/buildx" ]; then
      BUILT="$v"
      break 2
    fi
  done
done

if [[ -z "$BUILT" ]]; then
  echo "!! 全部下载源都失败。若服务器无法访问 GitHub，可用备选方案："
  echo "   export COMPOSE_BAKE=false    # 强制使用经典构建器（本项目 Dockerfile 完全兼容）"
  exit 1
fi

chmod +x "$TMP/buildx"

# 装到系统级与用户级两个目录，兼容不同的 Docker CLI 搜索路径
for dir in /usr/local/lib/docker/cli-plugins "$HOME/.docker/cli-plugins"; do
  mkdir -p "$dir"
  cp "$TMP/buildx" "$dir/docker-buildx"
  chmod +x "$dir/docker-buildx"
done

echo
echo "==> 已安装 buildx $BUILT"
docker buildx version
echo
echo "验证 compose 是否还告警："
echo "  cd /opt/FamilyGuard && docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env build --dry-run 2>&1 | head -5"
