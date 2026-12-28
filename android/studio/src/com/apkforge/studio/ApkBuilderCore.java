package com.apkforge.studio;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.zip.CRC32;
import java.util.zip.Deflater;
import java.util.zip.ZipEntry;
import java.util.zip.ZipInputStream;

/**
 * Pure Java offline APK assembler:
 * Reads template-runtime.apk -> patches binary AndroidManifest.xml -> replaces icons ->
 * bundles assets/www/* + assets/apkforge_config.json -> writes 4-byte aligned ZIP
 * (with STORED resources.arsc for Android 11+ compatibility) -> signs with v1 + v2!
 */
public final class ApkBuilderCore {

    public static final class BuildSpec {
        public String appName = "My App";
        public String packageId = "com.apkforge.myapp";
        public String versionName = "1.0";
        public int versionCode = 1;
        public int screenOrientation = -1; // -1=auto, 1=portrait, 0=landscape
        public Set<String> permissions;
        public String runtimeConfigJson;
        public Map<String, byte[]> wwwFiles = new LinkedHashMap<>();
        public Map<String, byte[]> mipmapIcons = new LinkedHashMap<>(); // e.g. "res/mipmap-xxxhdpi/ic_launcher.png" -> png bytes
        public ApkSignerEngine.SigningIdentity identity;
    }

    public static final class BuildOutput {
        public final byte[] apkBytes;
        public final String sha256;

        public BuildOutput(byte[] apkBytes, String sha256) {
            this.apkBytes = apkBytes;
            this.sha256 = sha256;
        }
    }

    public static BuildOutput buildApk(byte[] templateApkBytes, BuildSpec spec) throws Exception {
        Map<String, byte[]> entries = new LinkedHashMap<>();

        // 1. Read template-runtime.apk entries (skip existing META-INF and assets/www/*)
        try (ZipInputStream zis = new ZipInputStream(new ByteArrayInputStream(templateApkBytes))) {
            ZipEntry ze;
            while ((ze = zis.getNextEntry()) != null) {
                if (ze.isDirectory()) continue;
                String name = ze.getName().replace('\\', '/');
                if (name.startsWith("META-INF/")) continue;
                if (name.startsWith("assets/www/")) continue;
                if ("assets/apkforge_config.json".equals(name)) continue;
                entries.put(name, readAll(zis));
            }
        }

        // 2. Patch binary AndroidManifest.xml
        byte[] rawManifest = entries.get("AndroidManifest.xml");
        if (rawManifest == null) throw new IllegalStateException("Template missing AndroidManifest.xml");
        byte[] patchedManifest = AxmlPatcher.patchManifest(
                rawManifest,
                spec.packageId,
                spec.appName,
                spec.versionName,
                spec.versionCode,
                spec.screenOrientation,
                spec.permissions
        );
        entries.put("AndroidManifest.xml", patchedManifest);

        // 3. Replace mipmap icons (matching compiled -v4 paths like res/mipmap-xxxhdpi-v4/ic_launcher.png!)
        if (spec.mipmapIcons != null) {
            for (Map.Entry<String, byte[]> ic : spec.mipmapIcons.entrySet()) {
                if (ic.getValue() == null || ic.getValue().length == 0) continue;
                String targetKey = ic.getKey();
                // Map "res/mipmap-mdpi/ic_launcher.png" -> existing "res/mipmap-mdpi-v4/ic_launcher.png" if present
                String v4Key = targetKey.replace("/ic_launcher.png", "-v4/ic_launcher.png");
                if (entries.containsKey(v4Key)) {
                    entries.put(v4Key, ic.getValue());
                } else {
                    entries.put(targetKey, ic.getValue());
                }
            }
        }

        // 4. Write runtime config JSON & user web assets
        if (spec.runtimeConfigJson != null) {
            entries.put("assets/apkforge_config.json", spec.runtimeConfigJson.getBytes(StandardCharsets.UTF_8));
        }
        if (spec.wwwFiles != null) {
            for (Map.Entry<String, byte[]> f : spec.wwwFiles.entrySet()) {
                String clean = f.getKey().replace('\\', '/');
                while (clean.startsWith("/")) clean = clean.substring(1);
                if (clean.isEmpty() || clean.contains("..")) continue;
                entries.put("assets/www/" + clean, f.getValue());
            }
        }

        // 5. Generate v1 JAR signature entries (META-INF/MANIFEST.MF, APKFORGE.SF, APKFORGE.RSA)
        Map<String, byte[]> metaInf = ApkSignerEngine.buildV1MetaInf(entries, spec.identity);
        entries.putAll(metaInf);

        // 6. Write 4-byte aligned ZIP (resources.arsc & PNGs STORED & 4-byte aligned per Android 11+ spec)
        byte[] alignedZip = writeAlignedZip(entries);

        // 7. Apply APK Signature Scheme v2 block
        byte[] signedApk = ApkSignerEngine.applyV2Signature(alignedZip, spec.identity);

        // 8. Compute SHA-256 of final APK
        byte[] hash = MessageDigest.getInstance("SHA-256").digest(signedApk);
        StringBuilder hex = new StringBuilder(64);
        for (byte b : hash) hex.append(String.format("%02x", b & 0xFF));
        return new BuildOutput(signedApk, hex.toString());
    }

    private static final class CdRecord {
        byte[] nameBytes;
        int method;
        long crc;
        int compSize;
        int uncompSize;
        int localOffset;
    }

    private static byte[] writeAlignedZip(Map<String, byte[]> entries) throws Exception {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        List<CdRecord> records = new ArrayList<>(entries.size());

        // DOS timestamp: 2026-01-01 00:00:00 (deterministic)
        int dosTime = 0x0000;
        int dosDate = ((2026 - 1980) << 9) | (1 << 5) | 1;

        for (Map.Entry<String, byte[]> e : entries.entrySet()) {
            String name = e.getKey();
            byte[] raw = e.getValue();
            byte[] nameBytes = name.getBytes(StandardCharsets.UTF_8);

            CRC32 crc32 = new CRC32();
            crc32.update(raw);
            long crc = crc32.getValue();

            boolean mustStore = "resources.arsc".equals(name) || name.endsWith(".png") || name.endsWith(".webp") || name.endsWith(".jpg");
            int method;
            byte[] payload;
            if (mustStore) {
                method = 0; // STORED
                payload = raw;
            } else {
                byte[] deflated = deflateRaw(raw);
                if (deflated.length < raw.length) {
                    method = 8; // DEFLATED
                    payload = deflated;
                } else {
                    method = 0;
                    payload = raw;
                }
            }

            int localOff = out.size();
            // Compute exact 0..3 byte extra padding so STORED data starts on 4-byte boundary!
            int padLen = 0;
            if (method == 0) {
                int dataStartWithoutExtra = localOff + 30 + nameBytes.length;
                padLen = (4 - (dataStartWithoutExtra & 3)) & 3;
            }

            ByteBuffer lfh = ByteBuffer.allocate(30).order(ByteOrder.LITTLE_ENDIAN);
            lfh.putInt(0x04034B50);
            lfh.putShort((short) 20);
            lfh.putShort((short) 0x0800); // UTF-8 filename flag
            lfh.putShort((short) method);
            lfh.putShort((short) dosTime);
            lfh.putShort((short) dosDate);
            lfh.putInt((int) crc);
            lfh.putInt(payload.length);
            lfh.putInt(raw.length);
            lfh.putShort((short) nameBytes.length);
            lfh.putShort((short) padLen);

            out.write(lfh.array());
            out.write(nameBytes);
            for (int p = 0; p < padLen; p++) out.write(0);
            out.write(payload);

            CdRecord rec = new CdRecord();
            rec.nameBytes = nameBytes;
            rec.method = method;
            rec.crc = crc;
            rec.compSize = payload.length;
            rec.uncompSize = raw.length;
            rec.localOffset = localOff;
            records.add(rec);
        }

        int cdStart = out.size();
        for (CdRecord r : records) {
            ByteBuffer cd = ByteBuffer.allocate(46).order(ByteOrder.LITTLE_ENDIAN);
            cd.putInt(0x02014B50);
            cd.putShort((short) 20);
            cd.putShort((short) 20);
            cd.putShort((short) 0x0800); // UTF-8
            cd.putShort((short) r.method);
            cd.putShort((short) dosTime);
            cd.putShort((short) dosDate);
            cd.putInt((int) r.crc);
            cd.putInt(r.compSize);
            cd.putInt(r.uncompSize);
            cd.putShort((short) r.nameBytes.length);
            cd.putShort((short) 0); // extraLen
            cd.putShort((short) 0); // commentLen
            cd.putShort((short) 0); // diskStart
            cd.putShort((short) 0); // internalAttrs
            cd.putInt(0);           // externalAttrs
            cd.putInt(r.localOffset);
            out.write(cd.array());
            out.write(r.nameBytes);
        }
        int cdSize = out.size() - cdStart;

        ByteBuffer eocd = ByteBuffer.allocate(22).order(ByteOrder.LITTLE_ENDIAN);
        eocd.putInt(0x06054B50);
        eocd.putShort((short) 0);
        eocd.putShort((short) 0);
        eocd.putShort((short) records.size());
        eocd.putShort((short) records.size());
        eocd.putInt(cdSize);
        eocd.putInt(cdStart);
        eocd.putShort((short) 0);
        out.write(eocd.array());

        return out.toByteArray();
    }

    private static byte[] deflateRaw(byte[] input) {
        Deflater def = new Deflater(Deflater.DEFAULT_COMPRESSION, true);
        def.setInput(input);
        def.finish();
        ByteArrayOutputStream bos = new ByteArrayOutputStream(input.length);
        byte[] buf = new byte[8192];
        while (!def.finished()) {
            int n = def.deflate(buf);
            if (n == 0) break;
            bos.write(buf, 0, n);
        }
        def.end();
        return bos.toByteArray();
    }

    private static byte[] readAll(InputStream is) throws Exception {
        ByteArrayOutputStream bos = new ByteArrayOutputStream();
        byte[] buf = new byte[8192];
        int n;
        while ((n = is.read(buf)) != -1) bos.write(buf, 0, n);
        return bos.toByteArray();
    }
}
