# FamilyGuard Android 遥控端（T7 骨架）

家长使用的遥控器，**不锁本机应用**。当前交付：项目骨架 + 类型化 API 客户端（映射 `contracts/openapi.yaml`）+ 设备列表/远程解锁/限时锁 UI 雏形 + Keystore 令牌存储。

## 已实现
- Kotlin + Jetpack Compose + Ktor 客户端结构
- 登录/TOTP/设备列表/绑定码/设密码/远程解锁/限时锁/报表 的 API 方法签名
- `AccessToken` 内存 + `RefreshToken` Android Keystore 加密存储抽象
- 自动刷新 bearer token

## 待平台环境完成（需 Android SDK，本工作区无）
- Gradle wrapper（`gradlew`）生成与真机/模拟器构建
- 扫码绑定（QR 扫描，可用 ML Kit Barcode）
- 生物识别快捷登录（Android BiometricPrompt）
- 完整 UI（设备添加向导、报表图表、模式切换）
- 接入 FCM 推送（可选）
- 混淆规则与签名配置

## 构建（在装有 Android Studio 的环境）
```bash
./gradlew assembleDebug
```
