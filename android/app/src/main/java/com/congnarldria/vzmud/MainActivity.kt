package com.congnarldria.vzmud

import android.Manifest
import android.annotation.SuppressLint
import android.app.AlertDialog
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.view.View
import android.webkit.CookieManager
import android.widget.Button
import android.widget.FrameLayout
import android.widget.TextView
import androidx.activity.OnBackPressedCallback
import androidx.appcompat.app.AppCompatActivity
import androidx.core.app.ActivityCompat
import androidx.core.content.ContextCompat
import androidx.core.view.ViewCompat
import androidx.core.view.WindowInsetsCompat

class MainActivity : AppCompatActivity(), WebViewHolder.Listener {

    private lateinit var container: FrameLayout
    private lateinit var errorPanel: View
    private lateinit var errorText: TextView
    private lateinit var disconnectedPanel: View
    private var webView: android.webkit.WebView? = null
    private var askedNotifications = false

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)

        val root = findViewById<View>(R.id.root)
        ViewCompat.setOnApplyWindowInsetsListener(root) { v, insets ->
            val bars = insets.getInsets(
                WindowInsetsCompat.Type.systemBars() or WindowInsetsCompat.Type.displayCutout() or WindowInsetsCompat.Type.ime()
            )
            v.setPadding(bars.left, bars.top, bars.right, bars.bottom)
            insets
        }

        container = findViewById(R.id.webContainer)
        errorPanel = findViewById(R.id.errorPanel)
        errorText = findViewById(R.id.errorText)
        disconnectedPanel = findViewById(R.id.disconnectedPanel)

        findViewById<Button>(R.id.btnRetry).setOnClickListener {
            errorPanel.visibility = View.GONE
            WebViewHolder.reload()
        }
        findViewById<Button>(R.id.btnErrorSettings).setOnClickListener { openSettings() }
        findViewById<Button>(R.id.btnReconnect).setOnClickListener { reconnect() }
        findViewById<Button>(R.id.btnDisconnectedSettings).setOnClickListener { openSettings() }

        onBackPressedDispatcher.addCallback(this, object : OnBackPressedCallback(true) {
            override fun handleOnBackPressed() {
                val wv = webView
                if (wv != null && wv.canGoBack() && !WebViewHolder.disconnected) {
                    wv.goBack()
                } else {
                    // Keep the Activity (and WebView) alive instead of finishing it.
                    moveTaskToBack(true)
                }
            }
        })

        if (!Prefs.hasServerUrl(this)) {
            openSettings()
        }
    }

    override fun onResume() {
        super.onResume()
        if (!Prefs.hasServerUrl(this)) return
        attachWebView()
        if (WebViewHolder.disconnected) {
            disconnectedPanel.visibility = View.VISIBLE
            return
        }
        disconnectedPanel.visibility = View.GONE
        KeepAliveService.start(this)
        requestNotificationPermissionIfNeeded()
        maybeAskBatteryExemption()
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
    }

    private fun attachWebView() {
        val wv = WebViewHolder.obtain(this)
        webView = wv
        WebViewHolder.listener = this
        if (wv.parent == null) {
            container.addView(
                wv,
                FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT)
            )
        }
        val url = Prefs.serverUrl(this)
        if (!WebViewHolder.disconnected && WebViewHolder.loadedUrl != url) {
            errorPanel.visibility = View.GONE
            WebViewHolder.load(url)
        }
    }

    private fun reconnect() {
        WebViewHolder.disconnected = false
        disconnectedPanel.visibility = View.GONE
        errorPanel.visibility = View.GONE
        WebViewHolder.load(Prefs.serverUrl(this))
        KeepAliveService.start(this)
    }

    private fun openSettings() {
        startActivity(Intent(this, SettingsActivity::class.java))
    }

    // Never call webView.onPause() / pauseTimers(): the page and its WebSocket must keep
    // running while the app is in the background.
    override fun onPause() {
        CookieManager.getInstance().flush()
        super.onPause()
    }

    override fun onStop() {
        CookieManager.getInstance().flush()
        super.onStop()
    }

    override fun onDestroy() {
        WebViewHolder.detach(this)
        webView = null
        super.onDestroy()
    }

    override fun onLoadError(description: String) {
        runOnUiThread {
            if (WebViewHolder.disconnected) return@runOnUiThread
            errorText.text = getString(R.string.load_error_detail, Prefs.serverUrl(this), description)
            errorPanel.visibility = View.VISIBLE
        }
    }

    override fun onLoadOk() {
        runOnUiThread { errorPanel.visibility = View.GONE }
    }

    private fun requestNotificationPermissionIfNeeded() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU && !askedNotifications &&
            ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
        ) {
            askedNotifications = true
            ActivityCompat.requestPermissions(this, arrayOf(Manifest.permission.POST_NOTIFICATIONS), 10)
        }
    }

    private fun isBatteryExempt(): Boolean {
        val pm = getSystemService(POWER_SERVICE) as PowerManager
        return pm.isIgnoringBatteryOptimizations(packageName)
    }

    @SuppressLint("BatteryLife")
    private fun maybeAskBatteryExemption() {
        if (Prefs.batteryPromptShown(this) || isBatteryExempt()) return
        Prefs.setBatteryPromptShown(this)
        AlertDialog.Builder(this)
            .setTitle(R.string.battery_title)
            .setMessage(R.string.battery_message)
            .setPositiveButton(R.string.battery_allow) { _, _ -> requestBatteryExemption() }
            .setNegativeButton(R.string.battery_later, null)
            .show()
    }

    @SuppressLint("BatteryLife")
    fun requestBatteryExemption() {
        try {
            startActivity(
                Intent(android.provider.Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS)
                    .setData(Uri.parse("package:$packageName"))
            )
        } catch (e: Exception) {
            try {
                startActivity(Intent(android.provider.Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS))
            } catch (_: Exception) {
            }
        }
    }
}
