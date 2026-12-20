#!/usr/bin/env bash
# Build FamilyGuard Linux Agent .rpm package (T6). Run on Fedora/RHEL with rpmbuild + dotnet SDK.
set -euo pipefail
VER=${1:-1.0.0}
ROOT="$(pwd)/build/rpm"

dotnet publish ../../src/FamilyGuard.Agent.Linux/FamilyGuard.Agent.Linux.csproj \
  -c Release -r linux-x64 --self-contained true -o "$ROOT/opt/familyguard"

mkdir -p "$ROOT/BUILD" "$ROOT/RPMS" "$ROOT/SPECS" "$ROOT/SOURCES"
cat > "$ROOT/SPECS/familyguard-agent.spec" <<EOF
Name:           familyguard-agent
Version:        $VER
Release:        1%{?dist}
Summary:        FamilyGuard endpoint agent
License:        Proprietary
Requires:       libsecret, libX11
%description
FamilyGuard popup-only app-lock agent for Linux.
%install
mkdir -p %{buildroot}/opt/familyguard
cp -r $ROOT/opt/familyguard/* %{buildroot}/opt/familyguard/
mkdir -p %{buildroot}%{_unitdir}
cp ../../src/FamilyGuard.Agent.Linux/familyguard-agent.service %{buildroot}%{_unitdir}/
%files
/opt/familyguard
%{_unitdir}/familyguard-agent.service
%post
systemctl daemon-reload
systemctl enable --now familyguard-agent
EOF

rpmbuild --define "_topdir $ROOT" -bb "$ROOT/SPECS/familyguard-agent.spec"
echo "RPM built under $ROOT/RPMS"
