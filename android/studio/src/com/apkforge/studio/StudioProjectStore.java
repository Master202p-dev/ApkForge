package com.apkforge.studio;

import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.RectF;
import android.graphics.Shader;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.Comparator;
import java.util.Date;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import java.util.zip.ZipEntry;
import java.util.zip.ZipInputStream;
import java.util.zip.ZipOutputStream;

/**
 * Unlimited local project storage, persistent per-project RSA-2048 signing keys,
 * version management, .apkforge.zip cross-platform archive exchange, and offline APK building.
 */
public final class StudioProjectStore {

    private final Context context;
    private final File projectsRoot;
    private final File exportsRoot;
    private final File settingsFile;

    public StudioProjectStore(Context context) {
        this.context = context;
        this.projectsRoot = new File(context.getFilesDir(), "projects");
        this.exportsRoot = new File(context.getFilesDir(), "exports");
        this.settingsFile = new File(context.getFilesDir(), "studio_settings.json");
        this.projectsRoot.mkdirs();
        this.exportsRoot.mkdirs();
    }

    public File getProjectsRoot() { return projectsRoot; }
    public File getExportsRoot() { return exportsRoot; }

    public JSONObject loadSettings() {
        try {
            if (settingsFile.isFile()) {
                return new JSONObject(readUtf8(settingsFile));
            }
        } catch (Exception ignored) {}
        JSONObject def = new JSONObject();
        try {
            String sysLang = Locale.getDefault().getLanguage().startsWith("ru") ? "ru" : "en";
            def.put("lang", sysLang);
            def.put("theme", "dark");
        } catch (Exception ignored) {}
        return def;
    }

    public void saveSettings(JSONObject obj) throws Exception {
        writeUtf8(settingsFile, obj.toString(2));
    }

    public JSONArray listProjects() {
        JSONArray arr = new JSONArray();
        File[] dirs = projectsRoot.listFiles();
        if (dirs == null) return arr;
        List<JSONObject> list = new ArrayList<>();
        for (File d : dirs) {
            if (!d.isDirectory()) continue;
            File pj = new File(d, "project.json");
            if (!pj.isFile()) continue;
            try {
                JSONObject o = new JSONObject(readUtf8(pj));
                o.put("iconDataUrl", readIconDataUrl(d));
                list.add(o);
            } catch (Exception ignored) {}
        }
        Collections.sort(list, new Comparator<JSONObject>() {
            @Override
            public int compare(JSONObject a, JSONObject b) {
                return Long.compare(b.optLong("updatedAt", 0), a.optLong("updatedAt", 0));
            }
        });
        for (JSONObject o : list) arr.put(o);
        return arr;
    }

    public JSONObject createProject(String name, String templateKey) throws Exception {
        String id = "prj_" + UUID.randomUUID().toString().replace("-", "").substring(0, 12);
        File dir = new File(projectsRoot, id);
        File wwwDir = new File(dir, "www");
        File buildsDir = new File(dir, "builds");
        wwwDir.mkdirs();
        buildsDir.mkdirs();

        String safeName = (name == null || name.trim().isEmpty()) ? "My WebApp" : name.trim();
        String slug = slugify(safeName);
        String pkg = "com.apkforge." + slug + "_" + id.substring(4, 8);

        // Generate dedicated persistent RSA-2048 signing identity for this project
        ApkSignerEngine.SigningIdentity identity = ApkSignerEngine.generateIdentity(safeName);
        saveKeystore(dir, identity);

        JSONObject proj = new JSONObject();
        proj.put("id", id);
        proj.put("appName", safeName);
        proj.put("packageId", pkg);
        proj.put("versionName", "1.0");
        proj.put("versionCode", 1);
        proj.put("mode", "url".equals(templateKey) ? "url" : "local");
        proj.put("startUrl", "url".equals(templateKey) ? "https://example.com" : "");
        proj.put("entryFile", "index.html");
        proj.put("orientation", "auto");
        proj.put("fullscreen", false);
        proj.put("statusBarColor", "#0B1110");
        proj.put("navBarColor", "#0B1110");
        proj.put("keepScreenOn", false);
        proj.put("zoomEnabled", false);
        proj.put("backButtonHistory", true);
        proj.put("splashEnabled", true);
        proj.put("splashColor", "#0B1110");
        proj.put("splashDurationMs", 350);
        proj.put("customUserAgent", "");
        proj.put("permInternet", true);
        proj.put("permCamera", false);
        proj.put("permAudio", false);
        proj.put("permLocation", false);
        proj.put("permVibrate", true);
        proj.put("certFingerprint", identity.sha256Fingerprint);
        proj.put("createdAt", System.currentTimeMillis());
        proj.put("updatedAt", System.currentTimeMillis());
        proj.put("builds", new JSONArray());

        writeUtf8(new File(dir, "project.json"), proj.toString(2));
        writeUtf8(new File(wwwDir, "index.html"), getStarterHtml(templateKey, safeName));

        // Generate default crisp icon
        byte[] iconPng = generateBadgeIcon(safeName.substring(0, 1).toUpperCase(Locale.ROOT), "#10B981", "#065F46");
        writeBytes(new File(dir, "icon.png"), iconPng);

        proj.put("iconDataUrl", "data:image/png;base64," + ApkSignerEngine.b64Encode(iconPng));
        return proj;
    }

    public JSONObject loadProject(String id) throws Exception {
        File dir = projectDir(id);
        JSONObject o = new JSONObject(readUtf8(new File(dir, "project.json")));
        o.put("iconDataUrl", readIconDataUrl(dir));
        return o;
    }

    public JSONObject saveProject(JSONObject proj) throws Exception {
        String id = proj.getString("id");
        File dir = projectDir(id);
        proj.remove("iconDataUrl");
        proj.put("updatedAt", System.currentTimeMillis());
        writeUtf8(new File(dir, "project.json"), proj.toString(2));
        proj.put("iconDataUrl", readIconDataUrl(dir));
        return proj;
    }

    public void deleteProject(String id) {
        deleteRecursive(projectDir(id));
    }

    public JSONObject duplicateProject(String id) throws Exception {
        JSONObject src = loadProject(id);
        String newId = "prj_" + UUID.randomUUID().toString().replace("-", "").substring(0, 12);
        File srcDir = projectDir(id);
        File dstDir = new File(projectsRoot, newId);
        copyDir(srcDir, dstDir);

        // Give copy a fresh packageId and fresh signing identity so both apps install side-by-side
        ApkSignerEngine.SigningIdentity identity = ApkSignerEngine.generateIdentity(src.optString("appName", "App"));
        saveKeystore(dstDir, identity);
        src.put("id", newId);
        src.put("appName", src.optString("appName", "App") + " Copy");
        src.put("packageId", src.optString("packageId", "com.apkforge.app") + "_copy");
        src.put("certFingerprint", identity.sha256Fingerprint);
        src.put("builds", new JSONArray());
        src.put("createdAt", System.currentTimeMillis());
        src.put("updatedAt", System.currentTimeMillis());
        src.remove("iconDataUrl");
        deleteRecursive(new File(dstDir, "builds"));
        new File(dstDir, "builds").mkdirs();
        writeUtf8(new File(dstDir, "project.json"), src.toString(2));
        src.put("iconDataUrl", readIconDataUrl(dstDir));
        return src;
    }

    public JSONArray listWwwFiles(String id) {
        JSONArray arr = new JSONArray();
        File wwwDir = new File(projectDir(id), "www");
        if (!wwwDir.isDirectory()) return arr;
        List<String> paths = new ArrayList<>();
        collectRelativeFiles(wwwDir, "", paths);
        Collections.sort(paths);
        for (String p : paths) {
            File f = new File(wwwDir, p);
            try {
                JSONObject item = new JSONObject();
                item.put("path", p);
                item.put("size", f.length());
                arr.put(item);
            } catch (Exception ignored) {}
        }
        return arr;
    }

    public String readWwwTextFile(String id, String relPath) throws Exception {
        File f = safeWwwFile(id, relPath);
        if (!f.isFile()) return "";
        return readUtf8(f);
    }

    public void writeWwwTextFile(String id, String relPath, String content) throws Exception {
        File f = safeWwwFile(id, relPath);
        if (f.getParentFile() != null) f.getParentFile().mkdirs();
        writeUtf8(f, content == null ? "" : content);
        touchProject(id);
    }

    public void writeWwwBinaryFile(String id, String relPath, byte[] data) throws Exception {
        File f = safeWwwFile(id, relPath);
        if (f.getParentFile() != null) f.getParentFile().mkdirs();
        writeBytes(f, data);
        touchProject(id);
    }

    public void deleteWwwFile(String id, String relPath) throws Exception {
        File f = safeWwwFile(id, relPath);
        if (f.isFile()) f.delete();
        touchProject(id);
    }

    public int importZipIntoWww(String id, InputStream zipStream) throws Exception {
        File wwwDir = new File(projectDir(id), "www");
        wwwDir.mkdirs();
        int count = 0;
        try (ZipInputStream zis = new ZipInputStream(zipStream)) {
            ZipEntry ze;
            while ((ze = zis.getNextEntry()) != null) {
                if (ze.isDirectory()) continue;
                String name = ze.getName().replace('\\', '/');
                while (name.startsWith("/")) name = name.substring(1);
                if (name.isEmpty() || name.contains("..")) continue;
                File out = safeWwwFile(id, name);
                if (out.getParentFile() != null) out.getParentFile().mkdirs();
                writeBytes(out, readAll(zis));
                count++;
            }
        }
        touchProject(id);
        return count;
    }

    public String setProjectIconFromBytes(String id, byte[] imgBytes) throws Exception {
        Bitmap bmp = BitmapFactory.decodeByteArray(imgBytes, 0, imgBytes.length);
        if (bmp == null) throw new IllegalArgumentException("Invalid image format");
        Bitmap square = scaleCenterCrop(bmp, 512);
        ByteArrayOutputStream bos = new ByteArrayOutputStream();
        square.compress(Bitmap.CompressFormat.PNG, 100, bos);
        byte[] png = bos.toByteArray();
        writeBytes(new File(projectDir(id), "icon.png"), png);
        touchProject(id);
        return "data:image/png;base64," + ApkSignerEngine.b64Encode(png);
    }

    public String generateProjectIcon(String id, String letter, String color1, String color2) throws Exception {
        byte[] png = generateBadgeIcon(letter, color1, color2);
        writeBytes(new File(projectDir(id), "icon.png"), png);
        touchProject(id);
        return "data:image/png;base64," + ApkSignerEngine.b64Encode(png);
    }

    public JSONObject bumpProjectVersion(String id, String type) throws Exception {
        JSONObject proj = loadProject(id);
        String cur = proj.optString("versionName", "1.0");
        int code = proj.optInt("versionCode", 1);
        String next = bumpXY(cur, "major".equalsIgnoreCase(type));
        proj.put("versionName", next);
        proj.put("versionCode", code + 1);
        return saveProject(proj);
    }

    public JSONObject buildProjectApk(String id) throws Exception {
        File dir = projectDir(id);
        JSONObject proj = loadProject(id);

        String appName = proj.optString("appName", "My App");
        String packageId = sanitizePackageId(proj.optString("packageId", "com.apkforge.app"));
        String versionName = proj.optString("versionName", "1.0");
        int versionCode = Math.max(1, proj.optInt("versionCode", 1));

        ApkSignerEngine.SigningIdentity identity = loadOrCreateKeystore(dir, appName);
        proj.put("certFingerprint", identity.sha256Fingerprint);

        byte[] templateBytes;
        try (InputStream is = context.getAssets().open("template-runtime.apk")) {
            templateBytes = readAll(is);
        }

        ApkBuilderCore.BuildSpec spec = new ApkBuilderCore.BuildSpec();
        spec.appName = appName;
        spec.packageId = packageId;
        spec.versionName = versionName;
        spec.versionCode = versionCode;
        String orient = proj.optString("orientation", "auto");
        spec.screenOrientation = "portrait".equals(orient) ? 1 : ("landscape".equals(orient) ? 0 : -1);
        spec.identity = identity;

        Set<String> perms = new HashSet<>();
        if (proj.optBoolean("permInternet", true)) {
            perms.add("android.permission.INTERNET");
            perms.add("android.permission.ACCESS_NETWORK_STATE");
        }
        if (proj.optBoolean("permCamera", false)) perms.add("android.permission.CAMERA");
        if (proj.optBoolean("permAudio", false)) perms.add("android.permission.RECORD_AUDIO");
        if (proj.optBoolean("permLocation", false)) {
            perms.add("android.permission.ACCESS_FINE_LOCATION");
            perms.add("android.permission.ACCESS_COARSE_LOCATION");
        }
        if (proj.optBoolean("permVibrate", true)) perms.add("android.permission.VIBRATE");
        spec.permissions = perms;

        // Runtime config JSON
        JSONObject rtCfg = new JSONObject();
        rtCfg.put("appName", appName);
        rtCfg.put("versionName", versionName);
        rtCfg.put("versionCode", versionCode);
        rtCfg.put("mode", proj.optString("mode", "local"));
        rtCfg.put("startUrl", proj.optString("startUrl", ""));
        rtCfg.put("entryFile", proj.optString("entryFile", "index.html"));
        rtCfg.put("statusBarColor", proj.optString("statusBarColor", "#0B1110"));
        rtCfg.put("navBarColor", proj.optString("navBarColor", "#0B1110"));
        rtCfg.put("fullscreen", proj.optBoolean("fullscreen", false));
        rtCfg.put("keepScreenOn", proj.optBoolean("keepScreenOn", false));
        rtCfg.put("zoomEnabled", proj.optBoolean("zoomEnabled", false));
        rtCfg.put("backButtonHistory", proj.optBoolean("backButtonHistory", true));
        rtCfg.put("splashEnabled", proj.optBoolean("splashEnabled", true));
        rtCfg.put("splashColor", proj.optString("splashColor", "#0B1110"));
        rtCfg.put("splashDurationMs", proj.optInt("splashDurationMs", 350));
        rtCfg.put("customUserAgent", proj.optString("customUserAgent", ""));
        spec.runtimeConfigJson = rtCfg.toString(2);

        // Bundle www files
        File wwwDir = new File(dir, "www");
        List<String> rels = new ArrayList<>();
        collectRelativeFiles(wwwDir, "", rels);
        for (String rel : rels) {
            spec.wwwFiles.put(rel, readBytes(new File(wwwDir, rel)));
        }

        // Generate all 5 Android mipmap densities from project icon.png
        File iconFile = new File(dir, "icon.png");
        if (iconFile.isFile()) {
            Bitmap baseIcon = BitmapFactory.decodeFile(iconFile.getAbsolutePath());
            if (baseIcon != null) {
                int[] sizes = {48, 72, 96, 144, 192};
                String[] names = {
                        "res/mipmap-mdpi/ic_launcher.png",
                        "res/mipmap-hdpi/ic_launcher.png",
                        "res/mipmap-xhdpi/ic_launcher.png",
                        "res/mipmap-xxhdpi/ic_launcher.png",
                        "res/mipmap-xxxhdpi/ic_launcher.png"
                };
                for (int i = 0; i < sizes.length; i++) {
                    Bitmap scaled = scaleCenterCrop(baseIcon, sizes[i]);
                    ByteArrayOutputStream bos = new ByteArrayOutputStream();
                    scaled.compress(Bitmap.CompressFormat.PNG, 100, bos);
                    spec.mipmapIcons.put(names[i], bos.toByteArray());
                }
            }
        }

        long t0 = System.currentTimeMillis();
        ApkBuilderCore.BuildOutput out = ApkBuilderCore.buildApk(templateBytes, spec);
        long elapsedMs = System.currentTimeMillis() - t0;

        String fileSlug = slugify(appName);
        String apkName = fileSlug + "-v" + versionName + "-c" + versionCode + ".apk";
        File buildFile = new File(new File(dir, "builds"), apkName);
        buildFile.getParentFile().mkdirs();
        writeBytes(buildFile, out.apkBytes);

        // Mirror to exports/<id>/<apkName> for ContentProvider install & share
        File exportFile = new File(new File(exportsRoot, id), apkName);
        exportFile.getParentFile().mkdirs();
        writeBytes(exportFile, out.apkBytes);

        JSONObject rec = new JSONObject();
        rec.put("fileName", apkName);
        rec.put("exportRel", id + "/" + apkName);
        rec.put("versionName", versionName);
        rec.put("versionCode", versionCode);
        rec.put("packageId", packageId);
        rec.put("size", out.apkBytes.length);
        rec.put("sha256", out.sha256);
        rec.put("elapsedMs", elapsedMs);
        rec.put("builtAt", new SimpleDateFormat("yyyy-MM-dd HH:mm", Locale.US).format(new Date()));

        JSONArray oldBuilds = proj.optJSONArray("builds");
        JSONArray newBuilds = new JSONArray();
        newBuilds.put(rec);
        if (oldBuilds != null) {
            for (int i = 0; i < Math.min(oldBuilds.length(), 49); i++) {
                newBuilds.put(oldBuilds.get(i));
            }
        }
        proj.put("builds", newBuilds);
        saveProject(proj);

        return rec;
    }

    public String exportProjectArchive(String id) throws Exception {
        File dir = projectDir(id);
        JSONObject proj = loadProject(id);
        String zipName = slugify(proj.optString("appName", "project")) + ".apkforge.zip";
        File outFile = new File(new File(exportsRoot, id), zipName);
        outFile.getParentFile().mkdirs();
        try (ZipOutputStream zos = new ZipOutputStream(new FileOutputStream(outFile))) {
            addFileToZip(zos, new File(dir, "project.json"), "project.json");
            addFileToZip(zos, new File(dir, "keystore.json"), "keystore.json");
            addFileToZip(zos, new File(dir, "icon.png"), "icon.png");
            File wwwDir = new File(dir, "www");
            List<String> rels = new ArrayList<>();
            collectRelativeFiles(wwwDir, "", rels);
            for (String rel : rels) {
                addFileToZip(zos, new File(wwwDir, rel), "www/" + rel);
            }
        }
        return id + "/" + zipName;
    }

    public JSONObject importProjectArchive(InputStream zipIn) throws Exception {
        String id = "prj_" + UUID.randomUUID().toString().replace("-", "").substring(0, 12);
        File dir = new File(projectsRoot, id);
        File wwwDir = new File(dir, "www");
        new File(dir, "builds").mkdirs();
        wwwDir.mkdirs();

        try (ZipInputStream zis = new ZipInputStream(zipIn)) {
            ZipEntry ze;
            while ((ze = zis.getNextEntry()) != null) {
                if (ze.isDirectory()) continue;
                String name = ze.getName().replace('\\', '/');
                while (name.startsWith("/")) name = name.substring(1);
                if (name.contains("..")) continue;
                if ("project.json".equals(name) || "keystore.json".equals(name) || "icon.png".equals(name) || name.startsWith("www/")) {
                    File dst = new File(dir, name);
                    if (dst.getParentFile() != null) dst.getParentFile().mkdirs();
                    writeBytes(dst, readAll(zis));
                }
            }
        }

        File pj = new File(dir, "project.json");
        JSONObject proj = pj.isFile() ? new JSONObject(readUtf8(pj)) : new JSONObject();
        proj.put("id", id);
        if (!proj.has("appName")) proj.put("appName", "Imported App");
        if (!proj.has("packageId")) proj.put("packageId", "com.apkforge." + id);
        if (!proj.has("versionName")) proj.put("versionName", "1.0");
        if (!proj.has("versionCode")) proj.put("versionCode", 1);
        proj.put("builds", new JSONArray());
        proj.put("updatedAt", System.currentTimeMillis());

        ApkSignerEngine.SigningIdentity identity = loadOrCreateKeystore(dir, proj.optString("appName", "App"));
        proj.put("certFingerprint", identity.sha256Fingerprint);
        writeUtf8(pj, proj.toString(2));
        proj.put("iconDataUrl", readIconDataUrl(dir));
        return proj;
    }

    public File resolveWwwAsset(String projectId, String relPath) {
        try {
            return safeWwwFile(projectId, relPath);
        } catch (Exception e) {
            return null;
        }
    }

    // --- Helpers ---

    private ApkSignerEngine.SigningIdentity loadOrCreateKeystore(File dir, String appName) throws Exception {
        File ks = new File(dir, "keystore.json");
        if (ks.isFile()) {
            JSONObject obj = new JSONObject(readUtf8(ks));
            return ApkSignerEngine.fromStored(
                    obj.getString("privateKeyPkcs8"),
                    obj.getString("publicKeyX509"),
                    obj.getString("certDer"),
                    obj.getString("serialHex")
            );
        }
        ApkSignerEngine.SigningIdentity id = ApkSignerEngine.generateIdentity(appName);
        saveKeystore(dir, id);
        return id;
    }

    private void saveKeystore(File dir, ApkSignerEngine.SigningIdentity id) throws Exception {
        JSONObject obj = new JSONObject();
        obj.put("privateKeyPkcs8", ApkSignerEngine.b64Encode(id.privateKeyPkcs8));
        obj.put("publicKeyX509", ApkSignerEngine.b64Encode(id.publicKeyX509));
        obj.put("certDer", ApkSignerEngine.b64Encode(id.certDer));
        obj.put("serialHex", id.serialNumber.toString(16));
        obj.put("sha256Fingerprint", id.sha256Fingerprint);
        writeUtf8(new File(dir, "keystore.json"), obj.toString(2));
    }

    private File projectDir(String id) {
        String safe = id.replaceAll("[^a-zA-Z0-9_-]", "");
        return new File(projectsRoot, safe);
    }

    private File safeWwwFile(String id, String relPath) throws Exception {
        File wwwDir = new File(projectDir(id), "www");
        wwwDir.mkdirs();
        String clean = (relPath == null ? "index.html" : relPath).replace('\\', '/');
        while (clean.startsWith("/")) clean = clean.substring(1);
        File target = new File(wwwDir, clean);
        String rootCanon = wwwDir.getCanonicalPath() + File.separator;
        String targetCanon = target.getCanonicalPath();
        if (!targetCanon.startsWith(rootCanon)) throw new SecurityException("Invalid file path");
        return target;
    }

    private void touchProject(String id) {
        try {
            File pj = new File(projectDir(id), "project.json");
            if (!pj.isFile()) return;
            JSONObject o = new JSONObject(readUtf8(pj));
            o.put("updatedAt", System.currentTimeMillis());
            writeUtf8(pj, o.toString(2));
        } catch (Exception ignored) {}
    }

    private String readIconDataUrl(File dir) {
        try {
            File f = new File(dir, "icon.png");
            if (f.isFile()) return "data:image/png;base64," + ApkSignerEngine.b64Encode(readBytes(f));
        } catch (Exception ignored) {}
        return "";
    }

    private static Bitmap scaleCenterCrop(Bitmap src, int size) {
        int sw = src.getWidth(), sh = src.getHeight();
        int side = Math.min(sw, sh);
        int x = (sw - side) / 2;
        int y = (sh - side) / 2;
        Bitmap cropped = Bitmap.createBitmap(src, x, y, side, side);
        return Bitmap.createScaledBitmap(cropped, size, size, true);
    }

    private static byte[] generateBadgeIcon(String letter, String hex1, String hex2) {
        int size = 512;
        Bitmap bmp = Bitmap.createBitmap(size, size, Bitmap.Config.ARGB_8888);
        Canvas c = new Canvas(bmp);
        Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        int c1 = parseColorSafe(hex1, 0xFF10B981);
        int c2 = parseColorSafe(hex2, 0xFF065F46);
        p.setShader(new LinearGradient(0, 0, size, size, c1, c2, Shader.TileMode.CLAMP));
        c.drawRoundRect(new RectF(16, 16, size - 16, size - 16), 116, 116, p);

        p.setShader(null);
        p.setStyle(Paint.Style.STROKE);
        p.setStrokeWidth(6);
        p.setColor(0x44FFFFFF);
        c.drawRoundRect(new RectF(19, 19, size - 19, size - 19), 114, 114, p);

        p.setStyle(Paint.Style.FILL);
        p.setColor(0xFFF5FBF8);
        p.setTextSize(230);
        p.setFakeBoldText(true);
        p.setTextAlign(Paint.Align.CENTER);
        String txt = (letter == null || letter.trim().isEmpty()) ? "A" : letter.trim().substring(0, Math.min(2, letter.trim().length()));
        Paint.FontMetrics fm = p.getFontMetrics();
        float cy = size / 2f - (fm.ascent + fm.descent) / 2f;
        c.drawText(txt, size / 2f, cy, p);

        ByteArrayOutputStream bos = new ByteArrayOutputStream();
        bmp.compress(Bitmap.CompressFormat.PNG, 100, bos);
        return bos.toByteArray();
    }

    private static int parseColorSafe(String hex, int fallback) {
        try { return Color.parseColor(hex); } catch (Exception e) { return fallback; }
    }

    public static String bumpXY(String cur, boolean major) {
        int maj = 1, min = 0;
        if (cur != null) {
            String[] p = cur.trim().split("\\.");
            try { maj = Integer.parseInt(p[0]); } catch (Exception ignored) {}
            if (p.length > 1) {
                try { min = Integer.parseInt(p[1]); } catch (Exception ignored) {}
            }
        }
        if (major) {
            maj++;
            min = 0;
        } else {
            if (min >= 9) { maj++; min = 0; }
            else { min++; }
        }
        return maj + "." + min;
    }

    private static String sanitizePackageId(String raw) {
        String s = raw == null ? "" : raw.trim().toLowerCase(Locale.ROOT).replaceAll("[^a-z0-9._]", "");
        if (!s.contains(".")) s = "com.apkforge." + (s.isEmpty() ? "app" : s);
        String[] parts = s.split("\\.");
        StringBuilder sb = new StringBuilder();
        for (String part : parts) {
            if (part.isEmpty()) continue;
            if (sb.length() > 0) sb.append('.');
            if (Character.isDigit(part.charAt(0))) sb.append('a');
            sb.append(part);
        }
        if (sb.indexOf(".") < 0) return "com.apkforge.app";
        return sb.toString();
    }

    private static String slugify(String s) {
        StringBuilder sb = new StringBuilder();
        for (char ch : s.toLowerCase(Locale.ROOT).toCharArray()) {
            if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9')) sb.append(ch);
            else if (sb.length() > 0 && sb.charAt(sb.length() - 1) != '_') sb.append('_');
        }
        String res = sb.toString().replaceAll("^_+|_+$", "");
        if (res.isEmpty()) return "app";
        if (Character.isDigit(res.charAt(0))) res = "a" + res;
        return res.length() > 24 ? res.substring(0, 24) : res;
    }

    private static String getStarterHtml(String key, String appName) {
        if ("clicker".equals(key)) {
            return "<!doctype html>\n<html lang=\"ru\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width,initial-scale=1,user-scalable=no\">\n<title>" + appName + "</title>\n<style>\n*{box-sizing:border-box}body{margin:0;min-height:100vh;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:20px;background:#0B1110;color:#F2F7F5;font-family:system-ui,sans-serif;padding:24px}\n.score{font-size:64px;font-weight:800;font-variant-numeric:tabular-nums;color:#34D399}\n.orb{width:176px;height:176px;border-radius:50%;border:2px solid rgba(52,211,153,.5);background:radial-gradient(circle at 30% 30%,#34D399,#059669);color:#042216;font-size:22px;font-weight:800;cursor:pointer;transition:transform 90ms ease}\n.orb:active{transform:scale(.91)}\n.ver{opacity:.6;font-size:13px}\n</style>\n</head>\n<body>\n<div class=\"score\" id=\"s\">0</div>\n<button class=\"orb\" id=\"btn\">TAP</button>\n<div class=\"ver\" id=\"v\"></div>\n<script>\nlet n=+(localStorage.getItem('score')||0);const s=document.getElementById('s');s.textContent=n;\ndocument.getElementById('btn').onclick=()=>{n++;s.textContent=n;localStorage.setItem('score',n);if(window.ApkForge)ApkForge.vibrate(20);};\nif(window.ApkForge)document.getElementById('v').textContent='v'+ApkForge.getVersion();\n</script>\n</body>\n</html>";
        }
        if ("notes".equals(key)) {
            return "<!doctype html>\n<html lang=\"ru\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\n<title>" + appName + "</title>\n<style>\n*{box-sizing:border-box}body{margin:0;background:#0B1110;color:#F2F7F5;font-family:system-ui,sans-serif;padding:20px}\nh1{margin:0 0 14px;font-size:22px;color:#34D399}\n.row{display:flex;gap:8px;margin-bottom:14px}input{flex:1;padding:12px;border-radius:12px;border:1px solid rgba(255,255,255,.14);background:#121B19;color:#F2F7F5;font-size:15px}\nbutton{padding:12px 16px;border-radius:12px;border:0;background:#10B981;color:#042216;font-weight:700}\n.item{display:flex;justify-content:space-between;align-items:center;padding:12px 14px;border-radius:12px;background:#121B19;border:1px solid rgba(255,255,255,.08);margin-bottom:8px}\n</style>\n</head>\n<body>\n<h1>" + appName + "</h1>\n<div class=\"row\"><input id=\"inp\" placeholder=\"Новая задача...\"><button id=\"add\">+</button></div>\n<div id=\"list\"></div>\n<script>\nlet items=JSON.parse(localStorage.getItem('tasks')||'[]');\nfunction draw(){document.getElementById('list').innerHTML=items.map((t,i)=>'<div class=\"item\"><span>'+t.replace(/</g,'&lt;')+'</span><button onclick=\"del('+i+')\">×</button></div>').join('');}\nwindow.del=i=>{items.splice(i,1);localStorage.setItem('tasks',JSON.stringify(items));draw();};\ndocument.getElementById('add').onclick=()=>{const v=inp.value.trim();if(!v)return;items.unshift(v);inp.value='';localStorage.setItem('tasks',JSON.stringify(items));draw();};\ndraw();\n</script>\n</body>\n</html>";
        }
        return "<!doctype html>\n<html lang=\"ru\">\n<head>\n  <meta charset=\"utf-8\">\n  <meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\n  <title>" + appName + "</title>\n  <style>\n    *{box-sizing:border-box}\n    body{margin:0;min-height:100vh;display:grid;place-items:center;background:#0B1110;color:#F2F7F5;font-family:system-ui,sans-serif;padding:24px}\n    .card{max-width:380px;width:100%;padding:28px;border-radius:20px;background:#121B19;border:1px solid rgba(255,255,255,.12);text-align:center}\n    h1{margin:0 0 8px;font-size:24px;color:#34D399}\n    p{margin:0 0 20px;color:#9CB3AB;line-height:1.5}\n    button{width:100%;padding:13px 18px;border-radius:12px;border:0;background:#10B981;color:#042216;font-size:15px;font-weight:700;cursor:pointer}\n  </style>\n</head>\n<body>\n  <div class=\"card\">\n    <h1>" + appName + "</h1>\n    <p>Готовое офлайн-приложение, собранное в ApkForge.</p>\n    <button onclick=\"ping()\">Проверить нативный мост</button>\n  </div>\n  <script>\n    function ping(){\n      if(window.ApkForge){\n        ApkForge.vibrate(30);\n        ApkForge.showToast(ApkForge.getAppName() + ' v' + ApkForge.getVersion());\n      } else {\n        alert('" + appName + "');\n      }\n    }\n  </script>\n</body>\n</html>\n";
    }

    private static void collectRelativeFiles(File root, String prefix, List<String> out) {
        File[] files = root.listFiles();
        if (files == null) return;
        for (File f : files) {
            String rel = prefix.isEmpty() ? f.getName() : prefix + "/" + f.getName();
            if (f.isDirectory()) collectRelativeFiles(f, rel, out);
            else out.add(rel);
        }
    }

    private static void addFileToZip(ZipOutputStream zos, File f, String entryName) throws Exception {
        if (!f.isFile()) return;
        zos.putNextEntry(new ZipEntry(entryName));
        zos.write(readBytes(f));
        zos.closeEntry();
    }

    private static void copyDir(File src, File dst) throws Exception {
        dst.mkdirs();
        File[] files = src.listFiles();
        if (files == null) return;
        for (File f : files) {
            File target = new File(dst, f.getName());
            if (f.isDirectory()) copyDir(f, target);
            else writeBytes(target, readBytes(f));
        }
    }

    private static void deleteRecursive(File f) {
        if (f == null || !f.exists()) return;
        if (f.isDirectory()) {
            File[] kids = f.listFiles();
            if (kids != null) for (File k : kids) deleteRecursive(k);
        }
        f.delete();
    }

    private static String readUtf8(File f) throws Exception {
        return new String(readBytes(f), StandardCharsets.UTF_8);
    }

    private static void writeUtf8(File f, String s) throws Exception {
        writeBytes(f, s.getBytes(StandardCharsets.UTF_8));
    }

    private static byte[] readBytes(File f) throws Exception {
        try (FileInputStream fis = new FileInputStream(f)) {
            return readAll(fis);
        }
    }

    private static void writeBytes(File f, byte[] data) throws Exception {
        try (FileOutputStream fos = new FileOutputStream(f)) {
            fos.write(data);
        }
    }

    private static byte[] readAll(InputStream is) throws Exception {
        ByteArrayOutputStream bos = new ByteArrayOutputStream();
        byte[] buf = new byte[8192];
        int n;
        while ((n = is.read(buf)) != -1) bos.write(buf, 0, n);
        return bos.toByteArray();
    }
}
