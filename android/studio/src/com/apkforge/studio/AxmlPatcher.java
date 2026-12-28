package com.apkforge.studio;

import java.io.ByteArrayOutputStream;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.List;
import java.util.Set;

/**
 * Pure Java binary AndroidManifest.xml (AXML) patcher.
 * Zero Android SDK dependencies so it runs both on Android and desktop JVM tests.
 */
public final class AxmlPatcher {

    private static final int RES_XML_TYPE = 0x0003;
    private static final int RES_STRING_POOL_TYPE = 0x0001;
    private static final int RES_XML_RESOURCE_MAP_TYPE = 0x0180;
    private static final int RES_XML_START_ELEMENT_TYPE = 0x0102;
    private static final int RES_XML_END_ELEMENT_TYPE = 0x0103;

    private static final int UTF8_FLAG = 1 << 8;
    private static final byte TYPE_STRING = 0x03;
    private static final byte TYPE_INT_DEC = 0x10;

    public static byte[] patchManifest(
            byte[] axmlBytes,
            String packageId,
            String appName,
            String versionName,
            int versionCode,
            int screenOrientation,
            Set<String> enabledPermissions) {

        ByteBuffer buf = ByteBuffer.wrap(axmlBytes).order(ByteOrder.LITTLE_ENDIAN);
        int rootType = buf.getShort(0) & 0xFFFF;
        int rootHeaderSize = buf.getShort(2) & 0xFFFF;
        int rootSize = buf.getInt(4);
        if (rootType != RES_XML_TYPE || rootSize > axmlBytes.length) {
            throw new IllegalArgumentException("Invalid AXML header");
        }

        // 1. Parse all top-level chunks inside RES_XML_TYPE
        List<byte[]> chunks = new ArrayList<>();
        List<Integer> chunkTypes = new ArrayList<>();
        int pos = rootHeaderSize;
        while (pos + 8 <= rootSize) {
            int cType = buf.getShort(pos) & 0xFFFF;
            int cSize = buf.getInt(pos + 4);
            if (cSize < 8 || pos + cSize > rootSize) {
                throw new IllegalArgumentException("Corrupt AXML chunk at " + pos);
            }
            byte[] chunk = new byte[cSize];
            System.arraycopy(axmlBytes, pos, chunk, 0, cSize);
            chunks.add(chunk);
            chunkTypes.add(cType);
            pos += cSize;
        }

        if (chunks.isEmpty() || chunkTypes.get(0) != RES_STRING_POOL_TYPE) {
            throw new IllegalArgumentException("AXML missing StringPool chunk");
        }

        // 2. Decode StringPool into mutable list of strings
        List<String> strings = parseStringPool(chunks.get(0));

        // Helper indices for appended values (appending preserves all RES_XML_RESOURCE_MAP indices!)
        int pkgIdx = appendString(strings, packageId);
        int verNameIdx = appendString(strings, versionName);
        int appNameIdx = appendString(strings, appName);

        // 3. Patch element chunks & filter disabled <uses-permission> pairs
        List<byte[]> outChunks = new ArrayList<>();
        outChunks.add(null); // placeholder for rebuilt StringPool

        boolean skipNextEnd = false;
        for (int i = 1; i < chunks.size(); i++) {
            int cType = chunkTypes.get(i);
            byte[] chunk = chunks.get(i);

            if (cType == RES_XML_END_ELEMENT_TYPE && skipNextEnd) {
                skipNextEnd = false;
                continue;
            }

            if (cType == RES_XML_START_ELEMENT_TYPE) {
                ByteBuffer cb = ByteBuffer.wrap(chunk).order(ByteOrder.LITTLE_ENDIAN);
                int headerSize = cb.getShort(2) & 0xFFFF;
                int nameIdx = cb.getInt(headerSize + 4);
                String tagName = getStringSafe(strings, nameIdx);

                int attrStart = cb.getShort(headerSize + 8) & 0xFFFF;
                int attrSize = cb.getShort(headerSize + 10) & 0xFFFF;
                int attrCount = cb.getShort(headerSize + 12) & 0xFFFF;
                int attrsBase = headerSize + attrStart;

                if ("uses-permission".equals(tagName) && enabledPermissions != null) {
                    String permName = null;
                    for (int a = 0; a < attrCount; a++) {
                        int aOff = attrsBase + a * attrSize;
                        String aName = getStringSafe(strings, cb.getInt(aOff + 4));
                        if ("name".equals(aName)) {
                            int vIdx = cb.getInt(aOff + 8);
                            if (vIdx < 0) vIdx = cb.getInt(aOff + 16);
                            permName = getStringSafe(strings, vIdx);
                        }
                    }
                    if (permName != null && !enabledPermissions.contains(permName)) {
                        skipNextEnd = true;
                        continue;
                    }
                } else {
                    for (int a = 0; a < attrCount; a++) {
                        int aOff = attrsBase + a * attrSize;
                        String aName = getStringSafe(strings, cb.getInt(aOff + 4));

                        if ("manifest".equals(tagName)) {
                            if ("package".equals(aName)) {
                                writeStringAttr(cb, aOff, pkgIdx);
                            } else if ("versionCode".equals(aName)) {
                                writeIntAttr(cb, aOff, versionCode);
                            } else if ("versionName".equals(aName)) {
                                writeStringAttr(cb, aOff, verNameIdx);
                            }
                        } else if ("application".equals(tagName)) {
                            if ("label".equals(aName)) {
                                writeStringAttr(cb, aOff, appNameIdx);
                            }
                        } else if ("activity".equals(tagName)) {
                            if ("label".equals(aName)) {
                                writeStringAttr(cb, aOff, appNameIdx);
                            } else if ("screenOrientation".equals(aName)) {
                                writeIntAttr(cb, aOff, screenOrientation);
                            }
                        }
                    }
                }
            }
            outChunks.add(chunk);
        }

        // 4. Rebuild StringPool in clean UTF-16LE format (universally supported API 1..36+)
        outChunks.set(0, buildStringPoolUtf16(strings));

        // 5. Assemble final RES_XML_TYPE buffer
        int totalSize = rootHeaderSize;
        for (byte[] c : outChunks) totalSize += c.length;

        ByteBuffer out = ByteBuffer.allocate(totalSize).order(ByteOrder.LITTLE_ENDIAN);
        out.putShort((short) RES_XML_TYPE);
        out.putShort((short) rootHeaderSize);
        out.putInt(totalSize);
        for (byte[] c : outChunks) out.put(c);
        return out.array();
    }

    private static int appendString(List<String> list, String value) {
        list.add(value == null ? "" : value);
        return list.size() - 1;
    }

    private static String getStringSafe(List<String> list, int idx) {
        if (idx < 0 || idx >= list.size()) return "";
        return list.get(idx);
    }

    private static void writeStringAttr(ByteBuffer cb, int attrOff, int strIdx) {
        cb.putInt(attrOff + 8, strIdx);      // rawValue
        cb.putShort(attrOff + 12, (short) 8); // typedValue.size
        cb.put(attrOff + 14, (byte) 0);       // res0
        cb.put(attrOff + 15, TYPE_STRING);    // dataType
        cb.putInt(attrOff + 16, strIdx);      // data
    }

    private static void writeIntAttr(ByteBuffer cb, int attrOff, int intVal) {
        cb.putInt(attrOff + 8, -1);           // rawValue = null
        cb.putShort(attrOff + 12, (short) 8); // typedValue.size
        cb.put(attrOff + 14, (byte) 0);       // res0
        cb.put(attrOff + 15, TYPE_INT_DEC);   // dataType
        cb.putInt(attrOff + 16, intVal);      // data
    }

    private static List<String> parseStringPool(byte[] chunk) {
        ByteBuffer cb = ByteBuffer.wrap(chunk).order(ByteOrder.LITTLE_ENDIAN);
        int headerSize = cb.getShort(2) & 0xFFFF;
        int stringCount = cb.getInt(8);
        int flags = cb.getInt(16);
        int stringsStart = cb.getInt(20);
        boolean isUtf8 = (flags & UTF8_FLAG) != 0;

        List<String> result = new ArrayList<>(stringCount);
        for (int i = 0; i < stringCount; i++) {
            int strOff = stringsStart + cb.getInt(headerSize + i * 4);
            if (isUtf8) {
                int p = strOff;
                // Skip UTF-16 char length (1 or 2 bytes)
                int u16Len = chunk[p++] & 0xFF;
                if ((u16Len & 0x80) != 0) p++;
                // Read UTF-8 byte length (1 or 2 bytes)
                int u8Len = chunk[p++] & 0xFF;
                if ((u8Len & 0x80) != 0) {
                    u8Len = ((u8Len & 0x7F) << 8) | (chunk[p++] & 0xFF);
                }
                result.add(new String(chunk, p, u8Len, StandardCharsets.UTF_8));
            } else {
                int p = strOff;
                int u16Len = cb.getShort(p) & 0xFFFF;
                p += 2;
                if ((u16Len & 0x8000) != 0) {
                    u16Len = ((u16Len & 0x7FFF) << 16) | (cb.getShort(p) & 0xFFFF);
                    p += 2;
                }
                result.add(new String(chunk, p, u16Len * 2, StandardCharsets.UTF_16LE));
            }
        }
        return result;
    }

    private static byte[] buildStringPoolUtf16(List<String> strings) {
        int count = strings.size();
        int[] offsets = new int[count];
        ByteArrayOutputStream strData = new ByteArrayOutputStream();

        for (int i = 0; i < count; i++) {
            offsets[i] = strData.size();
            String s = strings.get(i);
            int charLen = s.length();
            if (charLen > 0x7FFF) {
                int hi = ((charLen >> 16) & 0x7FFF) | 0x8000;
                int lo = charLen & 0xFFFF;
                writeShortLE(strData, hi);
                writeShortLE(strData, lo);
            } else {
                writeShortLE(strData, charLen);
            }
            byte[] utf16 = s.getBytes(StandardCharsets.UTF_16LE);
            strData.write(utf16, 0, utf16.length);
            strData.write(0);
            strData.write(0);
        }

        // Pad string data to 4-byte boundary
        while ((strData.size() & 3) != 0) {
            strData.write(0);
        }

        byte[] rawStrBytes = strData.toByteArray();
        int headerSize = 28;
        int stringsStart = headerSize + count * 4;
        int chunkSize = stringsStart + rawStrBytes.length;

        ByteBuffer out = ByteBuffer.allocate(chunkSize).order(ByteOrder.LITTLE_ENDIAN);
        out.putShort((short) RES_STRING_POOL_TYPE);
        out.putShort((short) headerSize);
        out.putInt(chunkSize);
        out.putInt(count);        // stringCount
        out.putInt(0);            // styleCount
        out.putInt(0);            // flags (UTF-16LE, unsorted)
        out.putInt(stringsStart); // stringsStart
        out.putInt(0);            // stylesStart
        for (int off : offsets) out.putInt(off);
        out.put(rawStrBytes);
        return out.array();
    }

    private static void writeShortLE(ByteArrayOutputStream out, int v) {
        out.write(v & 0xFF);
        out.write((v >> 8) & 0xFF);
    }
}
