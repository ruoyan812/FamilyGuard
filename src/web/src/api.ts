// 后台 API 客户端，映射 contracts/openapi.yaml（V1 家长控制台）。
const BASE = import.meta.env.VITE_API_BASE_URL ?? '/v1'

let accessToken = ''
const refreshTokenKey = 'fg_refresh'

export function setTokens(access: string, refresh: string) {
  accessToken = access
  localStorage.setItem(refreshTokenKey, refresh)
}

export function hasSession(): boolean {
  return Boolean(localStorage.getItem(refreshTokenKey))
}

export function clearTokens() {
  accessToken = ''
  localStorage.removeItem(refreshTokenKey)
}

async function refresh(): Promise<boolean> {
  const refresh = localStorage.getItem(refreshTokenKey)
  if (!refresh) return false
  const res = await fetch(`${BASE}/auth/token/refresh`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ refreshToken: refresh })
  })
  if (!res.ok) return false
  const pair = await res.json()
  setTokens(pair.accessToken, pair.refreshToken)
  return true
}

function decodeError(raw: string): string {
  try {
    const parsed = JSON.parse(raw) as { message?: string; code?: string }
    if (parsed.message) return parsed.message
    if (parsed.code) return parsed.code
  } catch { /* 非 JSON 响应原样返回 */ }
  return raw
}

async function request<T>(path: string, init: RequestInit = {}, retry = true): Promise<T> {
  const headers = new Headers(init.headers)
  headers.set('Content-Type', 'application/json')
  if (accessToken) headers.set('Authorization', `Bearer ${accessToken}`)
  const res = await fetch(`${BASE}${path}`, { ...init, headers })
  if (res.status === 401 && retry && await refresh()) return request<T>(path, init, false)
  if (!res.ok) throw new Error(`API ${res.status}: ${decodeError(await res.text())}`)
  return res.status === 204 ? (undefined as T) : res.json()
}

export interface TotpEnroll {
  secret: string
  otpauthUri: string
  recoveryCodes: string[]
  challengeId: string
}

export interface TokenPair {
  accessToken: string
  refreshToken: string
  expiresIn: number
}

export const api = {
  register: (email: string, password: string) =>
    request<TotpEnroll>('/auth/register', {
      method: 'POST', body: JSON.stringify({ email, password })
    }),
  // 登录只需邮箱+密码，直接返回令牌；TOTP 仅用于找回密码。
  login: (email: string, password: string) =>
    request<{ status: string; tokens?: TokenPair }>('/auth/login', {
      method: 'POST', body: JSON.stringify({ email, password })
    }),
  confirmTotpBind: (challengeId: string, code: string) =>
    request<TokenPair>('/auth/totp/bind/confirm', {
      method: 'POST', body: JSON.stringify({ challengeId, code })
    }),
  recoverPassword: (email: string, totpCode: string, newPassword: string) =>
    request<TotpEnroll>('/auth/password/recover', {
      method: 'POST', body: JSON.stringify({ email, totpCode, newPassword })
    }),
  logout: () => request<void>('/auth/logout', { method: 'POST' }),
  devices: () => request<Device[]>('/devices'),
  setMode: (mode: string) => request('/policies/mode', { method: 'PUT', body: JSON.stringify({ mode }) }),
  getMode: () => request<{ mode: string }>('/policies/mode'),
  usage: (from: string, to: string) => request<UsageReport[]>(`/reports/usage?from=${from}&to=${to}`)
}

export interface Device {
  id: string
  displayName: string
  platform: string
  status: string
  online: boolean
  passwordConfigured: boolean
}
export interface UsageReport {
  deviceId: string
  date: string
  lockedMinutes: number
  unlockedMinutes: number
}
