package com.familyguard.parent.api

import com.familyguard.parent.BuildConfig
import com.familyguard.parent.model.*
import io.ktor.client.*
import io.ktor.client.call.*
import io.ktor.client.engine.cio.*
import io.ktor.client.plugins.auth.*
import io.ktor.client.plugins.auth.providers.*
import io.ktor.client.plugins.contentnegotiation.*
import io.ktor.client.request.*
import io.ktor.http.*
import io.ktor.serialization.kotlinx.json.*
import kotlinx.serialization.json.Json

/**
 * 家长遥控端 API 客户端，映射 contracts/openapi.yaml。
 * access token 内存持有；refresh token 用 Android Keystore 加密存储（本骨架用接口抽象）。
 */
class ApiClient(private val tokenStore: TokenStore) {
    private val json = Json { ignoreUnknownKeys = true; isLenient = true }
    val client = HttpClient(CIO) {
        install(ContentNegotiation) { json(json) }
        install(Auth) {
            bearer {
                loadTokens {
                    tokenStore.getAccess()?.let { BearerTokens(it, tokenStore.getRefresh() ?: "") }
                }
                refreshTokens {
                    val refresh = tokenStore.getRefresh() ?: return@refreshTokens null
                    val pair = client.post("${BuildConfig.API_BASE_URL}/auth/token/refresh") {
                        setBody(RefreshRequest(refresh))
                        markAsRefreshTokenRequest()
                    }.body<TokenPair>()
                    tokenStore.save(pair.accessToken, pair.refreshToken)
                    BearerTokens(pair.accessToken, pair.refreshToken)
                }
            }
        }
    }

    private val base = BuildConfig.API_BASE_URL

    suspend fun login(email: String, password: String): LoginResult =
        client.post("$base/auth/login") { setBody(LoginRequest(email, password)) }.body()

    suspend fun verifyTotp(challengeId: String, code: String): TokenPair =
        client.post("$base/auth/totp/verify") { setBody(TotpVerifyRequest(challengeId, code)) }.body()

    suspend fun listDevices(): List<Device> = client.get("$base/devices").body()

    suspend fun createBinding(displayName: String, platform: String): BindingCode =
        client.post("$base/devices") { setBody(CreateBindingRequest(displayName, platform)) }.body()

    suspend fun setPassword(deviceId: String, password: String) {
        client.put("$base/devices/$deviceId/password") {
            contentType(ContentType.Application.Json)
            setBody(mapOf("password" to password))
        }
    }

    suspend fun remoteUnlock(deviceId: String, reason: String = "parent_remote"): CommandAck =
        client.post("$base/devices/$deviceId/commands/unlock") { setBody(mapOf("reason" to reason)) }.body()

    suspend fun timedLock(deviceId: String, minutes: Int): CommandAck =
        client.post("$base/devices/$deviceId/commands/lock") { setBody(mapOf("durationMinutes" to minutes)) }.body()

    suspend fun usageReport(from: String, to: String): List<UsageReport> =
        client.get("$base/reports/usage") { parameter("from", from); parameter("to", to) }.body()
}

interface TokenStore {
    fun getAccess(): String?
    fun getRefresh(): String?
    fun save(access: String, refresh: String)
    fun clear()
}
