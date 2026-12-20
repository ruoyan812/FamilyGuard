#!/usr/bin/env python3
"""
校验 docker-compose 文件里的 build context / dockerfile / volumes 路径是否真实存在。

背景：compose 中所有相对路径都相对于「compose 文件所在目录」解析，
而不是命令行当前目录。写错一层就会在 `docker compose build` 时报
"lstat /opt/src: no such file or directory" 这类很难懂的错误。

校验三件事：
  1. build context / dockerfile / volume 源路径是否存在
  2. Dockerfile 里每条 COPY 的源路径是否都落在 context 内且真实存在
  3. context 是否被误设成仓库根的父目录（多跳了一层 `../..`）

用法：python deploy/validate-compose-paths.py
"""
import os
import re
import shlex
import sys

try:
    import yaml
except ImportError:
    print("需要 pyyaml：pip install pyyaml")
    sys.exit(2)

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
COMPOSE_DIR = os.path.join(ROOT, "deploy")
FILES = [
    "docker-compose.prod.yml",
    "docker-compose.staging.yml",
    "docker-compose.dev.yml",
]

# 只校验源路径；目标路径是容器内路径，不必存在于宿主机
COPY_RE = re.compile(r"^\s*COPY\s+(.+)$", re.IGNORECASE)


def dockerfile_copy_sources(dockerfile_path):
    """返回 Dockerfile 中所有 COPY 的源路径（排除以 -- 开头的 flag 和 --from= 的外部阶段）。"""
    srcs = []
    with open(dockerfile_path, encoding="utf-8") as fh:
        for line in fh:
            m = COPY_RE.match(line)
            if not m:
                continue
            rest = m.group(1)
            if "--from=" in rest:
                # 多阶段 COPY，源在另一个镜像里，不校验宿主机路径
                continue
            try:
                parts = shlex.split(rest)
            except ValueError:
                parts = rest.split()
            parts = [p for p in parts if not p.startswith("--")]
            if len(parts) < 2:
                continue
            srcs.extend(parts[:-1])  # 最后一个是目标
    return srcs


errors = []
checked = 0

for name in FILES:
    path = os.path.join(COMPOSE_DIR, name)
    if not os.path.exists(path):
        continue
    print(f"[{name}]")
    with open(path, encoding="utf-8") as fh:
        doc = yaml.safe_load(fh) or {}

    for svc_name, svc in (doc.get("services") or {}).items():
        build = svc.get("build") or {}
        ctx = build.get("context")
        if not ctx:
            continue
        resolved = os.path.normpath(os.path.join(COMPOSE_DIR, ctx))
        checked += 1

        if not os.path.isdir(resolved):
            errors.append(f"{name}/{svc_name}: build context 不存在 -> {resolved}")
            continue

        # 多跳一层的典型症状：context 被设成仓库根的父目录
        if resolved == os.path.dirname(ROOT):
            errors.append(
                f"{name}/{svc_name}: context 多跳了一层（{ctx}）→ 指向仓库根的父目录，应为 '..'"
            )

        df = build.get("dockerfile")
        if df:
            df_path = os.path.normpath(os.path.join(resolved, df))
            checked += 1
            if not os.path.isfile(df_path):
                errors.append(f"{name}/{svc_name}: dockerfile 不存在 -> {df_path}")
                continue
            print(f"  OK context/dockerfile {svc_name} -> {os.path.relpath(resolved, ROOT)}/{df}")

            # 关键校验：Dockerfile 的每条 COPY 源路径都必须存在于 context 内
            for src in dockerfile_copy_sources(df_path):
                if any(ch in src for ch in "*?["):
                    continue  # 通配符跳过
                target = os.path.normpath(os.path.join(resolved, src))
                checked += 1
                if not os.path.exists(target):
                    errors.append(
                        f"{name}/{svc_name}: Dockerfile COPY 的源在 context 内不存在 -> "
                        f"{src}  (解析为 {target}，context={resolved})"
                    )
        else:
            print(f"  OK context {svc_name} -> {os.path.relpath(resolved, ROOT)}")

        for vol in svc.get("volumes") or []:
            src = str(vol).split(":")[0]
            if src.startswith(("./", "../")):
                resolved_vol = os.path.normpath(os.path.join(COMPOSE_DIR, src))
                checked += 1
                if not os.path.exists(resolved_vol):
                    errors.append(f"{name}/{svc_name}: volume 源不存在 -> {resolved_vol}")
                else:
                    print(f"  OK volume {svc_name} -> {os.path.relpath(resolved_vol, ROOT)}")

print()
if errors:
    print("发现 %d 个问题：" % len(errors))
    for e in errors:
        print("  ✗ " + e)
    sys.exit(1)

print(f"全部通过（校验 {checked} 条路径）。")
