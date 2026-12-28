package com.apkforge.studio;

import android.annotation.SuppressLint;
import android.app.Activity;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.Intent;
import android.database.Cursor;
import android.graphics.Color;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.provider.OpenableColumns;
import android.provider.Settings;
import android.view.View;
import android.view.ViewGroup;
import android.view.Window;
import android.view.WindowManager;
import android.webkit.JavascriptInterface;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.util.HashMap;
import java.util.Locale;
import java.util.Map;

/**
 * ApkForge Android Mobile Studio Activity.
 * Hosts the responsive Emerald Glass Studio UI + live WebView preview + native APK builder & installer.
 */
public class MainActivity extends Activity {

    private static final String STUDIO_HOST = "studio.apkforge.local";
    private static final String PREVIEW_HOST = "preview.apkforge.local";

    private static final int REQ_PICK_ASSET = 2001;
    private static final int REQ_PICK_ZIP = 2002;
    private static final int REQ_PICK_ICON = 2003;
    private static final int REQ_IMPORT_PROJECT = 2004;

    private StudioProjectStore store;
    private TelemetryClient telemetry;
    private FrameLayout rootLayout;
    private WebView studioWebView;
    private LinearLayout nativePreviewOverlay;
    private WebView nativePreviewWebView;
    private TextView nativePreviewTitle;
    private String pendingProjectId;
    private String appVersion = "1.0";

    @SuppressLint({"SetJavaScriptEnabled", "AddJavascriptInterface"})
    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        store = new StudioProjectStore(this);
        loadAppVersion();
        initTelemetry();

        applySystemBars(true);

        rootLayout = new FrameLayout(this);
        rootLayout.setBackgroundColor(0xFF0B1110);

        studioWebView = new WebView(this);
        studioWebView.setBackgroundColor(0xFF0B1110);
        WebSettings ws = studioWebView.getSettings();
        ws.setJavaScriptEnabled(true);
        ws.setDomStorageEnabled(true);
        ws.setDatabaseEnabled(true);
        ws.setAllowFileAccess(false);
        ws.setLoadWithOverviewMode(true);
        ws.setUseWideViewPort(true);

        studioWebView.addJavascriptInterface(new StudioBridge(), "NativeStudio");
        studioWebView.setWebChromeClient(new WebChromeClient());
        studioWebView.setWebViewClient(new WebViewClient() {
            @Override
            public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
                Uri uri = request.getUrl();
                if (uri == null) return super.shouldInterceptRequest(view, request);
                String host = uri.getHost();
                if (STUDIO_HOST.equalsIgnoreCase(host)) {
                    return serveStudioAsset(uri.getPath());
                }
                if (PREVIEW_HOST.equalsIgnoreCase(host)) {
                    return servePreviewAsset(uri.getPath());
                }
                return super.shouldInterceptRequest(view, request);
            }
        });

        rootLayout.addView(studioWebView, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT));

        buildNativePreviewOverlay();
        rootLayout.addView(nativePreviewOverlay, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT));

        setContentView(rootLayout);

        studioWebView.loadUrl("https://" + STUDIO_HOST + "/index.html");
    }

    @SuppressLint("SetJavaScriptEnabled")
    private void buildNativePreviewOverlay() {
        nativePreviewOverlay = new LinearLayout(this);
        nativePreviewOverlay.setOrientation(LinearLayout.VERTICAL);
        nativePreviewOverlay.setBackgroundColor(0xFF0B1110);
        nativePreviewOverlay.setVisibility(View.GONE);

        float d = getResources().getDisplayMetrics().density;
        LinearLayout bar = new LinearLayout(this);
        bar.setOrientation(LinearLayout.HORIZONTAL);
        bar.setBackgroundColor(0xFF121B19);
        bar.setPadding((int) (14 * d), (int) (8 * d), (int) (10 * d), (int) (8 * d));

        nativePreviewTitle = new TextView(this);
        nativePreviewTitle.setText("Preview");
        nativePreviewTitle.setTextColor(0xFFF2F7F5);
        nativePreviewTitle.setTextSize(14f);
        bar.addView(nativePreviewTitle, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));

        Button btnClose = new Button(this);
        btnClose.setText("✕");
        btnClose.setTextColor(0xFFF2F7F5);
        btnClose.setBackgroundColor(0xFF1C2C27);
        btnClose.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { closeNativePreview(); }
        });
        bar.addView(btnClose, new LinearLayout.LayoutParams((int) (42 * d), (int) (36 * d)));
        nativePreviewOverlay.addView(bar, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));

        nativePreviewWebView = new WebView(this);
        WebSettings ps = nativePreviewWebView.getSettings();
        ps.setJavaScriptEnabled(true);
        ps.setDomStorageEnabled(true);
        ps.setDatabaseEnabled(true);
        ps.setLoadWithOverviewMode(true);
        ps.setUseWideViewPort(true);
        ps.setMixedContentMode(WebSettings.MIXED_CONTENT_COMPATIBILITY_MODE);
        nativePreviewWebView.setWebChromeClient(new WebChromeClient());
        nativePreviewWebView.setWebViewClient(new WebViewClient() {
            @Override
            public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
                Uri uri = request.getUrl();
                if (uri != null && PREVIEW_HOST.equalsIgnoreCase(uri.getHost())) {
                    return servePreviewAsset(uri.getPath());
                }
                return super.shouldInterceptRequest(view, request);
            }
        });
        nativePreviewOverlay.addView(nativePreviewWebView, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f));
    }

    private void closeNativePreview() {
        if (nativePreviewOverlay != null) {
            nativePreviewOverlay.setVisibility(View.GONE);
            if (nativePreviewWebView != null) nativePreviewWebView.loadUrl("about:blank");
        }
    }

    @Override
    public void onBackPressed() {
        if (nativePreviewOverlay != null && nativePreviewOverlay.getVisibility() == View.VISIBLE) {
            if (nativePreviewWebView != null && nativePreviewWebView.canGoBack()) {
                nativePreviewWebView.goBack();
            } else {
                closeNativePreview();
            }
            return;
        }
        super.onBackPressed();
    }

    private void loadAppVersion() {
        try (InputStream is = getAssets().open("app_version.json")) {
            JSONObject obj = new JSONObject(new String(readAll(is), StandardCharsets.UTF_8));
            appVersion = obj.optString("version", "1.0");
        } catch (Exception ignored) {}
    }

    private void initTelemetry() {
        try {
            JSONObject st = store.loadSettings();
            boolean optIn = st.optBoolean("telemetryEnabled", false);
            String iid = st.optString("installId", "");
            String lang = st.optString("lang", "ru");
            telemetry = new TelemetryClient(this, appVersion, optIn, iid, lang);
            if (iid.isEmpty()) {
                st.put("installId", telemetry.getInstallId());
                st.put("telemetryEnabled", optIn);
                store.saveSettings(st);
            }
            final Thread.UncaughtExceptionHandler prev = Thread.getDefaultUncaughtExceptionHandler();
            Thread.setDefaultUncaughtExceptionHandler(new Thread.UncaughtExceptionHandler() {
                @Override
                public void uncaughtException(Thread t, Throwable e) {
                    if (telemetry != null) telemetry.saveCrashSync("android_uncaught", e);
                    if (prev != null) prev.uncaughtException(t, e);
                }
            });
            telemetry.recordAction("app_launch", true, 0, lang);
            if (optIn) {
                telemetry.trackAsync("start", "app_launch", null, 0, true, "");
            }
        } catch (Exception ignored) {}
    }

    @SuppressWarnings("deprecation")
    private void applySystemBars(boolean dark) {
        Window win = getWindow();
        win.addFlags(WindowManager.LayoutParams.FLAG_DRAWS_SYSTEM_BAR_BACKGROUNDS);
        int bg = dark ? 0xFF0B1110 : 0xFFF2F6F4;
        win.setStatusBarColor(bg);
        win.setNavigationBarColor(bg);
        int flags = win.getDecorView().getSystemUiVisibility();
        if (!dark) {
            flags |= View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR;
            if (Build.VERSION.SDK_INT >= 26) flags |= View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR;
        } else {
            flags &= ~View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR;
            if (Build.VERSION.SDK_INT >= 26) flags &= ~View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR;
        }
        win.getDecorView().setSystemUiVisibility(flags);
    }

    private WebResourceResponse serveStudioAsset(String rawPath) {
        String path = (rawPath == null || rawPath.isEmpty() || "/".equals(rawPath)) ? "index.html" : rawPath;
        while (path.startsWith("/")) path = path.substring(1);
        try {
            InputStream is = getAssets().open("studio/" + path);
            return new WebResourceResponse(guessMime(path), "UTF-8", 200, "OK", corsHeaders(), is);
        } catch (Exception e) {
            String fallback = "<!doctype html><html><body style='background:#0B1110;color:#F2F7F5;font-family:sans-serif;padding:24px'><h3>Asset load error</h3><p>studio/" + path + ": " + e.getMessage() + "</p></body></html>";
            return new WebResourceResponse("text/html", "UTF-8", 500, "Asset Error", corsHeaders(),
                    new ByteArrayInputStream(fallback.getBytes(StandardCharsets.UTF_8)));
        }
    }

    private WebResourceResponse servePreviewAsset(String rawPath) {
        // URL format: https://preview.apkforge.local/<projectId>/<relativePath>
        String p = rawPath == null ? "" : rawPath;
        while (p.startsWith("/")) p = p.substring(1);
        int slash = p.indexOf('/');
        if (slash <= 0) return make404();
        String prjId = p.substring(0, slash);
        String rel = p.substring(slash + 1);
        if (rel.isEmpty()) rel = "index.html";
        File f = store.resolveWwwAsset(prjId, rel);
        if (f == null || !f.isFile()) return make404();
        try {
            return new WebResourceResponse(guessMime(rel), "UTF-8", 200, "OK", corsHeaders(), new FileInputStream(f));
        } catch (Exception e) {
            return make404();
        }
    }

    private Map<String, String> corsHeaders() {
        Map<String, String> h = new HashMap<>();
        h.put("Access-Control-Allow-Origin", "*");
        h.put("Cache-Control", "no-store");
        return h;
    }

    private WebResourceResponse make404() {
        return new WebResourceResponse("text/plain", "UTF-8", 404, "Not Found", null,
                new ByteArrayInputStream("Not Found".getBytes(StandardCharsets.UTF_8)));
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (resultCode != RESULT_OK || data == null || data.getData() == null) return;
        final Uri uri = data.getData();

        new Thread(new Runnable() {
            @Override
            public void run() {
                try {
                    if (requestCode == REQ_PICK_ASSET && pendingProjectId != null) {
                        String name = queryDisplayName(uri, "imported.html");
                        try (InputStream is = getContentResolver().openInputStream(uri)) {
                            store.writeWwwBinaryFile(pendingProjectId, name, readAll(is));
                        }
                        emitJs("window.onNativeImportDone && window.onNativeImportDone('asset'," + JSONObject.quote(name) + ")");
                    } else if (requestCode == REQ_PICK_ZIP && pendingProjectId != null) {
                        int count;
                        try (InputStream is = getContentResolver().openInputStream(uri)) {
                            count = store.importZipIntoWww(pendingProjectId, is);
                        }
                        emitJs("window.onNativeImportDone && window.onNativeImportDone('zip'," + count + ")");
                    } else if (requestCode == REQ_PICK_ICON && pendingProjectId != null) {
                        String dataUrl;
                        try (InputStream is = getContentResolver().openInputStream(uri)) {
                            dataUrl = store.setProjectIconFromBytes(pendingProjectId, readAll(is));
                        }
                        emitJs("window.onNativeIconDone && window.onNativeIconDone(" + JSONObject.quote(dataUrl) + ")");
                    } else if (requestCode == REQ_IMPORT_PROJECT) {
                        JSONObject prj;
                        try (InputStream is = getContentResolver().openInputStream(uri)) {
                            prj = store.importProjectArchive(is);
                        }
                        emitJs("window.onNativeProjectImported && window.onNativeProjectImported(" + prj.toString() + ")");
                    }
                } catch (final Exception e) {
                    emitJs("window.onNativeError && window.onNativeError(" + JSONObject.quote(String.valueOf(e.getMessage())) + ")");
                }
            }
        }).start();
    }

    private void emitJs(final String js) {
        runOnUiThread(new Runnable() {
            @Override public void run() {
                if (studioWebView != null) studioWebView.evaluateJavascript(js, null);
            }
        });
    }

    private String queryDisplayName(Uri uri, String fallback) {
        try (Cursor c = getContentResolver().query(uri, null, null, null, null)) {
            if (c != null && c.moveToFirst()) {
                int idx = c.getColumnIndex(OpenableColumns.DISPLAY_NAME);
                if (idx >= 0) {
                    String n = c.getString(idx);
                    if (n != null && !n.trim().isEmpty()) return n.trim();
                }
            }
        } catch (Exception ignored) {}
        return fallback;
    }

    private static byte[] readAll(InputStream is) throws Exception {
        ByteArrayOutputStream bos = new ByteArrayOutputStream();
        byte[] buf = new byte[8192];
        int n;
        while ((n = is.read(buf)) != -1) bos.write(buf, 0, n);
        return bos.toByteArray();
    }

    private static String guessMime(String path) {
        String p = path.toLowerCase(Locale.ROOT);
        if (p.endsWith(".html") || p.endsWith(".htm")) return "text/html";
        if (p.endsWith(".css")) return "text/css";
        if (p.endsWith(".js")) return "application/javascript";
        if (p.endsWith(".json")) return "application/json";
        if (p.endsWith(".svg")) return "image/svg+xml";
        if (p.endsWith(".png")) return "image/png";
        if (p.endsWith(".jpg") || p.endsWith(".jpeg")) return "image/jpeg";
        if (p.endsWith(".webp")) return "image/webp";
        return "application/octet-stream";
    }

    public final class StudioBridge {

        @JavascriptInterface
        public String getAppInfo() {
            try {
                JSONObject o = new JSONObject();
                o.put("version", appVersion);
                o.put("settings", store.loadSettings());
                return o.toString();
            } catch (Exception e) {
                return "{\"version\":\"1.0\"}";
            }
        }

        @JavascriptInterface
        public String saveSettings(String json) {
            try {
                JSONObject o = new JSONObject(json);
                if (telemetry != null) {
                    telemetry.setLang(o.optString("lang", "ru"));
                    boolean optIn = o.optBoolean("telemetryEnabled", false);
                    if (optIn != telemetry.isEnabled()) {
                        String newId = telemetry.setEnabled(optIn);
                        o.put("installId", newId);
                        telemetry.recordAction("telemetry_toggle", true, 0, optIn ? "on" : "off");
                        if (optIn) telemetry.trackAsync("start", "opt_in_enabled", null, 0, true, "android");
                    } else if (!o.has("installId")) {
                        o.put("installId", telemetry.getInstallId());
                    }
                }
                store.saveSettings(o);
                final boolean dark = !"light".equals(o.optString("theme", "dark"));
                runOnUiThread(new Runnable() {
                    @Override public void run() { applySystemBars(dark); }
                });
                return "{\"ok\":true}";
            } catch (Exception e) {
                return errJson(e);
            }
        }

        @JavascriptInterface
        public String getTelemetrySample() {
            return telemetry != null ? telemetry.buildSampleJson() : "{}";
        }

        @JavascriptInterface
        public void recordAction(String action, boolean ok, long durationMs, String detail) {
            if (telemetry != null) telemetry.recordAction(action, ok, durationMs, detail);
        }

        @JavascriptInterface
        public void updateTelemetryContext(String tab, String theme, boolean sound, int projects,
                                           String mode, String wwwFiles, String projectVer, int projectBuilds, String perms) {
            if (telemetry != null) {
                telemetry.updateContext(tab, theme, sound, projects, mode, wwwFiles, projectVer, projectBuilds, perms);
            }
        }

        @JavascriptInterface
        public String getActionLogJson() {
            return telemetry != null ? telemetry.buildActionLogJson("preview_logs") : "{}";
        }

        @JavascriptInterface
        public void sendActionLogAsync(final String trigger) {
            if (telemetry == null) {
                emitJs("window.onNativeLogsSent && window.onNativeLogsSent(false)");
                return;
            }
            telemetry.recordAction(trigger == null ? "send_logs" : trigger, true, 0, telemetry.isEnabled() ? "opt_in_on" : "manual_once");
            new Thread(new Runnable() {
                @Override public void run() {
                    boolean ok = telemetry.sendActionLogNow(trigger == null ? "send_logs" : trigger);
                    emitJs("window.onNativeLogsSent && window.onNativeLogsSent(" + (ok ? "true" : "false") + ")");
                }
            }).start();
        }

        @JavascriptInterface
        public String listProjects() {
            return store.listProjects().toString();
        }

        @JavascriptInterface
        public String createProject(String name, String templateKey) {
            try {
                return store.createProject(name, templateKey).toString();
            } catch (Exception e) {
                return errJson(e);
            }
        }

        @JavascriptInterface
        public String saveProject(String projJson) {
            try {
                return store.saveProject(new JSONObject(projJson)).toString();
            } catch (Exception e) {
                return errJson(e);
            }
        }

        @JavascriptInterface
        public String deleteProject(String id) {
            store.deleteProject(id);
            return "{\"ok\":true}";
        }

        @JavascriptInterface
        public String duplicateProject(String id) {
            try {
                return store.duplicateProject(id).toString();
            } catch (Exception e) {
                return errJson(e);
            }
        }

        @JavascriptInterface
        public String listWwwFiles(String id) {
            return store.listWwwFiles(id).toString();
        }

        @JavascriptInterface
        public String readWwwFile(String id, String relPath) {
            try {
                return store.readWwwTextFile(id, relPath);
            } catch (Exception e) {
                return "";
            }
        }

        @JavascriptInterface
        public String writeWwwFile(String id, String relPath, String content) {
            try {
                store.writeWwwTextFile(id, relPath, content);
                return "{\"ok\":true}";
            } catch (Exception e) {
                return errJson(e);
            }
        }

        @JavascriptInterface
        public String deleteWwwFile(String id, String relPath) {
            try {
                store.deleteWwwFile(id, relPath);
                return "{\"ok\":true}";
            } catch (Exception e) {
                return errJson(e);
            }
        }

        @JavascriptInterface
        public String generateIcon(String id, String letter, String c1, String c2) {
            try {
                String url = store.generateProjectIcon(id, letter, c1, c2);
                JSONObject o = new JSONObject();
                o.put("iconDataUrl", url);
                return o.toString();
            } catch (Exception e) {
                return errJson(e);
            }
        }

        @JavascriptInterface
        public String bumpVersion(String id, String type) {
            try {
                return store.bumpProjectVersion(id, type).toString();
            } catch (Exception e) {
                return errJson(e);
            }
        }

        @JavascriptInterface
        public void buildApkAsync(final String id) {
            new Thread(new Runnable() {
                @Override
                public void run() {
                    try {
                        JSONObject rec = store.buildProjectApk(id);
                        if (telemetry != null) {
                            telemetry.incrementBuilds();
                            telemetry.recordAction("build_apk", true, rec.optLong("elapsedMs", 0), "size=" + rec.optLong("size", 0) + "B v" + rec.optString("versionName", "1.0") + "#" + rec.optInt("versionCode", 1));
                            telemetry.trackAsync("op", "build_apk", null, rec.optLong("elapsedMs", 0), true, "");
                        }
                        emitJs("window.onNativeBuildDone && window.onNativeBuildDone(" + rec.toString() + ")");
                    } catch (Exception e) {
                        if (telemetry != null) {
                            telemetry.recordAction("build_apk", false, 0, e.getClass().getSimpleName());
                            telemetry.trackAsync("error", "build_apk", e, 0, false, "");
                        }
                        emitJs("window.onNativeBuildError && window.onNativeBuildError(" + JSONObject.quote(String.valueOf(e.getMessage())) + ")");
                    }
                }
            }).start();
        }

        @JavascriptInterface
        public void installApk(final String exportRel) {
            runOnUiThread(new Runnable() {
                @Override
                public void run() {
                    try {
                        if (Build.VERSION.SDK_INT >= 26 && !getPackageManager().canRequestPackageInstalls()) {
                            String msg = Locale.getDefault().getLanguage().startsWith("ru")
                                    ? "Разрешите установку приложений из ApkForge и нажмите «Установить APK» ещё раз"
                                    : "Allow installing apps from ApkForge, then tap Install APK again";
                            Toast.makeText(MainActivity.this, msg, Toast.LENGTH_LONG).show();
                            Intent permIntent = new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                                    Uri.parse("package:" + getPackageName()));
                            startActivity(permIntent);
                            return;
                        }
                        Uri contentUri = ApkFileProvider.uriForExportFile(exportRel);
                        if (telemetry != null) telemetry.recordAction("apk_install", true, 0, "android");
                        Intent intent = new Intent(Intent.ACTION_VIEW);
                        intent.setDataAndType(contentUri, "application/vnd.android.package-archive");
                        intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_ACTIVITY_NEW_TASK);
                        startActivity(intent);
                    } catch (Exception e) {
                        Toast.makeText(MainActivity.this, "Install error: " + e.getMessage(), Toast.LENGTH_LONG).show();
                    }
                }
            });
        }

        @JavascriptInterface
        public void shareExport(final String exportRel, final String mime) {
            runOnUiThread(new Runnable() {
                @Override
                public void run() {
                    try {
                        Uri contentUri = ApkFileProvider.uriForExportFile(exportRel);
                        Intent intent = new Intent(Intent.ACTION_SEND);
                        intent.setType(mime == null ? "application/octet-stream" : mime);
                        intent.putExtra(Intent.EXTRA_STREAM, contentUri);
                        intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                        startActivity(Intent.createChooser(intent, "ApkForge"));
                    } catch (Exception e) {
                        Toast.makeText(MainActivity.this, "Share error: " + e.getMessage(), Toast.LENGTH_LONG).show();
                    }
                }
            });
        }

        @JavascriptInterface
        public void exportProjectZip(final String id) {
            new Thread(new Runnable() {
                @Override
                public void run() {
                    try {
                        String rel = store.exportProjectArchive(id);
                        shareExport(rel, "application/zip");
                    } catch (Exception e) {
                        emitJs("window.onNativeError && window.onNativeError(" + JSONObject.quote(String.valueOf(e.getMessage())) + ")");
                    }
                }
            }).start();
        }

        @JavascriptInterface
        public void pickAssetFile(final String id) {
            pendingProjectId = id;
            launchPicker("*/*", REQ_PICK_ASSET);
        }

        @JavascriptInterface
        public void pickZipIntoWww(final String id) {
            pendingProjectId = id;
            launchPicker("application/zip", REQ_PICK_ZIP);
        }

        @JavascriptInterface
        public void pickIconImage(final String id) {
            pendingProjectId = id;
            launchPicker("image/*", REQ_PICK_ICON);
        }

        @JavascriptInterface
        public void pickImportProject() {
            launchPicker("*/*", REQ_IMPORT_PROJECT);
        }

        @JavascriptInterface
        public void openNativePreview(final String title, final String url) {
            runOnUiThread(new Runnable() {
                @Override
                public void run() {
                    if (nativePreviewOverlay == null || nativePreviewWebView == null) return;
                    String u = url == null ? "" : url.trim();
                    if (!u.startsWith("http://") && !u.startsWith("https://")) u = "https://" + u;
                    nativePreviewTitle.setText(title == null || title.isEmpty() ? u : title);
                    nativePreviewOverlay.setVisibility(View.VISIBLE);
                    nativePreviewWebView.loadUrl(u);
                }
            });
        }

        @JavascriptInterface
        public void copyText(final String txt) {
            runOnUiThread(new Runnable() {
                @Override public void run() {
                    ClipboardManager cm = (ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE);
                    if (cm != null) cm.setPrimaryClip(ClipData.newPlainText("ApkForge", txt == null ? "" : txt));
                    Toast.makeText(MainActivity.this, "Copied", Toast.LENGTH_SHORT).show();
                }
            });
        }

        private void launchPicker(final String mime, final int reqCode) {
            runOnUiThread(new Runnable() {
                @Override
                public void run() {
                    try {
                        Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
                        intent.addCategory(Intent.CATEGORY_OPENABLE);
                        intent.setType(mime);
                        startActivityForResult(intent, reqCode);
                    } catch (Exception e) {
                        Toast.makeText(MainActivity.this, e.getMessage(), Toast.LENGTH_SHORT).show();
                    }
                }
            });
        }

        private String errJson(Exception e) {
            return "{\"error\":" + JSONObject.quote(e.getMessage() == null ? e.toString() : e.getMessage()) + "}";
        }
    }
}
