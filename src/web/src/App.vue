<script setup lang="ts">
import { ref, onMounted, onBeforeUnmount, nextTick } from 'vue'
import QRCode from 'qrcode'
import { api, setTokens, clearTokens, hasSession, type Device } from './api'

const AUTHSYNC_URL = (import.meta.env.VITE_AUTHSYNC_URL as string | undefined)?.replace(/\/$/, '') || 'https://2fa.roooooyan.work'

const devices = ref<Device[]>([])
const mode = ref('per_device')
const error = ref('')
const loggedIn = ref(false)

const busy = ref(false)
const formError = ref('')
const notice = ref('')
const email = ref('')
const password = ref('')
const code = ref('')
const step = ref<'login' | 'enroll' | 'totp'>('login')
const challengeId = ref('')
const enrollSecret = ref('')
const enrollUri = ref('')
const qrDataUrl = ref('')
const recoveryCodes = ref<string[]>([])
const authsyncImported = ref(false)
const codeInput = ref<HTMLInputElement | null>(null)
let importPopup: Window | null = null
let popupTimer: number | undefined

function setMessage(text: string, kind: 'error' | 'notice' = 'error') {
  formError.value = kind === 'error' ? text : ''
  notice.value = kind === 'notice' ? text : ''
}

function showLogin(message = '') {
  loggedIn.value = false
  step.value = 'login'
  setMessage(message)
  challengeId.value = ''
  code.value = ''
  enrollSecret.value = ''
  enrollUri.value = ''
  qrDataUrl.value = ''
  recoveryCodes.value = []
  authsyncImported.value = false
}

function closePopup() {
  if (popupTimer) { window.clearInterval(popupTimer); popupTimer = undefined }
  if (importPopup && !importPopup.closed) {
    try { importPopup.close() } catch { /* 忽略 */ }
  }
  importPopup = null
}

async function onAuthsyncMessage(event: MessageEvent) {
  if (event.origin !== AUTHSYNC_URL) return
  if (event.data?.type !== 'authsync:imported') return
  if (!event.data.ok) {
    setMessage('AuthSync 导入失败：' + (event.data.error || '未知错误'))
    return
  }
  authsyncImported.value = true
  if (popupTimer) { window.clearInterval(popupTimer); popupTimer = undefined }

  // 注册后的 enroll 阶段还没有 challengeId：自动登录拿到 challenge，再进入验证码输入
  if (step.value === 'enroll') {
    setMessage('已从 AuthSync 导入，正在进入验证…', 'notice')
    await submitLogin()
  } else {
    setMessage('已从 AuthSync 导入，请输入 AuthSync 中显示的验证码。', 'notice')
    await nextTick()
    codeInput.value?.focus()
  }
}

onMounted(() => {
  window.addEventListener('message', onAuthsyncMessage)
  if (hasSession()) load()
  else showLogin()
})

onBeforeUnmount(() => {
  window.removeEventListener('message', onAuthsyncMessage)
  if (popupTimer) window.clearInterval(popupTimer)
})

async function load() {
  try {
    devices.value = await api.devices()
    mode.value = (await api.getMode()).mode
    loggedIn.value = true
    error.value = ''
  } catch (e) {
    const text = String(e)
    if (text.includes('API 401')) {
      clearTokens()
      showLogin('登录已失效，请重新登录。')
      return
    }
    setMessage(text)
  }
}

async function submitLogin() {
  busy.value = true
  setMessage('')
  try {
    const result = await api.login(email.value, password.value)
    if (result.status === 'totp_required' && result.challengeId) {
      challengeId.value = result.challengeId
      enrollSecret.value = result.enroll?.secret ?? enrollSecret.value
      enrollUri.value = result.enroll?.otpauthUri ?? enrollUri.value
      recoveryCodes.value = result.enroll?.recoveryCodes ?? recoveryCodes.value
      if (enrollUri.value && !qrDataUrl.value) await buildQr(enrollUri.value)
      step.value = 'totp'
      if (authsyncImported.value) {
        setMessage('请输入 AuthSync 中显示的 6 位验证码。', 'notice')
        await nextTick()
        codeInput.value?.focus()
      }
    } else {
      setMessage('登录响应异常：' + result.status)
    }
  } catch (e) {
    setMessage(String(e))
  } finally {
    busy.value = false
  }
}

async function submitTotp() {
  busy.value = true
  setMessage('')
  try {
    const pair = await api.verifyTotp(challengeId.value, code.value)
    setTokens(pair.accessToken, pair.refreshToken)
    closePopup()
    await load()
  } catch (e) {
    setMessage(String(e))
  } finally {
    busy.value = false
  }
}

async function buildQr(uri: string) {
  qrDataUrl.value = await QRCode.toDataURL(uri, { width: 240, margin: 1, errorCorrectionLevel: 'M' })
}

async function register() {
  busy.value = true
  setMessage('')
  try {
    const enroll = await api.register(email.value, password.value)
    enrollSecret.value = enroll.secret
    enrollUri.value = enroll.otpauthUri
    recoveryCodes.value = enroll.recoveryCodes
    qrDataUrl.value = ''
    await buildQr(enroll.otpauthUri)
    step.value = 'enroll'
    setMessage('账号已创建，请绑定两步验证后登录。', 'notice')
  } catch (e) {
    setMessage(String(e))
  } finally {
    busy.value = false
  }
}

function openAuthsync() {
  if (!enrollUri.value) return
  const params = new URLSearchParams()
  params.set('import', enrollUri.value)
  params.set('parent', location.origin)
  const url = `${AUTHSYNC_URL}/#${params.toString()}`
  importPopup = window.open(url, 'authsync-import', 'width=480,height=760')
  if (!importPopup) {
    setMessage('弹窗被浏览器拦截，请允许本站点弹出窗口后重试。')
    return
  }
  if (popupTimer) window.clearInterval(popupTimer)
  popupTimer = window.setInterval(() => {
    if (importPopup?.closed) {
      window.clearInterval(popupTimer)
      popupTimer = undefined
      importPopup = null
      if (!authsyncImported.value) setMessage('AuthSync 窗口已关闭但未确认导入，请重新打开或手动扫码。')
    }
  }, 1000)
}

function goLogin() {
  step.value = 'login'
  setMessage('')
}

async function logout() {
  try { await api.logout() } catch { /* 忽略吊销失败 */ }
  clearTokens()
  devices.value = []
  closePopup()
  showLogin('已退出登录。')
}

async function switchMode() {
  try {
    const next = mode.value === 'per_device' ? 'global' : 'per_device'
    await api.setMode(next)
    mode.value = next
  } catch (e) {
    error.value = String(e)
  }
}
</script>

<template>
  <div class="page">
    <header class="topbar">
      <div class="brand">
        <span class="brand-mark">FG</span>
        <span>FamilyGuard</span>
      </div>
      <span class="brand-sub">家长控制台</span>
    </header>

    <main class="shell">
      <section v-if="!loggedIn" class="auth-card">
        <div class="card-head">
          <h1>{{ step === 'login' ? '欢迎回来' : step === 'enroll' ? '绑定两步验证' : '输入验证码' }}</h1>
          <p class="subtitle">
            {{ step === 'login' ? '登录以管理家庭设备与使用策略' : step === 'enroll' ? '扫码或在 AuthSync 中导入，保护你的账号' : '打开验证器或 AuthSync，输入当前 6 位验证码' }}
          </p>
        </div>

        <p v-if="formError" class="msg msg-error">{{ formError }}</p>
        <p v-if="notice" class="msg msg-ok">{{ notice }}</p>

        <!-- 登录 -->
        <form v-if="step === 'login'" class="form" @submit.prevent="submitLogin">
          <label class="field">
            <span>邮箱</span>
            <input v-model="email" type="email" required autocomplete="username" placeholder="you@example.com" />
          </label>
          <label class="field">
            <span>密码</span>
            <input v-model="password" type="password" required autocomplete="current-password" placeholder="输入密码" />
          </label>
          <button class="btn btn-primary" type="submit" :disabled="busy">{{ busy ? '请稍候…' : '登录' }}</button>
          <button class="btn btn-ghost" type="button" :disabled="busy" @click="register">注册账号</button>
        </form>

        <!-- 绑定（enroll 与 totp 共用） -->
        <template v-else>
          <div class="bind-card">
            <div class="qr-wrap">
              <img v-if="qrDataUrl" :src="qrDataUrl" alt="TOTP 二维码" class="qr" />
            </div>
            <div class="bind-info">
              <p class="tip">用验证器 App 扫描二维码，或手动输入密钥：</p>
              <code class="secret">{{ enrollSecret }}</code>
              <a v-if="enrollUri" class="link" :href="enrollUri">otpauth 链接</a>
            </div>
          </div>

          <div class="authsync-row">
            <button class="btn btn-outline" type="button" @click="openAuthsync">
              在 AuthSync 中绑定
            </button>
            <span v-if="authsyncImported" class="badge">已导入</span>
            <span class="muted">弹窗导入后自动进入验证码</span>
          </div>

          <p v-if="recoveryCodes.length" class="recovery">
            恢复码（请妥善保存）：<code>{{ recoveryCodes.join(' ') }}</code>
          </p>

          <form v-if="step === 'totp'" class="form" @submit.prevent="submitTotp">
            <label class="field">
              <span>验证码</span>
              <input ref="codeInput" v-model="code" inputmode="numeric" maxlength="6" required placeholder="6 位数字" class="code-input" />
            </label>
            <button class="btn btn-primary" type="submit" :disabled="busy">{{ busy ? '验证中…' : '验证并登录' }}</button>
          </form>

          <button v-if="step === 'enroll'" class="btn btn-ghost" type="button" @click="goLogin">完成绑定，去登录</button>
        </template>
      </section>

      <section v-else class="dash">
        <div class="dash-head">
          <div>
            <h1>控制台</h1>
            <p class="subtitle">家庭设备与使用策略概览</p>
          </div>
          <button class="btn btn-ghost" @click="logout">退出登录</button>
        </div>

        <p v-if="error" class="msg msg-error">{{ error }}</p>

        <div class="panel">
          <div class="panel-title">限时模式</div>
          <div class="panel-body">
            <span class="mode-tag">{{ mode }}</span>
            <button class="btn btn-outline small" @click="switchMode">切换</button>
          </div>
        </div>

        <div class="panel">
          <div class="panel-title">设备</div>
          <div class="panel-body">
            <ul v-if="devices.length" class="devices">
              <li v-for="d in devices" :key="d.id">
                <span class="dev-name">{{ d.displayName }}</span>
                <span class="dev-meta">{{ d.platform }}</span>
                <span class="dev-status" :class="d.online ? 'on' : 'off'">{{ d.online ? '在线' : '离线' }}</span>
              </li>
            </ul>
            <p v-else class="muted">暂无设备</p>
          </div>
        </div>
      </section>
    </main>
  </div>
</template>

<style>
:root { color-scheme: light; }
* { box-sizing: border-box; }
body { margin: 0; }
.page { min-height: 100vh; background: linear-gradient(135deg, #eef2ff 0%, #f8fafc 45%, #e0f2fe 100%); color: #0f172a; font-family: system-ui, -apple-system, "Segoe UI", sans-serif; }
.topbar { display: flex; align-items: center; justify-content: space-between; padding: 14px 28px; background: rgba(255,255,255,.7); border-bottom: 1px solid #e2e8f0; backdrop-filter: blur(8px); }
.brand { display: flex; align-items: center; gap: 10px; font-weight: 700; font-size: 18px; }
.brand-mark { display: inline-flex; align-items: center; justify-content: center; width: 34px; height: 34px; border-radius: 10px; background: linear-gradient(135deg, #4f46e5, #0ea5e9); color: #fff; font-size: 13px; letter-spacing: .5px; }
.brand-sub { color: #64748b; font-size: 13px; }
.shell { max-width: 680px; margin: 0 auto; padding: 40px 20px 64px; }
.auth-card, .dash { background: #fff; border: 1px solid #e2e8f0; border-radius: 18px; padding: 30px; box-shadow: 0 12px 40px rgba(15,23,42,.08); }
.card-head { margin-bottom: 22px; }
h1 { font-size: 24px; margin: 0 0 6px; }
.subtitle { color: #64748b; font-size: 14px; margin: 0; }
.form { display: flex; flex-direction: column; gap: 14px; margin-top: 8px; }
.field { display: flex; flex-direction: column; gap: 6px; font-size: 13px; color: #475569; }
.field input { width: 100%; padding: 12px 14px; border: 1px solid #cbd5e1; border-radius: 10px; font-size: 15px; outline: none; transition: border-color .15s, box-shadow .15s; }
.field input:focus { border-color: #6366f1; box-shadow: 0 0 0 3px rgba(99,102,241,.15); }
.code-input { letter-spacing: 8px; font-size: 20px; text-align: center; }
.btn { border: 0; border-radius: 10px; padding: 11px 18px; font-size: 14px; font-weight: 600; cursor: pointer; transition: transform .1s, filter .15s; }
.btn:disabled { opacity: .6; cursor: not-allowed; }
.btn:not(:disabled):active { transform: translateY(1px); }
.btn-primary { background: linear-gradient(135deg, #4f46e5, #0ea5e9); color: #fff; }
.btn-primary:not(:disabled):hover { filter: brightness(1.05); }
.btn-ghost { background: #f1f5f9; color: #334155; }
.btn-ghost:hover { background: #e2e8f0; }
.btn-outline { background: #fff; color: #4338ca; border: 1px solid #c7d2fe; }
.btn-outline:hover { background: #eef2ff; }
.btn.small { padding: 6px 12px; font-size: 13px; }
.bind-card { display: flex; gap: 22px; align-items: center; background: #f8fafc; border: 1px solid #e2e8f0; border-radius: 14px; padding: 18px; }
.qr-wrap { flex: 0 0 auto; background: #fff; padding: 10px; border-radius: 12px; border: 1px solid #e2e8f0; }
.qr { display: block; width: 200px; height: 200px; }
.bind-info { min-width: 0; }
.tip { margin: 0 0 10px; font-size: 14px; color: #475569; }
.secret { display: block; word-break: break-all; font-size: 13px; background: #eef2ff; color: #3730a3; padding: 8px 10px; border-radius: 8px; }
.link { display: inline-block; margin-top: 10px; font-size: 13px; color: #2563eb; }
.authsync-row { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; margin-top: 18px; }
.badge { background: #dcfce7; color: #15803d; font-size: 12px; padding: 3px 9px; border-radius: 999px; }
.muted { color: #94a3b8; font-size: 13px; }
.recovery { font-size: 12px; color: #64748b; background: #fffbeb; border: 1px solid #fde68a; padding: 10px; border-radius: 8px; }
.recovery code { word-break: break-all; }
.msg { padding: 10px 14px; border-radius: 10px; font-size: 13px; margin: 0 0 16px; }
.msg-error { background: #fef2f2; color: #b91c1c; border: 1px solid #fecaca; }
.msg-ok { background: #f0fdf4; color: #15803d; border: 1px solid #bbf7d0; }
.dash-head { display: flex; align-items: flex-start; justify-content: space-between; margin-bottom: 20px; }
.panel { border: 1px solid #e2e8f0; border-radius: 14px; margin-top: 16px; overflow: hidden; }
.panel-title { background: #f8fafc; padding: 12px 18px; font-weight: 600; font-size: 14px; border-bottom: 1px solid #e2e8f0; }
.panel-body { padding: 18px; }
.mode-tag { display: inline-block; background: #eef2ff; color: #4338ca; padding: 5px 12px; border-radius: 8px; margin-right: 12px; font-size: 14px; }
.devices { list-style: none; margin: 0; padding: 0; }
.devices li { display: flex; align-items: center; gap: 12px; padding: 10px 0; border-bottom: 1px solid #f1f5f9; }
.devices li:last-child { border-bottom: 0; }
.dev-name { font-weight: 600; }
.dev-meta { color: #94a3b8; font-size: 13px; }
.dev-status { margin-left: auto; font-size: 12px; padding: 2px 9px; border-radius: 999px; }
.dev-status.on { background: #dcfce7; color: #15803d; }
.dev-status.off { background: #f1f5f9; color: #64748b; }
@media (max-width: 560px) { .bind-card { flex-direction: column; } .qr { width: 180px; height: 180px; } }
</style>
