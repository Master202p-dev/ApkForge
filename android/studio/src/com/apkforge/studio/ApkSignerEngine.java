package com.apkforge.studio;

import java.io.ByteArrayOutputStream;
import java.math.BigInteger;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.charset.StandardCharsets;
import java.security.KeyFactory;
import java.security.KeyPair;
import java.security.KeyPairGenerator;
import java.security.MessageDigest;
import java.security.PrivateKey;
import java.security.PublicKey;
import java.security.SecureRandom;
import java.security.Signature;
import java.security.spec.PKCS8EncodedKeySpec;
import java.security.spec.X509EncodedKeySpec;
import java.util.LinkedHashMap;
import java.util.Map;

/**
 * Pure Java RSA-2048 keypair + self-signed X.509 v3 DER certificate +
 * PKCS#7 (APK Signature Scheme v1) + APK Signature Scheme v2 (0x7109871a).
 * Works identically on Android API 24-36 and standard JDK 8-21 with zero third-party deps.
 */
public final class ApkSignerEngine {

    private static final int CHUNK_SIZE = 1024 * 1024;
    private static final int SIG_ALG_RSA_PKCS1_V1_5_SHA256 = 0x0103;
    private static final int APK_SIG_SCHEME_V2_BLOCK_ID = 0x7109871a;

    public static final class SigningIdentity {
        public final byte[] privateKeyPkcs8;
        public final byte[] publicKeyX509;
        public final byte[] certDer;
        public final BigInteger serialNumber;
        public final String sha256Fingerprint;

        public SigningIdentity(byte[] priv, byte[] pub, byte[] cert, BigInteger serial) throws Exception {
            this.privateKeyPkcs8 = priv;
            this.publicKeyX509 = pub;
            this.certDer = cert;
            this.serialNumber = serial;
            this.sha256Fingerprint = computeCertFingerprint(cert);
        }

        public PrivateKey getPrivateKey() throws Exception {
            return KeyFactory.getInstance("RSA").generatePrivate(new PKCS8EncodedKeySpec(privateKeyPkcs8));
        }

        public PublicKey getPublicKey() throws Exception {
            return KeyFactory.getInstance("RSA").generatePublic(new X509EncodedKeySpec(publicKeyX509));
        }
    }

    public static SigningIdentity generateIdentity(String commonName) throws Exception {
        KeyPairGenerator kpg = KeyPairGenerator.getInstance("RSA");
        kpg.initialize(2048, new SecureRandom());
        KeyPair kp = kpg.generateKeyPair();

        byte[] serialBytes = new byte[8];
        new SecureRandom().nextBytes(serialBytes);
        serialBytes[0] = (byte) ((serialBytes[0] & 0x7F) | 0x01); // positive non-zero
        BigInteger serial = new BigInteger(1, serialBytes);

        byte[] pubDer = kp.getPublic().getEncoded();
        byte[] privDer = kp.getPrivate().getEncoded();
        byte[] certDer = buildSelfSignedX509(kp.getPrivate(), pubDer, serial, commonName);
        return new SigningIdentity(privDer, pubDer, certDer, serial);
    }

    public static SigningIdentity fromStored(String privB64, String pubB64, String certB64, String serialHex) throws Exception {
        byte[] priv = b64Decode(privB64);
        byte[] pub = b64Decode(pubB64);
        byte[] cert = b64Decode(certB64);
        BigInteger serial = new BigInteger(serialHex, 16);
        return new SigningIdentity(priv, pub, cert, serial);
    }

    public static String computeCertFingerprint(byte[] certDer) throws Exception {
        byte[] hash = MessageDigest.getInstance("SHA-256").digest(certDer);
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < hash.length; i++) {
            if (i > 0) sb.append(':');
            sb.append(String.format("%02X", hash[i] & 0xFF));
        }
        return sb.toString();
    }

    // --- v1 JAR Signature files (MANIFEST.MF, APKFORGE.SF, APKFORGE.RSA) ---

    public static Map<String, byte[]> buildV1MetaInf(Map<String, byte[]> entries, SigningIdentity id) throws Exception {
        StringBuilder mf = new StringBuilder();
        mf.append("Manifest-Version: 1.0\r\n");
        mf.append("Created-By: ApkForge\r\n\r\n");

        Map<String, String> entrySections = new LinkedHashMap<>();
        MessageDigest sha256 = MessageDigest.getInstance("SHA-256");

        for (Map.Entry<String, byte[]> e : entries.entrySet()) {
            String name = e.getKey();
            if (name.startsWith("META-INF/")) continue;
            String digestB64 = b64Encode(sha256.digest(e.getValue()));
            StringBuilder sec = new StringBuilder();
            appendManifestLine(sec, "Name: " + name);
            appendManifestLine(sec, "SHA-256-Digest: " + digestB64);
            sec.append("\r\n");
            String secStr = sec.toString();
            mf.append(secStr);
            entrySections.put(name, secStr);
        }

        byte[] mfBytes = mf.toString().getBytes(StandardCharsets.UTF_8);
        String mfDigestB64 = b64Encode(sha256.digest(mfBytes));

        StringBuilder sf = new StringBuilder();
        sf.append("Signature-Version: 1.0\r\n");
        sf.append("Created-By: ApkForge\r\n");
        sf.append("SHA-256-Digest-Manifest: ").append(mfDigestB64).append("\r\n");
        sf.append("X-Android-APK-Signed: 2\r\n\r\n");

        for (Map.Entry<String, String> sec : entrySections.entrySet()) {
            String secDigestB64 = b64Encode(sha256.digest(sec.getValue().getBytes(StandardCharsets.UTF_8)));
            appendManifestLine(sf, "Name: " + sec.getKey());
            appendManifestLine(sf, "SHA-256-Digest: " + secDigestB64);
            sf.append("\r\n");
        }

        byte[] sfBytes = sf.toString().getBytes(StandardCharsets.UTF_8);
        byte[] rsaBlock = buildPkcs7SignedData(sfBytes, id);

        Map<String, byte[]> meta = new LinkedHashMap<>();
        meta.put("META-INF/MANIFEST.MF", mfBytes);
        meta.put("META-INF/APKFORGE.SF", sfBytes);
        meta.put("META-INF/APKFORGE.RSA", rsaBlock);
        return meta;
    }

    private static void appendManifestLine(StringBuilder sb, String line) {
        byte[] utf8 = line.getBytes(StandardCharsets.UTF_8);
        if (utf8.length <= 70) {
            sb.append(line).append("\r\n");
            return;
        }
        int offset = 0;
        boolean first = true;
        while (offset < utf8.length) {
            int maxBytes = first ? 70 : 69;
            int len = Math.min(maxBytes, utf8.length - offset);
            // Do not split mid-UTF8 continuation byte
            while (offset + len < utf8.length && (utf8[offset + len] & 0xC0) == 0x80) {
                len--;
            }
            if (!first) sb.append(' ');
            sb.append(new String(utf8, offset, len, StandardCharsets.UTF_8)).append("\r\n");
            offset += len;
            first = false;
        }
    }

    // --- v2 APK Signature Scheme (0x7109871a) ---

    public static byte[] applyV2Signature(byte[] zipBytes, SigningIdentity id) throws Exception {
        int eocdOff = findEocdOffset(zipBytes);
        if (eocdOff < 0) throw new IllegalArgumentException("ZIP EOCD not found");

        ByteBuffer bb = ByteBuffer.wrap(zipBytes).order(ByteOrder.LITTLE_ENDIAN);
        int cdSize = bb.getInt(eocdOff + 12);
        int cdOff = bb.getInt(eocdOff + 16);
        if (cdOff < 0 || cdOff + cdSize != eocdOff) {
            throw new IllegalArgumentException("Invalid ZIP Central Directory offsets");
        }

        // Section 1: [0, cdOff), Section 3: [cdOff, eocdOff), Section 4: [eocdOff, len)
        byte[] eocdForHash = new byte[zipBytes.length - eocdOff];
        System.arraycopy(zipBytes, eocdOff, eocdForHash, 0, eocdForHash.length);
        // Per APK Sig v2 spec, EOCD's CD offset in integrity hash is the Signing Block offset (= original cdOff)
        ByteBuffer.wrap(eocdForHash).order(ByteOrder.LITTLE_ENDIAN).putInt(16, cdOff);

        ByteArrayOutputStream chunkDigests = new ByteArrayOutputStream();
        int totalChunks = 0;
        totalChunks += hashSectionChunks(zipBytes, 0, cdOff, chunkDigests);
        totalChunks += hashSectionChunks(zipBytes, cdOff, cdSize, chunkDigests);
        totalChunks += hashSectionChunks(eocdForHash, 0, eocdForHash.length, chunkDigests);

        MessageDigest topMd = MessageDigest.getInstance("SHA-256");
        topMd.update((byte) 0x5a);
        topMd.update(int32LE(totalChunks));
        topMd.update(chunkDigests.toByteArray());
        byte[] topDigest = topMd.digest();

        // Build signed_data
        byte[] digestItem = concat(int32LE(SIG_ALG_RSA_PKCS1_V1_5_SHA256), lenPrefixed(topDigest));
        byte[] digests = lenPrefixed(lenPrefixed(digestItem));
        byte[] certs = lenPrefixed(lenPrefixed(id.certDer));
        byte[] addAttrs = lenPrefixed(new byte[0]);
        byte[] signedData = concat(digests, certs, addAttrs);

        // Sign signedData with RSA-2048 SHA-256
        Signature sig = Signature.getInstance("SHA256withRSA");
        sig.initSign(id.getPrivateKey());
        sig.update(signedData);
        byte[] rawSig = sig.sign();

        byte[] sigItem = concat(int32LE(SIG_ALG_RSA_PKCS1_V1_5_SHA256), lenPrefixed(rawSig));
        byte[] signatures = lenPrefixed(lenPrefixed(sigItem));
        byte[] pubKey = lenPrefixed(id.publicKeyX509);

        byte[] signer = lenPrefixed(concat(lenPrefixed(signedData), signatures, pubKey));
        byte[] signers = lenPrefixed(signer);

        // Build APK Signing Block pair (ID = 0x7109871a)
        byte[] pairHeader = concat(int64LE(4L + signers.length), int32LE(APK_SIG_SCHEME_V2_BLOCK_ID));
        byte[] v2Pair = concat(pairHeader, signers);

        long blockSizeField = (long) v2Pair.length + 8L + 16L;
        byte[] magic = "APK Sig Block 42".getBytes(StandardCharsets.US_ASCII);
        byte[] apkSigningBlock = concat(int64LE(blockSizeField), v2Pair, int64LE(blockSizeField), magic);

        // Assemble final APK: [entries] + [APK Signing Block] + [Central Directory] + [updated EOCD]
        int newCdOff = cdOff + apkSigningBlock.length;
        byte[] finalEocd = new byte[eocdForHash.length];
        System.arraycopy(eocdForHash, 0, finalEocd, 0, finalEocd.length);
        ByteBuffer.wrap(finalEocd).order(ByteOrder.LITTLE_ENDIAN).putInt(16, newCdOff);

        ByteArrayOutputStream out = new ByteArrayOutputStream(zipBytes.length + apkSigningBlock.length);
        out.write(zipBytes, 0, cdOff);
        out.write(apkSigningBlock);
        out.write(zipBytes, cdOff, cdSize);
        out.write(finalEocd);
        return out.toByteArray();
    }

    private static int hashSectionChunks(byte[] data, int offset, int length, ByteArrayOutputStream out) throws Exception {
        MessageDigest md = MessageDigest.getInstance("SHA-256");
        int count = 0;
        int pos = offset;
        int end = offset + length;
        while (pos < end) {
            int chunkLen = Math.min(CHUNK_SIZE, end - pos);
            md.reset();
            md.update((byte) 0xa5);
            md.update(int32LE(chunkLen));
            md.update(data, pos, chunkLen);
            out.write(md.digest());
            pos += chunkLen;
            count++;
        }
        return count;
    }

    private static int findEocdOffset(byte[] zip) {
        int minOff = Math.max(0, zip.length - 65557);
        for (int i = zip.length - 22; i >= minOff; i--) {
            if (zip[i] == 0x50 && zip[i + 1] == 0x4B && zip[i + 2] == 0x05 && zip[i + 3] == 0x06) {
                int commentLen = (zip[i + 20] & 0xFF) | ((zip[i + 21] & 0xFF) << 8);
                if (i + 22 + commentLen == zip.length) return i;
            }
        }
        return -1;
    }

    // --- Minimal ASN.1 DER encoder for X.509 v3 & PKCS#7 SignedData ---

    private static byte[] buildSelfSignedX509(PrivateKey priv, byte[] pubSpkiDer, BigInteger serial, String cn) throws Exception {
        byte[] dn = buildDistinguishedName(cn == null || cn.trim().isEmpty() ? "ApkForge App" : cn.trim());
        byte[] algSha256Rsa = derSequence(derOid("1.2.840.113549.1.1.11"), derNull());

        // Validity: 2025-01-01 (UTCTime) .. 2055-01-01 (GeneralizedTime) per RFC 5280
        byte[] notBefore = derTag(0x17, "250101000000Z".getBytes(StandardCharsets.US_ASCII));
        byte[] notAfter = derTag(0x18, "20550101000000Z".getBytes(StandardCharsets.US_ASCII));
        byte[] validity = derSequence(notBefore, notAfter);

        byte[] version = derTag(0xA0, derInteger(BigInteger.valueOf(2))); // v3
        byte[] serialDer = derInteger(serial);

        byte[] tbs = derSequence(
                version,
                serialDer,
                algSha256Rsa,
                dn,
                validity,
                dn,
                pubSpkiDer
        );

        Signature sig = Signature.getInstance("SHA256withRSA");
        sig.initSign(priv);
        sig.update(tbs);
        byte[] sigBytes = sig.sign();

        return derSequence(tbs, algSha256Rsa, derBitString(sigBytes));
    }

    private static byte[] buildPkcs7SignedData(byte[] sfBytes, SigningIdentity id) throws Exception {
        byte[] algSha256 = derSequence(derOid("2.16.840.1.101.3.4.2.1"), derNull());
        byte[] algRsa = derSequence(derOid("1.2.840.113549.1.1.1"), derNull());

        Signature sig = Signature.getInstance("SHA256withRSA");
        sig.initSign(id.getPrivateKey());
        sig.update(sfBytes);
        byte[] rawSig = sig.sign();

        // Extract exact Issuer DN bytes from certDer so SignerIdentifier matches 100%
        byte[] issuerDn = extractIssuerFromCert(id.certDer);
        byte[] sid = derSequence(issuerDn, derInteger(id.serialNumber));

        byte[] signerInfo = derSequence(
                derInteger(BigInteger.ONE),
                sid,
                algSha256,
                algRsa,
                derOctetString(rawSig)
        );

        byte[] signedData = derSequence(
                derInteger(BigInteger.ONE),
                derSet(algSha256),
                derSequence(derOid("1.2.840.113549.1.7.1")),
                derTag(0xA0, id.certDer),
                derSet(signerInfo)
        );

        return derSequence(
                derOid("1.2.840.113549.1.7.2"),
                derTag(0xA0, signedData)
        );
    }

    private static byte[] extractIssuerFromCert(byte[] certDer) {
        // Certificate -> SEQUENCE[0]=tbsCertificate -> SEQUENCE[3]=issuer
        int[] certContent = readDerTlv(certDer, 0);
        int[] tbsContent = readDerTlv(certDer, certContent[0]);
        int p = tbsContent[0];
        // Skip [0] version (optional), serialNumber, signature alg
        if ((certDer[p] & 0xFF) == 0xA0) {
            int[] v = readDerTlv(certDer, p);
            p = v[0] + v[1];
        }
        int[] serial = readDerTlv(certDer, p);
        p = serial[0] + serial[1];
        int[] alg = readDerTlv(certDer, p);
        p = alg[0] + alg[1];
        int[] issuer = readDerTlv(certDer, p);
        int totalLen = (issuer[0] + issuer[1]) - p;
        byte[] out = new byte[totalLen];
        System.arraycopy(certDer, p, out, 0, totalLen);
        return out;
    }

    private static int[] readDerTlv(byte[] data, int off) {
        int p = off + 1;
        int len = data[p++] & 0xFF;
        if ((len & 0x80) != 0) {
            int n = len & 0x7F;
            len = 0;
            for (int i = 0; i < n; i++) len = (len << 8) | (data[p++] & 0xFF);
        }
        return new int[]{p, len};
    }

    private static byte[] buildDistinguishedName(String cn) {
        String safeCn = cn.length() > 60 ? cn.substring(0, 60) : cn;
        byte[] cnAttr = derSet(derSequence(derOid("2.5.4.3"), derUtf8String(safeCn)));
        byte[] orgAttr = derSet(derSequence(derOid("2.5.4.10"), derUtf8String("ApkForge")));
        return derSequence(cnAttr, orgAttr);
    }

    private static byte[] derTag(int tag, byte[] content) {
        ByteArrayOutputStream bos = new ByteArrayOutputStream();
        bos.write(tag);
        writeDerLength(bos, content.length);
        bos.write(content, 0, content.length);
        return bos.toByteArray();
    }

    private static byte[] derSequence(byte[]... items) {
        return derTag(0x30, concat(items));
    }

    private static byte[] derSet(byte[]... items) {
        return derTag(0x31, concat(items));
    }

    private static byte[] derNull() {
        return new byte[]{0x05, 0x00};
    }

    private static byte[] derInteger(BigInteger v) {
        return derTag(0x02, v.toByteArray());
    }

    private static byte[] derBitString(byte[] bytes) {
        byte[] body = new byte[bytes.length + 1];
        body[0] = 0x00;
        System.arraycopy(bytes, 0, body, 1, bytes.length);
        return derTag(0x03, body);
    }

    private static byte[] derOctetString(byte[] bytes) {
        return derTag(0x04, bytes);
    }

    private static byte[] derUtf8String(String s) {
        return derTag(0x0C, s.getBytes(StandardCharsets.UTF_8));
    }

    private static byte[] derOid(String oid) {
        String[] parts = oid.split("\\.");
        ByteArrayOutputStream bos = new ByteArrayOutputStream();
        int first = Integer.parseInt(parts[0]) * 40 + Integer.parseInt(parts[1]);
        bos.write(first);
        for (int i = 2; i < parts.length; i++) {
            long val = Long.parseLong(parts[i]);
            byte[] tmp = new byte[10];
            int idx = 9;
            tmp[idx--] = (byte) (val & 0x7F);
            val >>>= 7;
            while (val > 0) {
                tmp[idx--] = (byte) ((val & 0x7F) | 0x80);
                val >>>= 7;
            }
            bos.write(tmp, idx + 1, 9 - idx);
        }
        return derTag(0x06, bos.toByteArray());
    }

    private static void writeDerLength(ByteArrayOutputStream bos, int len) {
        if (len < 128) {
            bos.write(len);
        } else if (len < 256) {
            bos.write(0x81);
            bos.write(len);
        } else if (len < 65536) {
            bos.write(0x82);
            bos.write((len >> 8) & 0xFF);
            bos.write(len & 0xFF);
        } else {
            bos.write(0x83);
            bos.write((len >> 16) & 0xFF);
            bos.write((len >> 8) & 0xFF);
            bos.write(len & 0xFF);
        }
    }

    private static byte[] lenPrefixed(byte[] data) {
        return concat(int32LE(data.length), data);
    }

    private static byte[] int32LE(int v) {
        return ByteBuffer.allocate(4).order(ByteOrder.LITTLE_ENDIAN).putInt(v).array();
    }

    private static byte[] int64LE(long v) {
        return ByteBuffer.allocate(8).order(ByteOrder.LITTLE_ENDIAN).putLong(v).array();
    }

    private static byte[] concat(byte[]... arrays) {
        int total = 0;
        for (byte[] a : arrays) total += a.length;
        byte[] out = new byte[total];
        int p = 0;
        for (byte[] a : arrays) {
            System.arraycopy(a, 0, out, p, a.length);
            p += a.length;
        }
        return out;
    }

    private static final char[] B64_CHARS = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/".toCharArray();

    /** Pure Java Base64 encoder compatible with Android API 24+ (no java.util.Base64 API 26 requirement). */
    public static String b64Encode(byte[] data) {
        StringBuilder sb = new StringBuilder(((data.length + 2) / 3) * 4);
        int i = 0;
        while (i < data.length) {
            int b0 = data[i++] & 0xFF;
            boolean has1 = i < data.length;
            int b1 = has1 ? (data[i++] & 0xFF) : 0;
            boolean has2 = i < data.length;
            int b2 = has2 ? (data[i++] & 0xFF) : 0;
            sb.append(B64_CHARS[b0 >>> 2]);
            sb.append(B64_CHARS[((b0 & 0x03) << 4) | (b1 >>> 4)]);
            sb.append(has1 ? B64_CHARS[((b1 & 0x0F) << 2) | (b2 >>> 6)] : '=');
            sb.append(has2 ? B64_CHARS[b2 & 0x3F] : '=');
        }
        return sb.toString();
    }

    /** Pure Java Base64 decoder compatible with Android API 24+. */
    public static byte[] b64Decode(String s) {
        if (s == null) return new byte[0];
        ByteArrayOutputStream out = new ByteArrayOutputStream((s.length() * 3) / 4);
        int val = 0, bits = -8;
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            int d;
            if (c >= 'A' && c <= 'Z') d = c - 'A';
            else if (c >= 'a' && c <= 'z') d = c - 'a' + 26;
            else if (c >= '0' && c <= '9') d = c - '0' + 52;
            else if (c == '+') d = 62;
            else if (c == '/') d = 63;
            else if (c == '=') break;
            else continue;
            val = (val << 6) | d;
            bits += 6;
            if (bits >= 0) {
                out.write((val >>> bits) & 0xFF);
                bits -= 8;
            }
        }
        return out.toByteArray();
    }
}
