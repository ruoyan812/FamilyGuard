<script setup lang="ts">
import { ref, onMounted, onBeforeUnmount } from 'vue'
import QRCode from 'qrcode'
import { api, setTokens, clearTokens, hasSession, type Device } from './api'

const AUTHSYNC_URL = (import.meta.env.VITE_AUTHSYNC_URL as string | undefined)?.replace(/\/$/, '') || 'https://2fa.roooooyan.work'

const devices = ref<Device[]>([])
const mode = ref('per_device')
const error = ref('')
const loggedIn = ref(false)

const busy = ref(false)
const formError = ref('')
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
let importPopup: Window | null = null
let popupTimer: number | undefined

function showLogin(message = '') {
  loggedIn.value = false
  step.value = 'login'
  formError.value = message
  challengeId.value = ''
  code.value = ''
  enrollSecret.value = ''
  enrollUri.value = ''
  qrDataUrl.value = ''
  recoveryCodes.value = []
  authsyncImported.value = false
}

function onAuthsyncMessage(event: MessageEvent) {
  if (event.origin !== AUTHSYNC_URL) return
  if (event.data?.type !== 'authsync:imported' || !event.data.ok) return
  authsyncImported.value = true
  formError.value = 'AuthSync 导入成功。请继续用手机验证器或 AuthSync 中的验证码完成登录。'
  if (popupTimer) { window.clearInterval(popupTimer); popupTimer = undefined }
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
    error.value = text
  }
}

async function submitLogin() {
  busy.value = true
  formError.value = ''
  try {
    const result = await api.login(email.value, password.value)
    if (result.status === 'totp_required' && result.challengeId) {
      challengeId.value = result.challengeId
      enrollSecret.value = result.enroll?.secret ?? ''
      enrollUri.value = result.enroll?.otpauthUri ?? ''
      recoveryCodes.value = result.enroll?.recoveryCodes ?? []
      if (enrollUri.value) await buildQr(enrollUri.value)
      step.value = 'totp'
    } else {
      formError.value = '登录响应异常：' + result.status
    }
  } catch (e) {
    formError.value = String(e)
  } finally {
    busy.value = false
  }
}

async function submitTotp() {
  busy.value = true
  formError.value = ''
  try {
    const pair = await api.verifyTotp(challengeId.value, code.value)
    setTokens(pair.accessToken, pair.refreshToken)
    await load()
  } catch (e) {
    formError.value = String(e)
  } finally {
    busy.value = false
  }
}

async function buildQr(uri: string) {
  qrDataUrl.value = await QRCode.toDataURL(uri, { width: 260, margin: 1, errorCorrectionLevel: 'M' })
}

async function register() {
  busy.value = true
  formError.value = ''
  try {
    const enroll = await api.register(email.value, password.value)
    enrollSecret.value = enroll.secret
    enrollUri.value = enroll.otpauthUri
    recoveryCodes.value = enroll.recoveryCodes
    await buildQr(enroll.otpauthUri)
    step.value = 'enroll'
    formError.value = '注册成功。请先用手机扫码或在 AuthSync 中绑定，再点击下方「完成绑定，去登录」。'
  } catch (e) {
    formError.value = String(e)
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
    formError.value = '弹窗被浏览器拦截，请允许本站点弹出窗口后重试。'
    return
  }
  if (popupTimer) window.clearInterval(popupTimer)
  popupTimer = window.setInterval(() => {
    if (importPopup?.closed) {
      window.clearInterval(popupTimer)
      popupTimer = undefined
      if (!authsyncImported.value) formError.value = 'AuthSync 窗口已关闭但未确认导入，请重新打开或手动扫码。'
    }
  }, 1000)
}

function goLogin() {
  step.value = 'login'
  formError.value = ''
}

async function logout() {
  try { await api.logout() } catch { /* 忽略吊销失败 */ }
  clearTokens()
  devices.value = []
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
  <main>
    <h1>FamilyGuard 管理后台</h1>

    <section v-if="!loggedIn" class="auth">
      <h2>家长登录</h2>
      <p v-if="formError" class="hint">{{ formError }}</p>

      <template v-if="step === 'login'">
        <form @submit.prevent="submitLogin">
          <label>邮箱 <input v-model="email" type="email" required autocomplete="username" /></label>
          <label>密码 <input v-model="password" type="password" required autocomplete="current-password" /></label>
          <button type="submit" :disabled="busy">登录</button>
          <button type="button" :disabled="busy" @click="register">注册账号</button>
        </form>
      </template>

      <template v-else-if="step === 'enroll'">
        <div class="enroll-block">
          <h3>绑定两步验证</h3>
          <img v-if="qrDataUrl" :src="qrDataUrl" alt="TOTP 二维码" class="qr" />
          <p class="enroll">用手机验证码 App 扫描上方二维码，或手动输入密钥：<code>{{ enrollSecret }}</code></p>
          <p class="enroll"><a :href="enrollUri">otpauth 链接</a></p>
          <p v-if="recoveryCodes.length" class="enroll">
            恢复码（请妥善保存）：<code>{{ recoveryCodes.join(' ') }}</code>
          </p>
          <p>
            <button type="button" @click="openAuthsync">在 AuthSync 中绑定（弹窗导入）</button>
            <span v-if="authsyncImported" class="ok">已导入 AuthSync</span>
          </p>
          <p><button type="button" @click="goLogin">完成绑定，去登录</button></p>
        </div>
      </template>

      <template v-else>
        <div v-if="qrDataUrl" class="enroll-block">
          <p class="enroll">尚未绑定验证器？扫码添加：</p>
          <img :src="qrDataUrl" alt="TOTP 二维码" class="qr" />
        </div>
        <p v-if="enrollSecret" class="enroll">密钥：<code>{{ enrollSecret }}</code></p>
        <p v-if="recoveryCodes.length" class="enroll">
          恢复码：<code>{{ recoveryCodes.join(' ') }}</code>
        </p>
        <p v-if="authsyncImported" class="ok">已在 AuthSync 中导入，请用其中的验证码登录。</p>
        <form @submit.prevent="submitTotp">
          <label>验证码 <input v-model="code" inputmode="numeric" maxlength="6" required /></label>
          <button type="submit" :disabled="busy">验证并登录</button>
        </form>
      </template>
    </section>

    <template v-else>
      <p v-if="error" class="error">{{ error }}</p>
      <p><button @click="logout">退出登录</button></p>
      <section>
        <h2>限时模式</h2>
        <p>当前：{{ mode }} <button @click="switchMode">切换</button></p>
      </section>
      <section>
        <h2>设备</h2>
        <ul>
          <li v-for="d in devices" :key="d.id">
            {{ d.displayName }}（{{ d.platform }}）— {{ d.online ? '在线' : '离线' }}
          </li>
        </ul>
        <p v-if="!devices.length">暂无设备</p>
      </section>
    </template>
  </main>
</template>

<style>
main { max-width: 720px; margin: 40px auto; font-family: system-ui, sans-serif; }
.error { color: #c00; }
.hint { color: #444; }
.ok { color: #0a0; margin-left: 8px; }
.enroll { font-size: 0.9em; word-break: break-all; }
.enroll-block { margin: 12px 0; }
.qr { display: block; width: 260px; height: 260px; border: 1px solid #ddd; }
button { cursor: pointer; margin: 4px 4px 4px 0; }
label { display: block; margin: 8px 0; }
input { margin-left: 8px; }
</style>
