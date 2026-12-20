package com.familyguard.parent.model

import kotlinx.serialization.Serializable

@Serializable
data class LoginRequest(val email: String, val password: String)

@Serializable
data class TotpVerifyRequest(val challengeId: String, val code: String)

@Serializable
data class RefreshRequest(val refreshToken: String)

@Serializable
data class TokenPair(val accessToken: String, val refreshToken: String, val expiresIn: Int)

@Serializable
data class LoginResult(
    val status: String,
    val tokens: TokenPair? = null,
    val enroll: TotpEnrollResponse? = null,
    val challengeId: String? = null
)

@Serializable
data class TotpEnrollResponse(
    val secret: String,
    val otpauthUri: String,
    val recoveryCodes: List<String> = emptyList()
)

@Serializable
data class Device(
    val id: String,
    val displayName: String,
    val platform: String,
    val status: String,
    val online: Boolean,
    val passwordConfigured: Boolean,
    val lastSeenAt: String? = null
)

@Serializable
data class CreateBindingRequest(val displayName: String, val platform: String)

@Serializable
data class BindingCode(val code: String, val qrPayload: String, val expiresAt: String)

@Serializable
data class CommandAck(val commandId: String, val status: String, val acceptedAt: String)

@Serializable
data class UsageReport(
    val deviceId: String,
    val date: String,
    val lockedMinutes: Int,
    val unlockedMinutes: Int,
    val quotaMinutes: Int
)
