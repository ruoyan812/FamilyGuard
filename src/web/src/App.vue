<script setup lang="ts">
import { ref, onMounted } from 'vue'
import { api, setTokens, clearTokens, hasSession, type Device } from './api'

const devices = ref<Device[]>([])
const mode = ref('per_device')
const error = ref('')
const loggedIn = ref(false)

const busy = ref(false)
const formError = ref('')
const email = ref('')
const password = ref('')
const code = ref('')
const step = ref<'login' | 'totp'>('login')
const challengeId = ref('')
const enrollSecret = ref('')
const enrollUri = ref('')
const recoveryCodes = ref<string[]>([])

function showLogin(message = '') {
  loggedIn.value = false
  step.value = 'login'
  formError.value = message
  challengeId.value = ''
  code.value = ''
}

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

onMounted(() => {
  if (hasSession()) load()
  else showLogin()
})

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

async function register() {
  busy.value = true
  formError.value = ''
  try {
    const enroll = await api.register(email.value, password.value)
    enrollSecret.value = enroll.secret
    enrollUri.value = enroll.otpauthUri
    recoveryCodes.value = enroll.recoveryCodes
    formError.value = '注册成功。请用 Google Authenticator 扫描下方 otpauth 链接或手动输入密钥绑定后，再输入验证码完成登录。'
  } catch (e) {
    formError.value = String(e)
  } finally {
    busy.value = false
  }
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

      <template v-else>
        <p v-if="enrollSecret" class="enroll">
          首次绑定 TOTP：密钥 <code>{{ enrollSecret }}</code><br />
          <a :href="enrollUri">otpauth 链接（用验证器 App 打开）</a>
        </p>
        <p v-if="recoveryCodes.length" class="enroll">
          恢复码（请妥善保存）：<code>{{ recoveryCodes.join(' ') }}</code>
        </p>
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
.enroll { font-size: 0.9em; word-break: break-all; }
button { cursor: pointer; margin: 4px 4px 4px 0; }
label { display: block; margin: 8px 0; }
input { margin-left: 8px; }
</style>
