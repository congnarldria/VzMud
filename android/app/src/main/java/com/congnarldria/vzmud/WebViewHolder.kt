package com.congnarldria.vzmud

import android.annotation.SuppressLint
import android.content.Context
import android.content.Intent
import android.content.MutableContextWrapper
import android.graphics.Color
import android.net.Uri
import android.os.Build
import android.os.Message
import android.view.ViewGroup
import android.webkit.CookieManager
import android.webkit.WebChromeClient
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebSettings
import android.webkit.WebView
import android.webkit.WebViewClient

/**
 * Owns the single game WebView for the whole process.
 *
 * The WebView is created with a MutableContextWrapper so it can outlive the
 * Activity: when the Activity is destroyed (for example reclaimed while the app
 * is in the background) the WebView is detached and kept here, and the next
 * Activity instance re-attaches it, so the page and its WebSocket survive.
 * The foreground service keeps the process itself alive.
 */
@SuppressLint("StaticFieldLeak")
object WebViewHolder {
    interface Listener {
        fun onLoadError(description: String)
        fun onLoadOk()
    }

    var webView: WebView? = null
        private set
    private var contextWrapper: MutableContextWrapper? = null
    var listener: Listener? = null

    /** URL currently loaded (or being loaded) in the WebView. */
    var loadedUrl: String? = null
        private set

    /** True after the notification's Disconnect action blanked the page. */
    var disconnected = false

    fun obtain(activity: Context): WebView {
        val existing = webView
        if (existing != null) {
            contextWrapper?.baseContext = activity
            (existing.parent as? ViewGroup)?.removeView(existing)
            return existing
        }
        val wrapper = MutableContextWrapper(activity)
        contextWrapper = wrapper
        val wv = WebView(wrapper)
        configure(wv)
        webView = wv
        return wv
    }

    @SuppressLint("SetJavaScriptEnabled")
    private fun configure(wv: WebView) {
        wv.setBackgroundColor(Color.parseColor("#0F1218"))
        wv.settings.apply {
            javaScriptEnabled = true
            // localStorage: the web client keeps its remember-me token here.
            domStorageEnabled = true
            @Suppress("DEPRECATION")
            databaseEnabled = true
            loadWithOverviewMode = true
            useWideViewPort = true
            setSupportMultipleWindows(true)
            javaScriptCanOpenWindowsAutomatically = true
            mediaPlaybackRequiresUserGesture = false
            cacheMode = WebSettings.LOAD_DEFAULT
            mixedContentMode = WebSettings.MIXED_CONTENT_COMPATIBILITY_MODE
        }
        CookieManager.getInstance().apply {
            setAcceptCookie(true)
            setAcceptThirdPartyCookies(wv, true)
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            // Do not let the system lower the renderer priority while the app is not visible.
            wv.setRendererPriorityPolicy(WebView.RENDERER_PRIORITY_IMPORTANT, false)
        }

        wv.webViewClient = object : WebViewClient() {
            private var mainFrameFailed = false

            override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest): Boolean {
                val url = request.url
                val scheme = url.scheme?.lowercase()
                if (scheme == "http" || scheme == "https" || scheme == "about") return false
                return openExternal(view.context, url)
            }

            override fun onPageStarted(view: WebView, url: String?, favicon: android.graphics.Bitmap?) {
                mainFrameFailed = false
            }

            override fun onReceivedError(view: WebView, request: WebResourceRequest, error: WebResourceError) {
                if (request.isForMainFrame) {
                    mainFrameFailed = true
                    listener?.onLoadError(error.description?.toString() ?: "")
                }
            }

            override fun onPageFinished(view: WebView, url: String?) {
                if (!mainFrameFailed && url != "about:blank") listener?.onLoadOk()
            }

            override fun onRenderProcessGone(view: WebView, detail: android.webkit.RenderProcessGoneDetail): Boolean {
                // Renderer died: drop this WebView so the Activity recreates it.
                destroy()
                listener?.onLoadError("renderer")
                return true
            }
        }

        wv.webChromeClient = object : WebChromeClient() {
            // target="_blank" links (e.g. the Scripting / protocol docs) open in the same WebView.
            override fun onCreateWindow(view: WebView, isDialog: Boolean, isUserGesture: Boolean, resultMsg: Message): Boolean {
                val transport = resultMsg.obj as? WebView.WebViewTransport ?: return false
                val temp = WebView(view.context)
                temp.webViewClient = object : WebViewClient() {
                    override fun shouldOverrideUrlLoading(v: WebView, request: WebResourceRequest): Boolean {
                        view.loadUrl(request.url.toString())
                        v.destroy()
                        return true
                    }
                }
                transport.webView = temp
                resultMsg.sendToTarget()
                return true
            }
        }
    }

    private fun openExternal(ctx: Context, uri: Uri): Boolean {
        return try {
            ctx.startActivity(Intent(Intent.ACTION_VIEW, uri).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
            true
        } catch (e: Exception) {
            true
        }
    }

    fun load(url: String) {
        disconnected = false
        loadedUrl = url
        webView?.loadUrl(url)
    }

    /** Forget which URL is loaded so the Activity loads the configured URL again. */
    fun markForReload() {
        loadedUrl = null
    }

    fun reload() {
        val url = loadedUrl
        disconnected = false
        if (url != null) webView?.loadUrl(url) else webView?.reload()
    }

    /** Called by the notification's Disconnect action: closes the page and its WebSocket. */
    fun disconnect() {
        disconnected = true
        webView?.loadUrl("about:blank")
    }

    /** Detach from the Activity without destroying the WebView. */
    fun detach(activity: Context) {
        val wv = webView ?: return
        (wv.parent as? ViewGroup)?.removeView(wv)
        contextWrapper?.baseContext = activity.applicationContext
        listener = null
    }

    fun destroy() {
        val wv = webView ?: return
        (wv.parent as? ViewGroup)?.removeView(wv)
        wv.destroy()
        webView = null
        contextWrapper = null
        loadedUrl = null
    }
}
