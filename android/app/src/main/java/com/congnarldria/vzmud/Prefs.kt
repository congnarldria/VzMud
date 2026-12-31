package com.congnarldria.vzmud

import android.content.Context
import java.net.URI

/** Small SharedPreferences wrapper for the server URL and one-time prompts. */
object Prefs {
    const val DEFAULT_URL = "http://100.117.47.61:8080"

    private const val FILE = "vzmud_app"
    private const val KEY_URL = "server_url"
    private const val KEY_BATTERY_ASKED = "battery_prompt_shown"

    private fun prefs(ctx: Context) = ctx.getSharedPreferences(FILE, Context.MODE_PRIVATE)

    fun hasServerUrl(ctx: Context): Boolean = !prefs(ctx).getString(KEY_URL, null).isNullOrBlank()

    fun serverUrl(ctx: Context): String =
        prefs(ctx).getString(KEY_URL, null)?.takeIf { it.isNotBlank() } ?: DEFAULT_URL

    fun setServerUrl(ctx: Context, url: String) {
        prefs(ctx).edit().putString(KEY_URL, url).apply()
    }

    fun batteryPromptShown(ctx: Context): Boolean = prefs(ctx).getBoolean(KEY_BATTERY_ASKED, false)

    fun setBatteryPromptShown(ctx: Context) {
        prefs(ctx).edit().putBoolean(KEY_BATTERY_ASKED, true).apply()
    }

    /**
     * Normalises user input: trims, adds http:// when no scheme is given.
     * Returns null when the result is not a valid http(s) URL.
     */
    fun normalizeUrl(input: String): String? {
        var s = input.trim()
        if (s.isEmpty()) return null
        if (!s.contains("://")) s = "http://$s"
        return try {
            val uri = URI(s)
            val scheme = uri.scheme?.lowercase()
            if ((scheme != "http" && scheme != "https") || uri.host.isNullOrBlank()) null
            else s
        } catch (e: Exception) {
            null
        }
    }
}
