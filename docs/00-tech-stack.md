# T0.1 技术栈冻结

> 状态：已冻结（Phase 0 基线）。变更需走决策记录，并重新评估受影响任务的人天。

## 冻结决策

| 层 | 选型 | 理由 |
|---|---|---|
| 公网后台 | **.NET 10 / ASP.NET Core**（C#） | 当前环境已装 .NET 10 SDK；与 Windows Agent 同语言，可共享契约模型与签名代码；原生支持 WebSocket、Identity、OpenAPI |
| 数据库 | **PostgreSQL 16** | 事务可靠、JSONB 适合策略文档、审计分区成熟 |
| 缓存 / 消息 | **Redis 7** | 设备在线状态、会话、幂等键、实时同步广播 |
| Windows Agent | **C# / .NET 10**（Windows Service + WinForms/WPF 托盘 + 全屏弹窗） | 与后台同语言；Windows Hello 通过 `Windows.Security.Credentials` / CNG 访问 TPM |
| Linux Agent | **C# / .NET 10**（自包含单文件发布 + systemd） | 与 Windows Agent 共享核心逻辑；避免引入第二套语言；deb/rpm 用单文件二进制打包 |
| Android 遥控端 | **Kotlin + Jetpack Compose** | 官方现代栈；V1 仅遥控端，无本机管控逻辑 |
| Web 管理后台 | **Vue 3 + TypeScript + Vite** | 环境已装 Node 24；轻量、上手快 |
| 实时通道 | **WebSocket**（ASP.NET Core 原生） | 设备长连接、指令下发、状态上报 |
| API 契约 | **OpenAPI 3.1**（YAML） | 三端可生成 stub，作为唯一事实源 |
| CI/CD | **GitHub Actions** | 仓库已在 GitHub，零额外基建 |
| 容器 | **Docker + Compose**（仅用于环境编排） | dev/staging/prod 配置统一 |

## 与原假设的差异

`List.md` 中的假设为「后台 Go + Linux Agent Go」。因当前构建环境未安装 Go SDK，且 .NET 10 可用，冻结为全 C# 栈。影响：

- 后台、Windows Agent、Linux Agent 共享 C# 核心库，实际降低总工作量。
- 需为 Linux Agent 验证 .NET 自包含发布在目标发行版上的兼容性（计入 T6.4 风险）。

## 分支策略

见 `docs/01-branch-strategy.md`。

## 决策记录模板

后续技术栈变更请追加到本文件末尾：

```text
日期 | 变更项 | 原因 | 影响任务 | 决策人
```
