package com.congnarldria.vzmud

import android.annotation.SuppressLint
import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.os.PowerManager
import android.widget.Button
import android.widget.EditText
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AppCompatActivity
import androidx.core.view.ViewCompat
import androidx.core.view.WindowInsetsCompat

/** Server URL settings; also shown on first run. Follows the system language. */
class SettingsActivity : AppCompatActivity() {

    private lateinit var urlInput: EditText
    private lateinit var batteryStatus: TextView

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_settings)

        val root = findViewById<android.view.View>(R.id.settingsRoot)
        ViewCompat.setOnApplyWindowInsetsListener(root) { v, insets ->
            val bars = insets.getInsets(
                WindowInsetsCompat.Type.systemBars() or WindowInsetsCompat.Type.displayCutout() or WindowInsetsCompat.Type.ime()
            )
            v.setPadding(bars.left + v.paddingLeft, bars.top + v.paddingTop, bars.right + v.paddingRight, bars.bottom + v.paddingBottom)
            insets
        }

        urlInput = findViewById(R.id.inputUrl)
        batteryStatus = findViewById(R.id.batteryStatus)
        urlInput.setText(Prefs.serverUrl(this))

        keepDefaultOnFirstRunBack()
        findViewById<Button>(R.id.btnSave).setOnClickListener { save() }
        findViewById<Button>(R.id.btnBattery).setOnClickListener { requestBatteryExemption() }
    }

    override fun onResume() {
        super.onResume()
        val pm = getSystemService(POWER_SERVICE) as PowerManager
        batteryStatus.setText(
            if (pm.isIgnoringBatteryOptimizations(packageName)) R.string.battery_status_exempt
            else R.string.battery_status_optimized
        )
    }

    private fun save() {
        val url = Prefs.normalizeUrl(urlInput.text.toString())
        if (url == null) {
            Toast.makeText(this, R.string.invalid_url, Toast.LENGTH_LONG).show()
            return
        }
        val changed = url != Prefs.serverUrl(this) || !Prefs.hasServerUrl(this)
        Prefs.setServerUrl(this, url)
        if (changed || WebViewHolder.disconnected) {
            WebViewHolder.disconnected = false
            WebViewHolder.markForReload()
        }
        startActivity(Intent(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP))
        finish()
    }

    @SuppressLint("BatteryLife")
    private fun requestBatteryExemption() {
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

    private fun keepDefaultOnFirstRunBack() {
        onBackPressedDispatcher.addCallback(this, object : androidx.activity.OnBackPressedCallback(true) {
            override fun handleOnBackPressed() {
                if (!Prefs.hasServerUrl(this@SettingsActivity)) {
                    // First run: leaving without saving keeps the default server.
                    Prefs.setServerUrl(this@SettingsActivity, Prefs.DEFAULT_URL)
                }
                isEnabled = false
                onBackPressedDispatcher.onBackPressed()
            }
        })
    }
}
