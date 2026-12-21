<script setup lang="ts">
import { ref, onMounted, onBeforeUnmount, nextTick } from 'vue'
import QRCode from 'qrcode'
import { api, setTokens, clearTokens, hasSession, type Device } from './api'

const AUTHSYNC_URL = (import.meta.env.VITE_AUTHSYNC_URL as string | undefined)?.replace(/\/$/, '') || 'https://2fa.roooooyan.work'

const devices = ref<Device[]>([])
const mode = ref('per_device')
const loggedIn = ref(false)

const busy = ref(false)
const toastMsg = ref('')
const toastKind = ref<'error' | 'ok'>('ok')
let toastTimer: number | undefined

function showToast(text: string, kind: 'error' | 'ok' = 'ok') {
  if (!text) return
  toastMsg.value = text
  toastKind.value = kind
  if (toastTimer) window.clearTimeout(toastTimer)
  toastTimer = window.setTimeout(() => { toastMsg.value = '' }, 5000)
}

const email = ref('')
const password = ref('')
const code = ref('')
const step = ref<'login' | 'enroll' | 'totp' | 'recover'>('login')
const needsEnroll = ref(false)
const recoverCode = ref('')
const newPassword = ref('')
const challengeId = ref('')
const enrollSecret = ref('')
const enrollUri = ref('')
const qrDataUrl = ref('')
const recoveryCodes = ref<string[]>([])
const authsyncImported = ref(false)
const codeInput = ref<HTMLInputElement | null>(null)
let importPopup: Window | null = null
let popupTimer: number | undefined

function showLogin(message = '') {
  loggedIn.value = false
  step.value = 'login'
  challengeId.value = ''
  code.value = ''
  needsEnroll.value = false
  recoverCode.value = ''
  newPassword.value = ''
  enrollSecret.value = ''
  enrollUri.value = ''
  qrDataUrl.value = ''
  recoveryCodes.value = []
  authsyncImported.value = false
  if (message) showToast(message)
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
    showToast('AuthSync 导入失败：' + (event.data.error || '未知错误'), 'error')
    return
  }
  authsyncImported.value = true
  if (popupTimer) { window.clearInterval(popupTimer); popupTimer = undefined }

  if (step.value === 'enroll') {
    showToast('已从 AuthSync 导入，正在进入验证…')
    await submitLogin()
  } else {
    showToast('已从 AuthSync 导入，请输入其中的验证码。')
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
  if (toastTimer) window.clearTimeout(toastTimer)
})

async function load() {
  try {
    devices.value = await api.devices()
    mode.value = (await api.getMode()).mode
    loggedIn.value = true
  } catch (e) {
    const text = String(e)
    if (text.includes('API 401')) {
      clearTokens()
      showLogin('登录已失效，请重新登录。')
      return
    }
    showToast(text, 'error')
  }
}

async function submitLogin() {
  busy.value = true
  try {
    const result = await api.login(email.value, password.value)
    if (result.status === 'totp_required' && result.challengeId) {
      challengeId.value = result.challengeId
      // 只有后端返回 enroll（账号未绑定 TOTP）时才展示绑定区；
      // 已绑定账号只需输入验证码，避免出现空的二维码/密钥/跳转链接。
      needsEnroll.value = Boolean(result.enroll)
      enrollSecret.value = result.enroll?.secret ?? ''
      enrollUri.value = result.enroll?.otpauthUri ?? ''
      recoveryCodes.value = result.enroll?.recoveryCodes ?? []
      qrDataUrl.value = ''
      if (enrollUri.value) await buildQr(enrollUri.value)
      step.value = 'totp'
      if (authsyncImported.value) {
        await nextTick()
        codeInput.value?.focus()
      }
    } else {
      showToast('登录响应异常：' + result.status, 'error')
    }
  } catch (e) {
    showToast(String(e), 'error')
  } finally {
    busy.value = false
  }
}

async function submitTotp() {
  busy.value = true
  try {
    const pair = await api.verifyTotp(challengeId.value, code.value)
    setTokens(pair.accessToken, pair.refreshToken)
    closePopup()
    await load()
  } catch (e) {
    showToast(String(e), 'error')
  } finally {
    busy.value = false
  }
}

async function buildQr(uri: string) {
  qrDataUrl.value = await QRCode.toDataURL(uri, { width: 240, margin: 1, errorCorrectionLevel: 'M' })
}

async function register() {
  busy.value = true
  try {
    const enroll = await api.register(email.value, password.value)
    enrollSecret.value = enroll.secret
    enrollUri.value = enroll.otpauthUri
    recoveryCodes.value = enroll.recoveryCodes
    qrDataUrl.value = ''
    await buildQr(enroll.otpauthUri)
    needsEnroll.value = true
    step.value = 'enroll'
    showToast('账号已创建，请绑定两步验证后登录。')
  } catch (e) {
    showToast(String(e), 'error')
  } finally {
    busy.value = false
  }
}

function startRecover() {
  step.value = 'recover'
  recoverCode.value = ''
  newPassword.value = ''
}

async function submitRecover() {
  busy.value = true
  try {
    const enroll = await api.recoverPassword(email.value, recoverCode.value, newPassword.value)
    enrollSecret.value = enroll.secret
    enrollUri.value = enroll.otpauthUri
    recoveryCodes.value = enroll.recoveryCodes
    qrDataUrl.value = ''
    await buildQr(enroll.otpauthUri)
    authsyncImported.value = false
    needsEnroll.value = true
    password.value = newPassword.value
    newPassword.value = ''
    recoverCode.value = ''
    step.value = 'enroll'
    showToast('密码已重置，TOTP 密钥已更换，请重新绑定新的两步验证。')
  } catch (e) {
    showToast(String(e), 'error')
    recoverCode.value = ''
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
    showToast('弹窗被浏览器拦截，请允许本站点弹出窗口后重试。', 'error')
    return
  }
  if (popupTimer) window.clearInterval(popupTimer)
  popupTimer = window.setInterval(() => {
    if (importPopup?.closed) {
      window.clearInterval(popupTimer)
      popupTimer = undefined
      importPopup = null
      if (!authsyncImported.value) showToast('AuthSync 窗口已关闭但未确认导入，请重新打开或手动扫码。', 'error')
    }
  }, 1000)
}

function goLogin() {
  step.value = 'login'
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
    showToast(String(e), 'error')
  }
}
</script>

<template>
  <div class="page">
    <header class="topbar">
      <div class="brand">
        <span class="brand-mark">🏠</span>
        <span>FamilyGuard</span>
      </div>
      <span class="brand-sub">家长控制台</span>
    </header>

    <!-- 统一弹窗提示，5 秒自动关闭 -->
    <transition name="toast">
      <div v-if="toastMsg" class="toast" :class="toastKind === 'error' ? 'toast-error' : 'toast-ok'" role="status">
        <span class="toast-icon">{{ toastKind === 'error' ? '⚠️' : '✅' }}</span>
        <span>{{ toastMsg }}</span>
      </div>
    </transition>

    <main class="shell">
      <section v-if="!loggedIn" class="auth-card">
        <div class="card-head">
          <h1>{{ step === 'login' ? '欢迎回来' : step === 'enroll' ? '绑定两步验证' : step === 'recover' ? '找回密码' : '输入验证码' }}</h1>
          <p class="subtitle">
            {{ step === 'login' ? '登录以管理家庭设备与使用策略' : step === 'enroll' ? '扫码或在 AuthSync 中导入，保护你的账号' : step === 'recover' ? '输入邮箱、当前验证码与新密码以重置' : '打开验证器或 AuthSync，输入当前 6 位验证码' }}
          </p>
        </div>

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
          <button class="link-btn" type="button" :disabled="busy" @click="startRecover">忘记密码？</button>
          <button class="btn btn-ghost" type="button" :disabled="busy" @click="register">注册账号</button>
        </form>

        <form v-else-if="step === 'recover'" class="form" @submit.prevent="submitRecover">
          <label class="field">
            <span>邮箱</span>
            <input v-model="email" type="email" required autocomplete="username" placeholder="you@example.com" />
          </label>
          <label class="field">
            <span>当前 TOTP 验证码</span>
            <input v-model="recoverCode" inputmode="numeric" maxlength="6" required placeholder="6 位数字" class="code-input" />
          </label>
          <label class="field">
            <span>新密码</span>
            <input v-model="newPassword" type="password" required autocomplete="new-password" placeholder="至少 8 位，含两类字符" />
          </label>
          <button class="btn btn-primary" type="submit" :disabled="busy">{{ busy ? '重置中…' : '验证并重置密码' }}</button>
          <button class="btn btn-ghost" type="button" :disabled="busy" @click="goLogin">返回登录</button>
        </form>

        <template v-else>
          <template v-if="needsEnroll">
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
              <button class="btn btn-outline" type="button" @click="openAuthsync">在 AuthSync 中绑定</button>
              <span v-if="authsyncImported" class="badge">已导入</span>
              <span class="muted">弹窗导入后自动进入验证码</span>
            </div>

            <p v-if="recoveryCodes.length" class="recovery">
              恢复码（请妥善保存）：<code>{{ recoveryCodes.join(' ') }}</code>
            </p>
          </template>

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
.page { min-height: 100vh; background: linear-gradient(135deg, #ecfeff 0%, #f0fdfa 45%, #e0f2fe 100%); color: #0f172a; font-family: system-ui, -apple-system, "Segoe UI", sans-serif; }
.topbar { display: flex; align-items: center; justify-content: space-between; padding: 14px 28px; background: rgba(255,255,255,.72); border-bottom: 1px solid #cdeee9; backdrop-filter: blur(8px); }
.brand { display: flex; align-items: center; gap: 10px; font-weight: 700; font-size: 18px; }
.brand-mark { display: inline-flex; align-items: center; justify-content: center; width: 36px; height: 36px; border-radius: 10px; background: linear-gradient(135deg, #0d9488, #0284c7); font-size: 20px; }
.brand-sub { color: #0f766e; font-size: 13px; }
.shell { max-width: 680px; margin: 0 auto; padding: 40px 20px 64px; }
.auth-card, .dash { background: #fff; border: 1px solid #cdeee9; border-radius: 18px; padding: 30px; box-shadow: 0 14px 40px rgba(13,148,136,.10); }
.card-head { margin-bottom: 22px; }
h1 { font-size: 24px; margin: 0 0 6px; color: #0f766e; }
.subtitle { color: #64748b; font-size: 14px; margin: 0; }
.form { display: flex; flex-direction: column; gap: 14px; margin-top: 8px; }
.field { display: flex; flex-direction: column; gap: 6px; font-size: 13px; color: #475569; }
.field input { width: 100%; padding: 12px 14px; border: 1px solid #bfe5df; border-radius: 10px; font-size: 15px; outline: none; transition: border-color .15s, box-shadow .15s; }
.field input:focus { border-color: #0d9488; box-shadow: 0 0 0 3px rgba(13,148,136,.15); }
.code-input { letter-spacing: 8px; font-size: 20px; text-align: center; }
.btn { border: 0; border-radius: 10px; padding: 11px 18px; font-size: 14px; font-weight: 600; cursor: pointer; transition: transform .1s, filter .15s; }
.btn:disabled { opacity: .6; cursor: not-allowed; }
.btn:not(:disabled):active { transform: translateY(1px); }
.btn-primary { background: linear-gradient(135deg, #0d9488, #0284c7); color: #fff; }
.btn-primary:not(:disabled):hover { filter: brightness(1.05); }
.btn-ghost { background: #f0fdfa; color: #0f766e; }
.btn-ghost:hover { background: #ccfbf1; }
.link-btn { align-self: flex-start; background: none; border: 0; padding: 0; color: #0284c7; font-size: 13px; cursor: pointer; }
.link-btn:hover { text-decoration: underline; }
.btn-outline { background: #fff; color: #0f766e; border: 1px solid #99e6dc; }
.btn-outline:hover { background: #f0fdfa; }
.btn.small { padding: 6px 12px; font-size: 13px; }
.bind-card { display: flex; gap: 22px; align-items: center; background: #f0fdfa; border: 1px solid #cdeee9; border-radius: 14px; padding: 18px; }
.qr-wrap { flex: 0 0 auto; background: #fff; padding: 10px; border-radius: 12px; border: 1px solid #cdeee9; }
.qr { display: block; width: 200px; height: 200px; }
.bind-info { min-width: 0; }
.tip { margin: 0 0 10px; font-size: 14px; color: #475569; }
.secret { display: block; word-break: break-all; font-size: 13px; background: #ccfbf1; color: #115e59; padding: 8px 10px; border-radius: 8px; }
.link { display: inline-block; margin-top: 10px; font-size: 13px; color: #0284c7; }
.authsync-row { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; margin-top: 18px; }
.badge { background: #ccfbf1; color: #0f766e; font-size: 12px; padding: 3px 9px; border-radius: 999px; }
.muted { color: #94a3b8; font-size: 13px; }
.recovery { font-size: 12px; color: #64748b; background: #fffbeb; border: 1px solid #fde68a; padding: 10px; border-radius: 8px; }
.recovery code { word-break: break-all; }
.dash-head { display: flex; align-items: flex-start; justify-content: space-between; margin-bottom: 20px; }
.panel { border: 1px solid #cdeee9; border-radius: 14px; margin-top: 16px; overflow: hidden; }
.panel-title { background: #f0fdfa; padding: 12px 18px; font-weight: 600; font-size: 14px; border-bottom: 1px solid #cdeee9; }
.panel-body { padding: 18px; }
.mode-tag { display: inline-block; background: #ccfbf1; color: #0f766e; padding: 5px 12px; border-radius: 8px; margin-right: 12px; font-size: 14px; }
.devices { list-style: none; margin: 0; padding: 0; }
.devices li { display: flex; align-items: center; gap: 12px; padding: 10px 0; border-bottom: 1px solid #f0fdfa; }
.devices li:last-child { border-bottom: 0; }
.dev-name { font-weight: 600; }
.dev-meta { color: #94a3b8; font-size: 13px; }
.dev-status { margin-left: auto; font-size: 12px; padding: 2px 9px; border-radius: 999px; }
.dev-status.on { background: #ccfbf1; color: #0f766e; }
.dev-status.off { background: #f1f5f9; color: #64748b; }
.toast { position: fixed; top: 76px; left: 50%; transform: translateX(-50%); z-index: 1000; display: flex; align-items: center; gap: 10px; max-width: min(90vw, 520px); padding: 12px 18px; border-radius: 12px; font-size: 14px; box-shadow: 0 10px 30px rgba(15,23,42,.18); }
.toast-ok { background: #0f766e; color: #fff; }
.toast-error { background: #fff; color: #b91c1c; border: 1px solid #fecaca; }
.toast-icon { font-size: 16px; }
.toast-enter-active, .toast-leave-active { transition: opacity .25s, transform .25s; }
.toast-enter-from, .toast-leave-to { opacity: 0; transform: translate(-50%, -12px); }
@media (max-width: 560px) { .bind-card { flex-direction: column; } .qr { width: 180px; height: 180px; } }
</style>
