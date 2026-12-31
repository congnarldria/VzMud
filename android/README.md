# VzMud Android app / VzMud Android 應用程式

A thin native Android wrapper around the VzMud web client. It shows the web
client (served on port 8080) full-screen in a WebView and runs a foreground
service so the game session stays connected when you switch to other apps.

這是 VzMud 網頁版的輕量 Android 外殼：用 WebView 全螢幕顯示 8080 埠的網頁版，
並以前景服務讓你切換到其他 App 時遊戲連線不會中斷。

Android only. / 僅支援 Android。

## Features / 功能

- Full-screen WebView with JavaScript, DOM storage (the remember-me token lives
  in `localStorage`) and cookies enabled.
- Configurable server URL. Default: `http://100.117.47.61:8080` (Tailscale).
  The settings screen is shown on first run and follows the system language;
  every label is bilingual English + 繁體中文.
- Cleartext HTTP/WS is allowed (`usesCleartextTraffic` plus a network security
  config), because the server is reached over plain http on a private
  Tailscale address.
- Foreground service (type `specialUse`) with an ongoing notification
  "VzMud connected / 已連線". Its actions:
  - **Disconnect / 中斷連線**: blanks the page (closing the WebSocket), releases
    the locks and stops the service. Opening the app again shows a Reconnect
    button.
  - **Server settings / 伺服器設定**: opens the settings screen.
- Partial wake lock and Wi-Fi lock while the service runs.
- Asks once, with an explanation dialog, to be exempted from battery
  optimization. The settings screen shows the current status and has a button
  to ask again.
- Back button: goes back in WebView history if possible, otherwise sends the
  app to the background without destroying it.
- `target="_blank"` links (for example the scripting/protocol docs) open in the
  same WebView.

## How background keep-alive works / 背景保持連線的原理

1. **The WebView is never paused.** `MainActivity` does not call
   `webView.onPause()` or `webView.pauseTimers()`, so JavaScript and the
   WebSocket keep running when the Activity is paused or stopped.
2. **A foreground service keeps the process alive.** `KeepAliveService` is a
   `specialUse` foreground service (`stopWithTask=false`), so Android treats the
   process as a foreground process and does not freeze or kill it as a cached
   app. `specialUse` is used instead of `dataSync` because Android 15 limits
   `dataSync` foreground services to 6 hours per day.
3. **The WebView outlives the Activity.** The WebView is held in a process-wide
   holder (`WebViewHolder`) created with a `MutableContextWrapper`. If Android
   destroys the Activity while the app is in the background, the WebView is
   detached and kept; the next Activity instance re-attaches the same WebView,
   so the page and its login survive.
4. **Renderer priority.** `setRendererPriorityPolicy(RENDERER_PRIORITY_IMPORTANT, false)`
   asks Android not to lower the WebView renderer priority while it is not
   visible.
5. **Locks.** A partial wake lock keeps the CPU from sleeping, and a Wi-Fi lock
   (`WIFI_MODE_FULL_LOW_LATENCY` on Android 10+) keeps Wi-Fi responsive while
   the screen is off.
6. **Battery exemption.** The app asks to ignore battery optimization, which
   reduces the chance that Doze or OEM battery savers restrict it.

## Known limitations / 已知限制

- **Not yet tested on a real phone.** The APK builds, is signed and its manifest
  was checked, but this build machine has no Android emulator (no KVM) and no
  device attached. Behaviour on the Sony XQ-FE72 still needs a hands-on check.
- **Sony STAMINA mode / OEM battery savers** can still kill background apps.
  Allow the battery-optimization exemption, turn off STAMINA mode for VzMud,
  and set the app's battery usage to "Unrestricted".
- **Force stop, swiping the app away in some OEM task killers, or "Disconnect"**
  ends the keep-alive. If the process is killed, the web client's own
  reconnect/resume (remember-me token) takes over the next time the app opens.
- **Hidden-page timer throttling.** Chromium marks a page that is not visible as
  hidden and may throttle its JavaScript timers (typically to about once per
  minute after a while in the background). WebSocket messages are events, not
  timers, so incoming game text should still be processed, but timer-based
  reconnect logic in the page may run late while backgrounded.
- **Notifications permission.** If the notification permission is denied, the
  service still runs, but the ongoing notification (and its Disconnect action)
  is hidden.
- **Screen off for a long time on mobile data.** The Wi-Fi lock only affects
  Wi-Fi; on mobile data the radio is managed by the system.
- The wake lock is held without a timeout while connected, which uses some
  battery. Use "Disconnect" when you are done playing.

## Build / 建置

Requirements: JDK 17 and the Android SDK (platform 36, build-tools 36.0.0).

```bash
cd android
echo "sdk.dir=/path/to/android-sdk" > local.properties   # or set ANDROID_HOME
./gradlew assembleRelease
```

Release signing reads `/workspace/vzmud-android-keystore/keystore.properties`
(outside this repository), or the path in the `VZMUD_KEYSTORE_PROPS`
environment variable / `-PvzmudKeystoreProps=<path>`. Without it the release
APK is left unsigned. Never commit the keystore or its passwords.

Output: `android/app/build/outputs/apk/release/app-release.apk`.

- applicationId: `com.congnarldria.vzmud`
- minSdk 26, targetSdk 36, compileSdk 36
- Kotlin, Android Gradle Plugin 8.11.1, Gradle 8.13 (wrapper)

## Install / 安裝

1. Download `VzMud-<version>.apk` from the GitHub Releases page.
2. Open the downloaded file on the phone. If asked, allow the browser or file
   manager to "install unknown apps".
3. If Google Play Protect warns about an app from an unknown developer, choose
   to install anyway.
4. Open VzMud, confirm the server URL (default `http://100.117.47.61:8080`),
   allow notifications, and allow the battery-optimization exemption.

1. 從 GitHub Releases 頁面下載 `VzMud-<版本>.apk`。
2. 在手機上開啟下載的檔案。若系統詢問，請允許瀏覽器或檔案管理程式「安裝未知的應用程式」。
3. 若 Google Play 保護機制提示來源不明的開發人員，選擇仍要安裝。
4. 開啟 VzMud，確認伺服器網址（預設 `http://100.117.47.61:8080`），允許通知，並允許忽略電池最佳化。
