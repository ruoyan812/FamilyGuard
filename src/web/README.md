# FamilyGuard Web 管理后台（T8 骨架）

家长控制台的 Web 端：登录 + TOTP、设备管理、模式切换、报表入口。复用后台 REST 契约。

## 构建（已验证）
```bash
npm install
npm run build   # vue-tsc 类型检查 + vite 生产构建
npm run dev     # 开发服务器，/v1 代理到 localhost:5080
```

## 已实现
- 类型化 API 客户端（含 401 自动刷新 token）
- 设备列表、模式切换、报表接口
- 登录 + TOTP 校验流程方法

## 待完成
- 完整登录页与 TOTP 输入 UI（`demoLogin` 为接入点）
- 设备添加向导（二维码）、设密码、策略编辑 UI
- 报表图表（V2）
- 生产 API 地址通过 `VITE_API_BASE_URL` 注入

## Windows 家长控制台
Windows 原生控制台与 Web 共享后端接口；其 GUI 骨架说明见 `src/backend/src/FamilyGuard.Agent.Core/SKELETON.md`。真实 Win32 构建需在 Windows 桌面环境完成。
