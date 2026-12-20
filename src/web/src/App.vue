<script setup lang="ts">
import { ref, onMounted } from 'vue'
import { api, setTokens, type Device } from './api'

const devices = ref<Device[]>([])
const mode = ref('per_device')
const error = ref('')

async function load() {
  try {
    devices.value = await api.devices()
    mode.value = (await api.getMode()).mode
  } catch (e) {
    error.value = String(e)
  }
}
onMounted(load)

async function switchMode() {
  const next = mode.value === 'per_device' ? 'global' : 'per_device'
  await api.setMode(next)
  mode.value = next
}

// 演示登录（真实环境通过登录页完成 TOTP）
async function demoLogin(email: string, password: string, code: string) {
  const result = await api.login(email, password)
  if (result.status === 'totp_required' && result.challengeId) {
    const pair = await api.verifyTotp(result.challengeId, code)
    setTokens(pair.accessToken, pair.refreshToken)
    await load()
  }
}
defineExpose({ demoLogin })
</script>

<template>
  <main>
    <h1>FamilyGuard 管理后台</h1>
    <p v-if="error" class="error">{{ error }}</p>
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
  </main>
</template>

<style>
main { max-width: 720px; margin: 40px auto; font-family: system-ui, sans-serif; }
.error { color: #c00; }
button { cursor: pointer; }
</style>
