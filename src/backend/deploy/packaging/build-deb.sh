#!/usr/bin/env bash
# Build FamilyGuard Linux Agent .deb package (T6). Run on Debian/Ubuntu with dotnet SDK.
set -euo pipefail
PKG=familyguard-agent
VER=${1:-1.0.0}
ARCH=amd64
ROOT="$(pwd)/build/deb/$PKG"

dotnet publish ../../src/FamilyGuard.Agent.Linux/FamilyGuard.Agent.Linux.csproj \
  -c Release -r linux-x64 --self-contained true -o "$ROOT/usr/lib/familyguard"

mkdir -p "$ROOT/DEBIAN"
cat > "$ROOT/DEBIAN/control" <<EOF
Package: $PKG
Version: $VER
Section: utils
Priority: optional
Architecture: $ARCH
Depends: libsecret-1-0, libx11-6
Maintainer: FamilyGuard <admin@familyguard.example.com>
Description: FamilyGuard endpoint agent (popup-only app lock)
EOF

cat > "$ROOT/DEBIAN/postinst" <<'EOF'
#!/bin/sh
set -e
systemctl daemon-reload
systemctl enable familyguard-agent
systemctl start familyguard-agent
EOF
chmod 755 "$ROOT/DEBIAN/postinst"

mkdir -p "$ROOT/etc/systemd/system"
cp ../../src/FamilyGuard.Agent.Linux/familyguard-agent.service "$ROOT/etc/systemd/system/"

dpkg-deb --build "$ROOT" "familyguard-agent_${VER}_${ARCH}.deb"
echo "Built familyguard-agent_${VER}_${ARCH}.deb"
