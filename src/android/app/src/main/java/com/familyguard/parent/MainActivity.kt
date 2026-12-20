package com.familyguard.parent

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.familyguard.parent.api.ApiClient
import com.familyguard.parent.api.SecureTokenStore
import com.familyguard.parent.model.Device
import kotlinx.coroutines.launch

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val api = ApiClient(SecureTokenStore(applicationContext))
        setContent { MaterialTheme { DeviceListScreen(api) } }
    }
}

@Composable
fun DeviceListScreen(api: ApiClient) {
    var devices by remember { mutableStateOf<List<Device>>(emptyList()) }
    var error by remember { mutableStateOf<String?>(null) }
    val scope = rememberCoroutineScope()

    LaunchedEffect(Unit) {
        runCatching { api.listDevices() }
            .onSuccess { devices = it }
            .onFailure { error = it.message }
    }

    Column(Modifier.fillMaxSize().padding(16.dp)) {
        Text("FamilyGuard 设备", style = MaterialTheme.typography.headlineMedium)
        error?.let { Text("错误: $it", color = MaterialTheme.colorScheme.error) }
        devices.forEach { device ->
            Card(Modifier.fillMaxWidth().padding(vertical = 4.dp)) {
                Column(Modifier.padding(12.dp)) {
                    Text(device.displayName, style = MaterialTheme.typography.titleMedium)
                    Text("平台: ${device.platform} | 在线: ${device.online}")
                    Row {
                        Button(onClick = { scope.launch { runCatching { api.remoteUnlock(device.id) } } }) {
                            Text("远程解锁")
                        }
                        Spacer(Modifier.width(8.dp))
                        Button(onClick = { scope.launch { runCatching { api.timedLock(device.id, 30) } } }) {
                            Text("限时锁 30 分钟")
                        }
                    }
                }
            }
        }
    }
}
