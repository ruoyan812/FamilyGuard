# T0.1 分支策略

## 长期分支

| 分支 | 用途 | 保护 |
|---|---|---|
| `main` | 生产可发布状态，仅接受来自 `release/*` 与 `hotfix/*` 的合并 | 是：需 1 人 review + CI 通过 |
| `develop` | 集成分支，阶段成果汇总 | 是：需 CI 通过 |

## 短期分支

| 前缀 | 用途 | 示例 |
|---|---|---|
| `feature/` | 阶段内任务开发 | `feature/T0-2-openapi` |
| `spike/` | 技术验证（如 T5.1 防绕过弹窗） | `spike/T5-1-popup-bypass` |
| `release/` | 版本发布准备 | `release/v1.0.0` |
| `hotfix/` | 生产紧急修复 | `hotfix/T1-2-totp-bug` |

## 提交规范

采用 Conventional Commits：

```text
<type>(<scope>): <subject>

type: feat | fix | docs | chore | refactor | test | build | ci
scope: backend | agent-win | agent-linux | android | web | contracts | docs
```

示例：`docs(contracts): add OpenAPI spec for device binding`

## 阶段 0 提交节奏

每个任务（T0.1 ~ T0.6）独立提交并推送，便于回溯：

```text
docs(phase0): freeze tech stack and init repo/CI     # T0.1
docs(contracts): add REST OpenAPI 3.1 spec           # T0.2
docs(contracts): add WebSocket message protocol      # T0.3
feat(backend): add core data model and migrations    # T0.4
docs(security): add signing/TOTP/key-derivation spec # T0.5
feat(backend): scaffold ASP.NET Core API with HTTPS  # T0.6
```
