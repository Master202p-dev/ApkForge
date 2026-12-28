package com.apkforge.studio;

import android.content.Context;
import android.os.Build;
import android.os.StatFs;

import org.json.JSONObject;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.OutputStream;
import java.io.PrintWriter;
import java.io.StringWriter;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.text.SimpleDateFormat;
import java.util.Arrays;
import java.util.Date;
import java.util.HashSet;
import java.util.Locale;
import java.util.Set;
import java.util.TimeZone;
import java.util.UUID;
import java.util.regex.Pattern;

/**
 * Strict Opt-In (default OFF) anonymous diagnostics & crash reporting client for Android ApkForge.apk.
 * Zero secrets embedded — posts scrubbed JSON only to the public telemetry Worker.
 */
public final class TelemetryClient {

    public static final String ENDPOINT_URL = "https://master202p-telemetry.master202p.workers.dev/v1/event";
    private static final int MAX_EVENTS_PER_DAY = 20;
    private static final int MAX_PENDING_FILES = 15;
    private static final int HTTP_TIMEOUT_MS = 4000;

    private static final Pattern RX_URL = Pattern.compile("(?i)\\b(?:https?|ftp)://[^\\s\"'<>]+");
    private static final Pattern RX_EMAIL = Pattern.compile("(?i)\\b[\\w.+-]+@[\\w-]+\\.[\\w.-]+\\b");
    private static final Pattern RX_SECRET = Pattern.compile("(?i)(token|apikey|api_key|password|secret|cookie|authorization)\\s*[:=]\\s*[^\\s;,&\"']+");
    private static final Pattern RX_USER_POSIX = Pattern.compile("(?i)(/(?:home|users|storage/emulated/\\d+)/)[^/\\r\\n\"']+");
    private static final Pattern RX_IPV4 = Pattern.compile("\\b(?:\\d{1,3}\\.){3}\\d{1,3}\\b");

    private final File queueDir;
    private final String appVersion;
    private final Set<String> sentFingerprints = new HashSet<>();
    private volatile boolean enabled = false;
    private volatile String installId = "";
    private volatile String lang = "ru";
    private int sentToday = 0;
    private String dayKey = "";

    public TelemetryClient(Context ctx, String appVersionXY, boolean optIn, String storedInstallId, String lang) {
        this.queueDir = new File(ctx.getFilesDir(), "telemetry");
        this.appVersion = (appVersionXY != null && appVersionXY.matches("^\\d+\\.\\d+$")) ? appVersionXY : "1.0";
        this.enabled = optIn;
        this.installId = (storedInstallId == null || storedInstallId.isEmpty())
                ? UUID.randomUUID().toString().replace("-", "")
                : storedInstallId;
        this.lang = "en".equals(lang) ? "en" : "ru";
        if (optIn) flushPendingAsync();
        else clearPending();
    }

    public boolean isEnabled() { return enabled; }
    public String getInstallId() { return installId; }

    public synchronized String setEnabled(boolean optIn) {
        this.enabled = optIn;
        if (!optIn) {
            this.installId = UUID.randomUUID().toString().replace("-", "");
            clearPending();
        } else {
            flushPendingAsync();
        }
        return this.installId;
    }

    public void setLang(String lang) {
        this.lang = "en".equals(lang) ? "en" : "ru";
    }

    public static String scrub(String input, int maxLen) {
        if (input == null || input.isEmpty()) return "";
        String s = input;
        s = RX_URL.matcher(s).replaceAll("<URL>");
        s = RX_EMAIL.matcher(s).replaceAll("<EMAIL>");
        s = RX_SECRET.matcher(s).replaceAll("$1=<REDACTED>");
        s = RX_USER_POSIX.matcher(s).replaceAll("$1<USER>");
        s = RX_IPV4.matcher(s).replaceAll("<IP>");
        if (maxLen > 0 && s.length() > maxLen) s = s.substring(0, maxLen) + "...";
        return s;
    }

    public String buildSampleJson() {
        return buildEventJson("op", "build_apk", null, 65, true, "local");
    }

    public String buildEventJson(String eventType, String action, Throwable ex, long durationMs, boolean ok, String mode) {
        try {
            JSONObject d = new JSONObject();
            d.put("app", "ApkForge");
            d.put("version", appVersion);
            d.put("event", eventType);
            SimpleDateFormat sdf = new SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss'Z'", Locale.US);
            sdf.setTimeZone(TimeZone.getTimeZone("UTC"));
            d.put("ts_utc", sdf.format(new Date()));
            d.put("install_id", installId);
            d.put("os_ver", "Android " + Build.VERSION.RELEASE);
            d.put("arch", (Build.SUPPORTED_64_BIT_ABIS != null && Build.SUPPORTED_64_BIT_ABIS.length > 0) ? "x64" : "x86");
            d.put("dotnet", "API-" + Build.VERSION.SDK_INT);
            d.put("lang", lang);
            d.put("action", scrub(action, 64));
            d.put("duration_ms", Math.max(0L, durationMs));
            d.put("ok", ok);
            long usedMb = (Runtime.getRuntime().totalMemory() - Runtime.getRuntime().freeMemory()) / (1024L * 1024L);
            d.put("mem_mb", (int) Math.max(1L, usedMb));
            d.put("free_disk_gb", getFreeDiskGb());

            JSONObject tools = new JSONObject();
            tools.put("platform", "android");
            tools.put("signing", "v1+v2");
            if (mode != null && !mode.isEmpty()) tools.put("mode", scrub(mode, 16));
            d.put("tools", tools);

            if (ex != null) {
                String excType = ex.getClass().getName();
                String msg = scrub(ex.getMessage(), 400);
                StringWriter sw = new StringWriter();
                ex.printStackTrace(new PrintWriter(sw));
                String stack = scrub(sw.toString(), 2000);
                d.put("exc_type", excType);
                d.put("message", msg);
                d.put("stack", stack);
                d.put("fingerprint", computeFp("ApkForge|" + appVersion + "|" + excType + "|" + topLine(stack)));
            }
            return d.toString(2);
        } catch (Exception e) {
            return "{}";
        }
    }

    public void trackAsync(final String eventType, final String action, final Throwable ex, final long durationMs, final boolean ok, final String mode) {
        if (!enabled) return;
        final String json = buildEventJson(eventType, action, ex, durationMs, ok, mode);
        String fp = "";
        if (ex != null) fp = computeFp("ApkForge|" + appVersion + "|" + ex.getClass().getName());
        if (!reserveQuota(fp)) return;
        new Thread(new Runnable() {
            @Override public void run() {
                if (!tryPost(json)) savePending(json);
            }
        }).start();
    }

    public void saveCrashSync(String action, Throwable ex) {
        if (!enabled) return;
        savePending(buildEventJson("crash", action, ex, 0, false, ""));
    }

    public void flushPendingAsync() {
        if (!enabled) return;
        new Thread(new Runnable() {
            @Override public void run() {
                try {
                    if (!queueDir.isDirectory()) return;
                    File[] files = queueDir.listFiles();
                    if (files == null) return;
                    Arrays.sort(files);
                    for (File f : files) {
                        if (!enabled) break;
                        if (!f.getName().startsWith("pending-")) continue;
                        byte[] buf = new byte[(int) Math.min(f.length(), 16384)];
                        try (FileInputStream fis = new FileInputStream(f)) {
                            int n = fis.read(buf);
                            String payload = new String(buf, 0, Math.max(0, n), StandardCharsets.UTF_8);
                            if (tryPost(payload)) f.delete();
                            else break;
                        }
                    }
                } catch (Exception ignored) {}
            }
        }).start();
    }

    public void clearPending() {
        try {
            if (!queueDir.isDirectory()) return;
            File[] files = queueDir.listFiles();
            if (files != null) for (File f : files) if (f.getName().startsWith("pending-")) f.delete();
        } catch (Exception ignored) {}
    }

    private synchronized boolean reserveQuota(String fp) {
        String today = new SimpleDateFormat("yyyy-MM-dd", Locale.US).format(new Date());
        if (!today.equals(dayKey)) {
            dayKey = today;
            sentToday = 0;
            sentFingerprints.clear();
        }
        if (sentToday >= MAX_EVENTS_PER_DAY) return false;
        if (!fp.isEmpty() && sentFingerprints.contains(fp)) return false;
        sentToday++;
        if (!fp.isEmpty()) sentFingerprints.add(fp);
        return true;
    }

    private boolean tryPost(String json) {
        if (json == null || json.length() > 16000) return false;
        HttpURLConnection conn = null;
        try {
            conn = (HttpURLConnection) new URL(ENDPOINT_URL).openConnection();
            conn.setRequestMethod("POST");
            conn.setConnectTimeout(HTTP_TIMEOUT_MS);
            conn.setReadTimeout(HTTP_TIMEOUT_MS);
            conn.setDoOutput(true);
            conn.setRequestProperty("Content-Type", "application/json; charset=utf-8");
            conn.setRequestProperty("User-Agent", "Master202p-Telemetry/1.0");
            byte[] data = json.getBytes(StandardCharsets.UTF_8);
            try (OutputStream os = conn.getOutputStream()) { os.write(data); }
            int code = conn.getResponseCode();
            return code >= 200 && code < 300;
        } catch (Exception e) {
            return false;
        } finally {
            if (conn != null) conn.disconnect();
        }
    }

    private void savePending(String json) {
        try {
            queueDir.mkdirs();
            File[] existing = queueDir.listFiles();
            if (existing != null && existing.length >= MAX_PENDING_FILES) {
                Arrays.sort(existing);
                existing[0].delete();
            }
            File out = new File(queueDir, "pending-" + System.currentTimeMillis() + ".json");
            try (FileOutputStream fos = new FileOutputStream(out)) {
                fos.write(json.getBytes(StandardCharsets.UTF_8));
            }
        } catch (Exception ignored) {}
    }

    private int getFreeDiskGb() {
        try {
            StatFs sf = new StatFs(queueDir.getParentFile().getAbsolutePath());
            return (int) (sf.getAvailableBytes() / (1024L * 1024L * 1024L));
        } catch (Exception e) {
            return -1;
        }
    }

    private static String topLine(String s) {
        if (s == null) return "";
        int idx = s.indexOf('\n');
        return idx > 0 ? s.substring(0, idx).trim() : s.trim();
    }

    private static String computeFp(String raw) {
        try {
            byte[] h = MessageDigest.getInstance("SHA-256").digest(raw.getBytes(StandardCharsets.UTF_8));
            StringBuilder sb = new StringBuilder(16);
            for (int i = 0; i < 8; i++) sb.append(String.format("%02x", h[i] & 0xFF));
            return sb.toString();
        } catch (Exception e) {
            return "";
        }
    }
}
