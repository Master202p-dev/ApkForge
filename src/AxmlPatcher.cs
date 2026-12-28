using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ApkForge
{
    /// <summary>
    /// Binary AndroidManifest.xml (AXML) patcher in pure C# 5 (.NET 4.x).
    /// Modifies package, versionCode, versionName, label (UTF-16 Unicode), screenOrientation,
    /// and dynamically keeps/strips &lt;uses-permission&gt; tags.
    /// </summary>
    public static class AxmlPatcher
    {
        private const int RES_XML_TYPE = 0x0003;
        private const int RES_STRING_POOL_TYPE = 0x0001;
        private const int RES_XML_START_ELEMENT_TYPE = 0x0102;
        private const int RES_XML_END_ELEMENT_TYPE = 0x0103;
        private const int UTF8_FLAG = 1 << 8;
        private const byte TYPE_STRING = 0x03;
        private const byte TYPE_INT_DEC = 0x10;

        public static byte[] PatchManifest(
            byte[] axmlBytes,
            string packageId,
            string appName,
            string versionName,
            int versionCode,
            int screenOrientation,
            HashSet<string> enabledPermissions)
        {
            int rootType = ReadU16(axmlBytes, 0);
            int rootHeaderSize = ReadU16(axmlBytes, 2);
            int rootSize = ReadI32(axmlBytes, 4);
            if (rootType != RES_XML_TYPE || rootSize > axmlBytes.Length)
                throw new InvalidDataException("Invalid AXML header.");

            List<byte[]> chunks = new List<byte[]>();
            List<int> chunkTypes = new List<int>();
            int pos = rootHeaderSize;
            while (pos + 8 <= rootSize)
            {
                int cType = ReadU16(axmlBytes, pos);
                int cSize = ReadI32(axmlBytes, pos + 4);
                if (cSize < 8 || pos + cSize > rootSize)
                    throw new InvalidDataException("Corrupt AXML chunk at " + pos);
                byte[] chunk = new byte[cSize];
                Buffer.BlockCopy(axmlBytes, pos, chunk, 0, cSize);
                chunks.Add(chunk);
                chunkTypes.Add(cType);
                pos += cSize;
            }

            if (chunks.Count == 0 || chunkTypes[0] != RES_STRING_POOL_TYPE)
                throw new InvalidDataException("AXML missing StringPool.");

            List<string> strings = ParseStringPool(chunks[0]);

            // Appending new strings at end preserves every RES_XML_RESOURCE_MAP index!
            int pkgIdx = AppendString(strings, packageId);
            int verNameIdx = AppendString(strings, versionName);
            int appNameIdx = AppendString(strings, appName);

            List<byte[]> outChunks = new List<byte[]>();
            outChunks.Add(null);

            bool skipNextEnd = false;
            for (int i = 1; i < chunks.Count; i++)
            {
                int cType = chunkTypes[i];
                byte[] chunk = chunks[i];

                if (cType == RES_XML_END_ELEMENT_TYPE && skipNextEnd)
                {
                    skipNextEnd = false;
                    continue;
                }

                if (cType == RES_XML_START_ELEMENT_TYPE)
                {
                    int headerSize = ReadU16(chunk, 2);
                    int nameIdx = ReadI32(chunk, headerSize + 4);
                    string tagName = GetStr(strings, nameIdx);

                    int attrStart = ReadU16(chunk, headerSize + 8);
                    int attrSize = ReadU16(chunk, headerSize + 10);
                    int attrCount = ReadU16(chunk, headerSize + 12);
                    int attrsBase = headerSize + attrStart;

                    if (tagName == "uses-permission" && enabledPermissions != null)
                    {
                        string permName = null;
                        for (int a = 0; a < attrCount; a++)
                        {
                            int aOff = attrsBase + a * attrSize;
                            string aName = GetStr(strings, ReadI32(chunk, aOff + 4));
                            if (aName == "name")
                            {
                                int vIdx = ReadI32(chunk, aOff + 8);
                                if (vIdx < 0) vIdx = ReadI32(chunk, aOff + 16);
                                permName = GetStr(strings, vIdx);
                            }
                        }
                        if (permName != null && !enabledPermissions.Contains(permName))
                        {
                            skipNextEnd = true;
                            continue;
                        }
                    }
                    else
                    {
                        for (int a = 0; a < attrCount; a++)
                        {
                            int aOff = attrsBase + a * attrSize;
                            string aName = GetStr(strings, ReadI32(chunk, aOff + 4));

                            if (tagName == "manifest")
                            {
                                if (aName == "package") WriteStringAttr(chunk, aOff, pkgIdx);
                                else if (aName == "versionCode") WriteIntAttr(chunk, aOff, versionCode);
                                else if (aName == "versionName") WriteStringAttr(chunk, aOff, verNameIdx);
                            }
                            else if (tagName == "application")
                            {
                                if (aName == "label") WriteStringAttr(chunk, aOff, appNameIdx);
                            }
                            else if (tagName == "activity")
                            {
                                if (aName == "label") WriteStringAttr(chunk, aOff, appNameIdx);
                                else if (aName == "screenOrientation") WriteIntAttr(chunk, aOff, screenOrientation);
                            }
                        }
                    }
                }
                outChunks.Add(chunk);
            }

            outChunks[0] = BuildStringPoolUtf16(strings);

            int totalSize = rootHeaderSize;
            for (int i = 0; i < outChunks.Count; i++) totalSize += outChunks[i].Length;

            byte[] output = new byte[totalSize];
            WriteU16(output, 0, RES_XML_TYPE);
            WriteU16(output, 2, rootHeaderSize);
            WriteI32(output, 4, totalSize);
            int writePos = rootHeaderSize;
            for (int i = 0; i < outChunks.Count; i++)
            {
                Buffer.BlockCopy(outChunks[i], 0, output, writePos, outChunks[i].Length);
                writePos += outChunks[i].Length;
            }
            return output;
        }

        private static int AppendString(List<string> list, string val)
        {
            list.Add(val ?? "");
            return list.Count - 1;
        }

        private static string GetStr(List<string> list, int idx)
        {
            if (idx < 0 || idx >= list.Count) return "";
            return list[idx];
        }

        private static void WriteStringAttr(byte[] buf, int off, int strIdx)
        {
            WriteI32(buf, off + 8, strIdx);
            WriteU16(buf, off + 12, 8);
            buf[off + 14] = 0;
            buf[off + 15] = TYPE_STRING;
            WriteI32(buf, off + 16, strIdx);
        }

        private static void WriteIntAttr(byte[] buf, int off, int val)
        {
            WriteI32(buf, off + 8, -1);
            WriteU16(buf, off + 12, 8);
            buf[off + 14] = 0;
            buf[off + 15] = TYPE_INT_DEC;
            WriteI32(buf, off + 16, val);
        }

        private static List<string> ParseStringPool(byte[] chunk)
        {
            int headerSize = ReadU16(chunk, 2);
            int stringCount = ReadI32(chunk, 8);
            int flags = ReadI32(chunk, 16);
            int stringsStart = ReadI32(chunk, 20);
            bool isUtf8 = (flags & UTF8_FLAG) != 0;

            List<string> list = new List<string>(stringCount);
            for (int i = 0; i < stringCount; i++)
            {
                int strOff = stringsStart + ReadI32(chunk, headerSize + i * 4);
                if (isUtf8)
                {
                    int p = strOff;
                    int u16Len = chunk[p++];
                    if ((u16Len & 0x80) != 0) p++;
                    int u8Len = chunk[p++];
                    if ((u8Len & 0x80) != 0)
                        u8Len = ((u8Len & 0x7F) << 8) | chunk[p++];
                    list.Add(Encoding.UTF8.GetString(chunk, p, u8Len));
                }
                else
                {
                    int p = strOff;
                    int u16Len = ReadU16(chunk, p);
                    p += 2;
                    if ((u16Len & 0x8000) != 0)
                    {
                        u16Len = ((u16Len & 0x7FFF) << 16) | ReadU16(chunk, p);
                        p += 2;
                    }
                    list.Add(Encoding.Unicode.GetString(chunk, p, u16Len * 2));
                }
            }
            return list;
        }

        private static byte[] BuildStringPoolUtf16(List<string> strings)
        {
            int count = strings.Count;
            int[] offsets = new int[count];
            using (MemoryStream strData = new MemoryStream())
            {
                for (int i = 0; i < count; i++)
                {
                    offsets[i] = (int)strData.Position;
                    string s = strings[i] ?? "";
                    int charLen = s.Length;
                    if (charLen > 0x7FFF)
                    {
                        int hi = ((charLen >> 16) & 0x7FFF) | 0x8000;
                        int lo = charLen & 0xFFFF;
                        strData.WriteByte((byte)(hi & 0xFF));
                        strData.WriteByte((byte)((hi >> 8) & 0xFF));
                        strData.WriteByte((byte)(lo & 0xFF));
                        strData.WriteByte((byte)((lo >> 8) & 0xFF));
                    }
                    else
                    {
                        strData.WriteByte((byte)(charLen & 0xFF));
                        strData.WriteByte((byte)((charLen >> 8) & 0xFF));
                    }
                    byte[] utf16 = Encoding.Unicode.GetBytes(s);
                    strData.Write(utf16, 0, utf16.Length);
                    strData.WriteByte(0);
                    strData.WriteByte(0);
                }

                while ((strData.Position & 3) != 0) strData.WriteByte(0);

                byte[] rawStr = strData.ToArray();
                int headerSize = 28;
                int stringsStart = headerSize + count * 4;
                int chunkSize = stringsStart + rawStr.Length;

                byte[] outChunk = new byte[chunkSize];
                WriteU16(outChunk, 0, RES_STRING_POOL_TYPE);
                WriteU16(outChunk, 2, headerSize);
                WriteI32(outChunk, 4, chunkSize);
                WriteI32(outChunk, 8, count);
                WriteI32(outChunk, 12, 0);
                WriteI32(outChunk, 16, 0);
                WriteI32(outChunk, 20, stringsStart);
                WriteI32(outChunk, 24, 0);
                for (int i = 0; i < count; i++) WriteI32(outChunk, headerSize + i * 4, offsets[i]);
                Buffer.BlockCopy(rawStr, 0, outChunk, stringsStart, rawStr.Length);
                return outChunk;
            }
        }

        private static int ReadU16(byte[] b, int o) { return b[o] | (b[o + 1] << 8); }
        private static int ReadI32(byte[] b, int o) { return b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24); }
        private static void WriteU16(byte[] b, int o, int v) { b[o] = (byte)(v & 0xFF); b[o + 1] = (byte)((v >> 8) & 0xFF); }
        private static void WriteI32(byte[] b, int o, int v)
        {
            b[o] = (byte)(v & 0xFF);
            b[o + 1] = (byte)((v >> 8) & 0xFF);
            b[o + 2] = (byte)((v >> 16) & 0xFF);
            b[o + 3] = (byte)((v >> 24) & 0xFF);
        }
    }
}
