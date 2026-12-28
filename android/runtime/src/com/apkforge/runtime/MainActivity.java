package com.apkforge.runtime;

import android.Manifest;
import android.annotation.SuppressLint;
import android.app.Activity;
import android.app.AlertDialog;
import android.app.DownloadManager;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.DialogInterface;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.os.Handler;
import android.os.Looper;
import android.os.VibrationEffect;
import android.os.Vibrator;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.view.Window;
import android.view.WindowManager;
import android.view.animation.AlphaAnimation;
import android.view.animation.Animation;
import android.webkit.DownloadListener;
import android.webkit.GeolocationPermissions;
import android.webkit.JavascriptInterface;
import android.webkit.JsPromptResult;
import android.webkit.JsResult;
import android.webkit.PermissionRequest;
import android.webkit.URLUtil;
import android.webkit.ValueCallback;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceError;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;

import org.json.JSONObject;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;

public class MainActivity extends Activity {

    private static final String VIRTUAL_HOST = "appassets.apkforge.local";
    private static final String VIRTUAL_ORIGIN = "https://" + VIRTUAL_HOST + "/";
    private static final int REQ_FILE_CHOOSER = 1001;
    private static final int REQ_RUNTIME_PERM = 1002;

    private FrameLayout rootLayout;
    private WebView webView;
    private FrameLayout customViewContainer;
    private View customView;
    private WebChromeClient.CustomViewCallback customViewCallback;
    private LinearLayout splashView;

    private ValueCallback<Uri[]> filePathCallback;
    private PermissionRequest pendingWebPermission;
    private GeolocationPermissions.Callback pendingGeoCallback;
    private String pendingGeoOrigin;

    // Runtime configuration loaded from assets/apkforge_config.json
    private String cfgAppName = "ApkForge App";
    private String cfgVersionName = "1.0";
    private int cfgVersionCode = 1;
    private String cfgMode = "local";
    private String cfgStartUrl = "";
    private String cfgEntryFile = "index.html";
    private String cfgStatusBarColor = "#0B1110";
    private String cfgNavBarColor = "#0B1110";
    private boolean cfgFullscreen = false;
    private boolean cfgKeepScreenOn = false;
    private boolean cfgZoomEnabled = false;
    private boolean cfgBackHistory = true;
    private boolean cfgSplashEnabled = true;
    private String cfgSplashColor = "#0B1110";
    private int cfgSplashDurationMs = 450;
    private String cfgCustomUserAgent = "";

    private boolean splashDismissed = false;
    private long lastBackPressMs = 0L;

    @SuppressLint({"SetJavaScriptEnabled", "AddJavascriptInterface"})
    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        loadConfig();
        applyWindowStyling();

        rootLayout = new FrameLayout(this);
        rootLayout.setBackgroundColor(parseColorSafe(cfgSplashColor, 0xFF0B1110));

        webView = new WebView(this);
        webView.setBackgroundColor(parseColorSafe(cfgSplashColor, 0xFF0B1110));
        configureWebView(webView);

        rootLayout.addView(webView, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT));

        customViewContainer = new FrameLayout(this);
        customViewContainer.setBackgroundColor(Color.BLACK);
        customViewContainer.setVisibility(View.GONE);
        rootLayout.addView(customViewContainer, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT));

        if (cfgSplashEnabled) {
            splashView = createSplashOverlay();
            rootLayout.addView(splashView, new FrameLayout.LayoutParams(
                    ViewGroup.LayoutParams.MATCH_PARENT,
                    ViewGroup.LayoutParams.MATCH_PARENT));
        }

        setContentView(rootLayout);

        if ("url".equalsIgnoreCase(cfgMode) && cfgStartUrl != null && cfgStartUrl.trim().length() > 0) {
            webView.loadUrl(cfgStartUrl.trim());
        } else {
            String entry = (cfgEntryFile == null || cfgEntryFile.trim().isEmpty()) ? "index.html" : cfgEntryFile.trim();
            while (entry.startsWith("/")) entry = entry.substring(1);
            webView.loadUrl(VIRTUAL_ORIGIN + entry);
        }

        // Safety timeout so splash never lingers forever
        if (cfgSplashEnabled) {
            new Handler(Looper.getMainLooper()).postDelayed(new Runnable() {
                @Override
                public void run() {
                    dismissSplash();
                }
            }, Math.max(400, cfgSplashDurationMs + 1200));
        }
    }

    private void loadConfig() {
        try (InputStream is = getAssets().open("apkforge_config.json")) {
            byte[] data = readAllBytes(is);
            JSONObject obj = new JSONObject(new String(data, StandardCharsets.UTF_8));
            cfgAppName = obj.optString("appName", cfgAppName);
            cfgVersionName = obj.optString("versionName", cfgVersionName);
            cfgVersionCode = obj.optInt("versionCode", cfgVersionCode);
            cfgMode = obj.optString("mode", cfgMode);
            cfgStartUrl = obj.optString("startUrl", cfgStartUrl);
            cfgEntryFile = obj.optString("entryFile", cfgEntryFile);
            cfgStatusBarColor = obj.optString("statusBarColor", cfgStatusBarColor);
            cfgNavBarColor = obj.optString("navBarColor", cfgNavBarColor);
            cfgFullscreen = obj.optBoolean("fullscreen", cfgFullscreen);
            cfgKeepScreenOn = obj.optBoolean("keepScreenOn", cfgKeepScreenOn);
            cfgZoomEnabled = obj.optBoolean("zoomEnabled", cfgZoomEnabled);
            cfgBackHistory = obj.optBoolean("backButtonHistory", cfgBackHistory);
            cfgSplashEnabled = obj.optBoolean("splashEnabled", cfgSplashEnabled);
            cfgSplashColor = obj.optString("splashColor", cfgSplashColor);
            cfgSplashDurationMs = obj.optInt("splashDurationMs", cfgSplashDurationMs);
            cfgCustomUserAgent = obj.optString("customUserAgent", cfgCustomUserAgent);
        } catch (Exception ignored) {
        }
    }

    @SuppressWarnings("deprecation")
    private void applyWindowStyling() {
        Window win = getWindow();
        if (cfgKeepScreenOn) {
            win.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        }
        if (cfgFullscreen) {
            win.addFlags(WindowManager.LayoutParams.FLAG_FULLSCREEN);
            applyImmersiveUi();
        } else {
            win.addFlags(WindowManager.LayoutParams.FLAG_DRAWS_SYSTEM_BAR_BACKGROUNDS);
            win.clearFlags(WindowManager.LayoutParams.FLAG_TRANSLUCENT_STATUS);
            int sbColor = parseColorSafe(cfgStatusBarColor, 0xFF0B1110);
            int nbColor = parseColorSafe(cfgNavBarColor, 0xFF0B1110);
            win.setStatusBarColor(sbColor);
            win.setNavigationBarColor(nbColor);

            int flags = win.getDecorView().getSystemUiVisibility();
            if (isLightColor(sbColor)) {
                flags |= View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR;
            } else {
                flags &= ~View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR;
            }
            if (Build.VERSION.SDK_INT >= 26) {
                if (isLightColor(nbColor)) {
                    flags |= View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR;
                } else {
                    flags &= ~View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR;
                }
            }
            win.getDecorView().setSystemUiVisibility(flags);
        }
    }

    @SuppressWarnings("deprecation")
    private void applyImmersiveUi() {
        getWindow().getDecorView().setSystemUiVisibility(
                View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY
                        | View.SYSTEM_UI_FLAG_LAYOUT_STABLE
                        | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION
                        | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN
                        | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION
                        | View.SYSTEM_UI_FLAG_FULLSCREEN
        );
    }

    @Override
    public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        if (hasFocus && cfgFullscreen) {
            applyImmersiveUi();
        }
    }

    private LinearLayout createSplashOverlay() {
        LinearLayout ll = new LinearLayout(this);
        ll.setOrientation(LinearLayout.VERTICAL);
        ll.setGravity(Gravity.CENTER);
        int bg = parseColorSafe(cfgSplashColor, 0xFF0B1110);
        ll.setBackgroundColor(bg);

        float d = getResources().getDisplayMetrics().density;
        ImageView iv = new ImageView(this);
        int iconResId = getApplicationInfo().icon;
        if (iconResId != 0) {
            iv.setImageResource(iconResId);
        } else {
            try (InputStream is = getAssets().open("www/icon.png")) {
                Bitmap b = BitmapFactory.decodeStream(is);
                if (b != null) iv.setImageBitmap(b);
            } catch (Exception ignored) {}
        }
        LinearLayout.LayoutParams ip = new LinearLayout.LayoutParams((int) (88 * d), (int) (88 * d));
        ip.bottomMargin = (int) (18 * d);
        ll.addView(iv, ip);

        TextView tv = new TextView(this);
        tv.setText(cfgAppName);
        tv.setTextSize(20f);
        tv.setTextColor(isLightColor(bg) ? 0xFF111A17 : 0xFFF2F7F5);
        tv.setGravity(Gravity.CENTER);
        ll.addView(tv);

        return ll;
    }

    private void dismissSplash() {
        if (splashDismissed || splashView == null) return;
        splashDismissed = true;
        AlphaAnimation fade = new AlphaAnimation(1f, 0f);
        fade.setDuration(260);
        fade.setFillAfter(true);
        fade.setAnimationListener(new Animation.AnimationListener() {
            @Override public void onAnimationStart(Animation animation) {}
            @Override public void onAnimationRepeat(Animation animation) {}
            @Override
            public void onAnimationEnd(Animation animation) {
                if (splashView != null) {
                    splashView.setVisibility(View.GONE);
                    rootLayout.removeView(splashView);
                    splashView = null;
                }
            }
        });
        splashView.startAnimation(fade);
    }

    @SuppressLint({"SetJavaScriptEnabled", "AddJavascriptInterface"})
    private void configureWebView(WebView wv) {
        WebSettings s = wv.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setDatabaseEnabled(true);
        s.setAllowFileAccess(true);
        s.setAllowContentAccess(true);
        s.setMediaPlaybackRequiresUserGesture(false);
        s.setJavaScriptCanOpenWindowsAutomatically(true);
        s.setSupportZoom(cfgZoomEnabled);
        s.setBuiltInZoomControls(cfgZoomEnabled);
        s.setDisplayZoomControls(false);
        s.setLoadWithOverviewMode(true);
        s.setUseWideViewPort(true);
        s.setGeolocationEnabled(true);
        s.setCacheMode(WebSettings.LOAD_DEFAULT);
        s.setMixedContentMode(WebSettings.MIXED_CONTENT_COMPATIBILITY_MODE);
        if (cfgCustomUserAgent != null && cfgCustomUserAgent.trim().length() > 0) {
            s.setUserAgentString(cfgCustomUserAgent.trim());
        }

        wv.addJavascriptInterface(new ApkForgeBridge(), "ApkForge");

        wv.setWebViewClient(new WebViewClient() {
            @Override
            public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
                Uri uri = request.getUrl();
                if (uri != null && VIRTUAL_HOST.equalsIgnoreCase(uri.getHost())) {
                    return serveAsset(uri.getPath());
                }
                return super.shouldInterceptRequest(view, request);
            }

            @Override
            public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                Uri uri = request.getUrl();
                if (uri == null) return false;
                String scheme = uri.getScheme() == null ? "" : uri.getScheme().toLowerCase(Locale.ROOT);
                if ("http".equals(scheme) || "https".equals(scheme)) {
                    if (VIRTUAL_HOST.equalsIgnoreCase(uri.getHost())) return false;
                    if ("url".equalsIgnoreCase(cfgMode)) return false;
                    // Open external web links in system browser if local app links outside
                    try {
                        startActivity(new Intent(Intent.ACTION_VIEW, uri));
                        return true;
                    } catch (Exception ignored) {
                        return false;
                    }
                }
                try {
                    startActivity(new Intent(Intent.ACTION_VIEW, uri));
                    return true;
                } catch (Exception ignored) {
                    return true;
                }
            }

            @Override
            public void onPageFinished(WebView view, String url) {
                super.onPageFinished(view, url);
                if (cfgSplashEnabled) {
                    new Handler(Looper.getMainLooper()).postDelayed(new Runnable() {
                        @Override public void run() { dismissSplash(); }
                    }, Math.max(80, cfgSplashDurationMs));
                }
            }

            @Override
            public void onReceivedError(WebView view, WebResourceRequest request, WebResourceError error) {
                super.onReceivedError(view, request, error);
                if (request != null && request.isForMainFrame() && "url".equalsIgnoreCase(cfgMode)) {
                    // Fallback to bundled offline page if present
                    try (InputStream is = getAssets().open("www/index.html")) {
                        view.loadUrl(VIRTUAL_ORIGIN + "index.html");
                    } catch (Exception ignored) {
                    }
                }
            }
        });

        wv.setWebChromeClient(new WebChromeClient() {
            @Override
            public boolean onShowFileChooser(WebView w, ValueCallback<Uri[]> callback, FileChooserParams params) {
                if (filePathCallback != null) filePathCallback.onReceiveValue(null);
                filePathCallback = callback;
                try {
                    Intent intent = params.createIntent();
                    startActivityForResult(intent, REQ_FILE_CHOOSER);
                    return true;
                } catch (Exception e) {
                    filePathCallback = null;
                    return false;
                }
            }

            @Override
            public void onPermissionRequest(final PermissionRequest request) {
                List<String> needed = new ArrayList<>();
                for (String res : request.getResources()) {
                    if (PermissionRequest.RESOURCE_VIDEO_CAPTURE.equals(res)) {
                        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) {
                            needed.add(Manifest.permission.CAMERA);
                        }
                    } else if (PermissionRequest.RESOURCE_AUDIO_CAPTURE.equals(res)) {
                        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
                            needed.add(Manifest.permission.RECORD_AUDIO);
                        }
                    }
                }
                if (needed.isEmpty()) {
                    runOnUiThread(new Runnable() {
                        @Override public void run() { request.grant(request.getResources()); }
                    });
                } else {
                    pendingWebPermission = request;
                    requestPermissions(needed.toArray(new String[0]), REQ_RUNTIME_PERM);
                }
            }

            @Override
            public void onGeolocationPermissionsShowPrompt(String origin, GeolocationPermissions.Callback callback) {
                if (checkSelfPermission(Manifest.permission.ACCESS_FINE_LOCATION) == PackageManager.PERMISSION_GRANTED) {
                    callback.invoke(origin, true, false);
                } else {
                    pendingGeoOrigin = origin;
                    pendingGeoCallback = callback;
                    requestPermissions(new String[]{Manifest.permission.ACCESS_FINE_LOCATION}, REQ_RUNTIME_PERM);
                }
            }

            @Override
            public void onShowCustomView(View view, CustomViewCallback callback) {
                if (customView != null) {
                    callback.onCustomViewHidden();
                    return;
                }
                customView = view;
                customViewCallback = callback;
                customViewContainer.addView(view);
                customViewContainer.setVisibility(View.VISIBLE);
                webView.setVisibility(View.GONE);
                applyImmersiveUi();
            }

            @Override
            public void onHideCustomView() {
                if (customView == null) return;
                customViewContainer.removeView(customView);
                customViewContainer.setVisibility(View.GONE);
                customView = null;
                if (customViewCallback != null) customViewCallback.onCustomViewHidden();
                webView.setVisibility(View.VISIBLE);
                applyWindowStyling();
            }

            @Override
            public boolean onJsAlert(WebView view, String url, String message, final JsResult result) {
                new AlertDialog.Builder(MainActivity.this)
                        .setTitle(cfgAppName)
                        .setMessage(message)
                        .setPositiveButton(android.R.string.ok, new DialogInterface.OnClickListener() {
                            @Override public void onClick(DialogInterface d, int w) { result.confirm(); }
                        })
                        .setOnCancelListener(new DialogInterface.OnCancelListener() {
                            @Override public void onCancel(DialogInterface d) { result.cancel(); }
                        })
                        .show();
                return true;
            }

            @Override
            public boolean onJsConfirm(WebView view, String url, String message, final JsResult result) {
                new AlertDialog.Builder(MainActivity.this)
                        .setTitle(cfgAppName)
                        .setMessage(message)
                        .setPositiveButton(android.R.string.ok, new DialogInterface.OnClickListener() {
                            @Override public void onClick(DialogInterface d, int w) { result.confirm(); }
                        })
                        .setNegativeButton(android.R.string.cancel, new DialogInterface.OnClickListener() {
                            @Override public void onClick(DialogInterface d, int w) { result.cancel(); }
                        })
                        .setOnCancelListener(new DialogInterface.OnCancelListener() {
                            @Override public void onCancel(DialogInterface d) { result.cancel(); }
                        })
                        .show();
                return true;
            }

            @Override
            public boolean onJsPrompt(WebView view, String url, String message, String defaultValue, final JsPromptResult result) {
                final EditText input = new EditText(MainActivity.this);
                input.setText(defaultValue);
                new AlertDialog.Builder(MainActivity.this)
                        .setTitle(cfgAppName)
                        .setMessage(message)
                        .setView(input)
                        .setPositiveButton(android.R.string.ok, new DialogInterface.OnClickListener() {
                            @Override public void onClick(DialogInterface d, int w) { result.confirm(input.getText().toString()); }
                        })
                        .setNegativeButton(android.R.string.cancel, new DialogInterface.OnClickListener() {
                            @Override public void onClick(DialogInterface d, int w) { result.cancel(); }
                        })
                        .setOnCancelListener(new DialogInterface.OnCancelListener() {
                            @Override public void onCancel(DialogInterface d) { result.cancel(); }
                        })
                        .show();
                return true;
            }
        });

        wv.setDownloadListener(new DownloadListener() {
            @Override
            public void onDownloadStart(String url, String userAgent, String contentDisposition, String mimetype, long contentLength) {
                try {
                    if (url.startsWith("http://") || url.startsWith("https://")) {
                        DownloadManager.Request req = new DownloadManager.Request(Uri.parse(url));
                        String fileName = URLUtil.guessFileName(url, contentDisposition, mimetype);
                        req.setMimeType(mimetype);
                        req.setTitle(fileName);
                        req.setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE_NOTIFY_COMPLETED);
                        req.setDestinationInExternalPublicDir(Environment.DIRECTORY_DOWNLOADS, fileName);
                        DownloadManager dm = (DownloadManager) getSystemService(DOWNLOAD_SERVICE);
                        if (dm != null) {
                            dm.enqueue(req);
                            Toast.makeText(MainActivity.this, fileName, Toast.LENGTH_SHORT).show();
                        }
                    } else {
                        startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url)));
                    }
                } catch (Exception ignored) {
                }
            }
        });
    }

    private WebResourceResponse serveAsset(String rawPath) {
        String path = (rawPath == null || rawPath.isEmpty() || "/".equals(rawPath)) ? "index.html" : rawPath;
        while (path.startsWith("/")) path = path.substring(1);
        if (path.contains("..")) return make404();
        try {
            InputStream is = getAssets().open("www/" + path);
            String mime = guessMime(path);
            Map<String, String> headers = new HashMap<>();
            headers.put("Access-Control-Allow-Origin", "*");
            headers.put("Cache-Control", "no-cache");
            return new WebResourceResponse(mime, "UTF-8", 200, "OK", headers, is);
        } catch (Exception e) {
            return make404();
        }
    }

    private WebResourceResponse make404() {
        return new WebResourceResponse("text/plain", "UTF-8", 404, "Not Found",
                null, new ByteArrayInputStream("Not Found".getBytes(StandardCharsets.UTF_8)));
    }

    private static String guessMime(String path) {
        String p = path.toLowerCase(Locale.ROOT);
        if (p.endsWith(".html") || p.endsWith(".htm")) return "text/html";
        if (p.endsWith(".css")) return "text/css";
        if (p.endsWith(".js") || p.endsWith(".mjs")) return "application/javascript";
        if (p.endsWith(".json")) return "application/json";
        if (p.endsWith(".svg")) return "image/svg+xml";
        if (p.endsWith(".png")) return "image/png";
        if (p.endsWith(".jpg") || p.endsWith(".jpeg")) return "image/jpeg";
        if (p.endsWith(".webp")) return "image/webp";
        if (p.endsWith(".gif")) return "image/gif";
        if (p.endsWith(".ico")) return "image/x-icon";
        if (p.endsWith(".woff2")) return "font/woff2";
        if (p.endsWith(".woff")) return "font/woff";
        if (p.endsWith(".ttf")) return "font/ttf";
        if (p.endsWith(".mp3")) return "audio/mpeg";
        if (p.endsWith(".ogg")) return "audio/ogg";
        if (p.endsWith(".wav")) return "audio/wav";
        if (p.endsWith(".mp4")) return "video/mp4";
        if (p.endsWith(".webm")) return "video/webm";
        if (p.endsWith(".wasm")) return "application/wasm";
        if (p.endsWith(".xml")) return "application/xml";
        if (p.endsWith(".txt")) return "text/plain";
        return "application/octet-stream";
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == REQ_FILE_CHOOSER && filePathCallback != null) {
            Uri[] results = null;
            if (resultCode == RESULT_OK && data != null) {
                if (data.getClipData() != null) {
                    ClipData cd = data.getClipData();
                    results = new Uri[cd.getItemCount()];
                    for (int i = 0; i < cd.getItemCount(); i++) results[i] = cd.getItemAt(i).getUri();
                } else if (data.getData() != null) {
                    results = new Uri[]{data.getData()};
                }
            }
            filePathCallback.onReceiveValue(results);
            filePathCallback = null;
        }
    }

    @Override
    public void onRequestPermissionsResult(int requestCode, String[] permissions, int[] grantResults) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == REQ_RUNTIME_PERM) {
            if (pendingWebPermission != null) {
                boolean anyGranted = false;
                for (int r : grantResults) if (r == PackageManager.PERMISSION_GRANTED) anyGranted = true;
                if (anyGranted) pendingWebPermission.grant(pendingWebPermission.getResources());
                else pendingWebPermission.deny();
                pendingWebPermission = null;
            }
            if (pendingGeoCallback != null) {
                boolean ok = grantResults.length > 0 && grantResults[0] == PackageManager.PERMISSION_GRANTED;
                pendingGeoCallback.invoke(pendingGeoOrigin, ok, false);
                pendingGeoCallback = null;
                pendingGeoOrigin = null;
            }
        }
    }

    @Override
    public void onBackPressed() {
        if (customView != null) {
            webView.getWebChromeClient().onHideCustomView();
            return;
        }
        if (cfgBackHistory && webView != null && webView.canGoBack()) {
            webView.goBack();
            return;
        }
        long now = System.currentTimeMillis();
        if (now - lastBackPressMs < 1800L) {
            super.onBackPressed();
        } else {
            lastBackPressMs = now;
            String msg = Locale.getDefault().getLanguage().startsWith("ru")
                    ? "Нажмите ещё раз для выхода"
                    : "Press back again to exit";
            Toast.makeText(this, msg, Toast.LENGTH_SHORT).show();
        }
    }

    @Override
    protected void onPause() {
        super.onPause();
        if (webView != null) webView.onPause();
    }

    @Override
    protected void onResume() {
        super.onResume();
        if (webView != null) webView.onResume();
    }

    @Override
    protected void onDestroy() {
        if (webView != null) {
            webView.destroy();
            webView = null;
        }
        super.onDestroy();
    }

    private static int parseColorSafe(String hex, int fallback) {
        try {
            if (hex != null && hex.trim().length() > 0) return Color.parseColor(hex.trim());
        } catch (Exception ignored) {}
        return fallback;
    }

    private static boolean isLightColor(int color) {
        double r = Color.red(color) / 255.0;
        double g = Color.green(color) / 255.0;
        double b = Color.blue(color) / 255.0;
        return (0.299 * r + 0.587 * g + 0.114 * b) > 0.62;
    }

    private static byte[] readAllBytes(InputStream is) throws Exception {
        ByteArrayOutputStream bos = new ByteArrayOutputStream();
        byte[] buf = new byte[8192];
        int n;
        while ((n = is.read(buf)) != -1) bos.write(buf, 0, n);
        return bos.toByteArray();
    }

    public final class ApkForgeBridge {
        @JavascriptInterface
        public String getVersion() { return cfgVersionName; }

        @JavascriptInterface
        public int getVersionCode() { return cfgVersionCode; }

        @JavascriptInterface
        public String getPackageName() { return MainActivity.this.getPackageName(); }

        @JavascriptInterface
        public String getAppName() { return cfgAppName; }

        @JavascriptInterface
        public void showToast(final String message) {
            runOnUiThread(new Runnable() {
                @Override public void run() {
                    Toast.makeText(MainActivity.this, message == null ? "" : message, Toast.LENGTH_SHORT).show();
                }
            });
        }

        @JavascriptInterface
        @SuppressWarnings("deprecation")
        public void vibrate(long ms) {
            try {
                Vibrator v = (Vibrator) getSystemService(Context.VIBRATOR_SERVICE);
                if (v == null) return;
                long dur = Math.max(10L, Math.min(2000L, ms));
                if (Build.VERSION.SDK_INT >= 26) {
                    v.vibrate(VibrationEffect.createOneShot(dur, VibrationEffect.DEFAULT_AMPLITUDE));
                } else {
                    v.vibrate(dur);
                }
            } catch (Exception ignored) {}
        }

        @JavascriptInterface
        public void shareText(final String title, final String text) {
            runOnUiThread(new Runnable() {
                @Override public void run() {
                    try {
                        Intent intent = new Intent(Intent.ACTION_SEND);
                        intent.setType("text/plain");
                        intent.putExtra(Intent.EXTRA_SUBJECT, title == null ? cfgAppName : title);
                        intent.putExtra(Intent.EXTRA_TEXT, text == null ? "" : text);
                        startActivity(Intent.createChooser(intent, title == null ? cfgAppName : title));
                    } catch (Exception ignored) {}
                }
            });
        }

        @JavascriptInterface
        public void copyText(final String text) {
            runOnUiThread(new Runnable() {
                @Override public void run() {
                    try {
                        ClipboardManager cm = (ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE);
                        if (cm != null) {
                            cm.setPrimaryClip(ClipData.newPlainText(cfgAppName, text == null ? "" : text));
                        }
                    } catch (Exception ignored) {}
                }
            });
        }

        @JavascriptInterface
        public void setStatusBarColor(final String hex) {
            runOnUiThread(new Runnable() {
                @Override public void run() {
                    cfgStatusBarColor = hex;
                    applyWindowStyling();
                }
            });
        }
    }
}
