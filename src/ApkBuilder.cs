using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace ApkForge
{
    /// <summary>
    /// Offline APK assembler for Windows (.NET 4.x C# 5).
    /// Embeds template-runtime.apk as a resource, patches binary AXML, generates all 5 Android mipmap icons,
    /// bundles www/ assets + runtime config, writes 4-byte aligned ZIP, and applies v1 + v2 RSA-2048 signatures.
    /// </summary>
    public static class ApkBuilder
    {
        private static readonly uint[] CrcTable = BuildCrcTable();

        public sealed class BuildResult
        {
            public string OutputPath;
            public string FileName;
            public long Size;
            public string Sha256;
            public long ElapsedMs;
            public List<string> Steps = new List<string>();
        }

        public static byte[] LoadEmbeddedTemplateApk()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream("template-runtime.apk"))
            {
                if (s != null) return ReadAllBytes(s);
            }
            // Fallback for dev runs next to build\template-runtime.apk
            string local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "template-runtime.apk");
            if (File.Exists(local)) return File.ReadAllBytes(local);
            string parent = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "build", "template-runtime.apk");
            if (File.Exists(parent)) return File.ReadAllBytes(parent);
            throw new FileNotFoundException("Embedded template-runtime.apk resource not found.");
        }

        public static BuildResult BuildProject(ProjectData proj, string projectDir, ApkCrypto.SigningIdentity identity, string outputDir, Action<string> log)
        {
            Stopwatch sw = Stopwatch.StartNew();
            BuildResult res = new BuildResult();
            Action<string> emit = delegate(string msg)
            {
                res.Steps.Add(msg);
                if (log != null) log(msg);
            };

            emit("1/6 Loading embedded Android runtime shell (API 24-34)...");
            byte[] templateBytes = LoadEmbeddedTemplateApk();

            List<KeyValuePair<string, byte[]>> entryList = new List<KeyValuePair<string, byte[]>>();
            Dictionary<string, int> entryMap = new Dictionary<string, int>(StringComparer.Ordinal);
            Action<string, byte[]> putEntry = delegate(string name, byte[] data)
            {
                int existing;
                if (entryMap.TryGetValue(name, out existing))
                {
                    entryList[existing] = new KeyValuePair<string, byte[]>(name, data);
                }
                else
                {
                    entryMap[name] = entryList.Count;
                    entryList.Add(new KeyValuePair<string, byte[]>(name, data));
                }
            };

            using (MemoryStream ms = new MemoryStream(templateBytes))
            using (ZipArchive za = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry ze in za.Entries)
                {
                    if (string.IsNullOrEmpty(ze.Name)) continue;
                    string name = ze.FullName.Replace('\\', '/');
                    if (name.StartsWith("META-INF/", StringComparison.Ordinal)) continue;
                    if (name.StartsWith("assets/www/", StringComparison.Ordinal)) continue;
                    if (name == "assets/apkforge_config.json") continue;
                    using (Stream es = ze.Open())
                    {
                        putEntry(name, ReadAllBytes(es));
                    }
                }
            }

            emit("2/6 Patching binary AndroidManifest.xml (AXML)...");
            int manIdx;
            if (!entryMap.TryGetValue("AndroidManifest.xml", out manIdx))
                throw new InvalidDataException("Template APK missing AndroidManifest.xml.");

            string pkgId = ProjectManager.SanitizePackageId(proj.packageId);
            string appName = string.IsNullOrWhiteSpace(proj.appName) ? "My App" : proj.appName.Trim();
            string verName = string.IsNullOrWhiteSpace(proj.versionName) ? "1.0" : proj.versionName.Trim();
            int verCode = Math.Max(1, proj.versionCode);
            int orient = proj.orientation == "portrait" ? 1 : (proj.orientation == "landscape" ? 0 : -1);

            HashSet<string> perms = new HashSet<string>(StringComparer.Ordinal);
            if (proj.permInternet) { perms.Add("android.permission.INTERNET"); perms.Add("android.permission.ACCESS_NETWORK_STATE"); }
            if (proj.permCamera) perms.Add("android.permission.CAMERA");
            if (proj.permAudio) perms.Add("android.permission.RECORD_AUDIO");
            if (proj.permLocation) { perms.Add("android.permission.ACCESS_FINE_LOCATION"); perms.Add("android.permission.ACCESS_COARSE_LOCATION"); }
            if (proj.permVibrate) perms.Add("android.permission.VIBRATE");

            byte[] patchedManifest = AxmlPatcher.PatchManifest(
                entryList[manIdx].Value,
                pkgId,
                appName,
                verName,
                verCode,
                orient,
                perms
            );
            putEntry("AndroidManifest.xml", patchedManifest);

            emit("3/6 Generating Android mipmap icons (mdpi..xxxhdpi)...");
            string iconPath = Path.Combine(projectDir, "icon.png");
            if (File.Exists(iconPath))
            {
                using (Bitmap src = new Bitmap(iconPath))
                {
                    int[] sizes = new int[] { 48, 72, 96, 144, 192 };
                    string[] paths = new string[]
                    {
                        "res/mipmap-mdpi/ic_launcher.png",
                        "res/mipmap-hdpi/ic_launcher.png",
                        "res/mipmap-xhdpi/ic_launcher.png",
                        "res/mipmap-xxhdpi/ic_launcher.png",
                        "res/mipmap-xxxhdpi/ic_launcher.png"
                    };
                    for (int i = 0; i < sizes.Length; i++)
                    {
                        string v4Path = paths[i].Replace("/ic_launcher.png", "-v4/ic_launcher.png");
                        putEntry(entryMap.ContainsKey(v4Path) ? v4Path : paths[i], ResizeSquarePng(src, sizes[i]));
                    }
                }
            }

            emit("4/6 Bundling runtime config and web project files (assets/www/)...");
            Dictionary<string, object> rtCfg = new Dictionary<string, object>
            {
                { "appName", appName },
                { "versionName", verName },
                { "versionCode", verCode },
                { "mode", string.IsNullOrEmpty(proj.mode) ? "local" : proj.mode },
                { "startUrl", proj.startUrl ?? "" },
                { "entryFile", string.IsNullOrEmpty(proj.entryFile) ? "index.html" : proj.entryFile },
                { "statusBarColor", string.IsNullOrEmpty(proj.statusBarColor) ? "#0B1110" : proj.statusBarColor },
                { "navBarColor", string.IsNullOrEmpty(proj.navBarColor) ? "#0B1110" : proj.navBarColor },
                { "fullscreen", proj.fullscreen },
                { "keepScreenOn", proj.keepScreenOn },
                { "zoomEnabled", proj.zoomEnabled },
                { "backButtonHistory", proj.backButtonHistory },
                { "splashEnabled", proj.splashEnabled },
                { "splashColor", string.IsNullOrEmpty(proj.splashColor) ? "#0B1110" : proj.splashColor },
                { "splashDurationMs", proj.splashDurationMs > 0 ? proj.splashDurationMs : 350 },
                { "customUserAgent", proj.customUserAgent ?? "" }
            };
            JavaScriptSerializer jss = new JavaScriptSerializer();
            putEntry("assets/apkforge_config.json", Encoding.UTF8.GetBytes(jss.Serialize(rtCfg)));

            string wwwDir = Path.Combine(projectDir, "www");
            int wwwCount = 0;
            if (Directory.Exists(wwwDir))
            {
                string[] files = Directory.GetFiles(wwwDir, "*", SearchOption.AllDirectories);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (string f in files)
                {
                    string rel = f.Substring(wwwDir.Length).TrimStart('\\', '/').Replace('\\', '/');
                    if (string.IsNullOrEmpty(rel) || rel.Contains("..")) continue;
                    putEntry("assets/www/" + rel, File.ReadAllBytes(f));
                    wwwCount++;
                }
            }
            emit("    Bundled " + wwwCount + " web file(s).");

            emit("5/6 Building v1 JAR signatures & 4-byte aligned APK archive...");
            Dictionary<string, byte[]> v1Meta = ApkCrypto.BuildV1MetaInf(entryList, identity);
            foreach (KeyValuePair<string, byte[]> kv in v1Meta)
            {
                putEntry(kv.Key, kv.Value);
            }
            byte[] alignedZip = WriteAlignedZip(entryList);

            emit("6/6 Applying APK Signature Scheme v2 (RSA-2048 SHA-256)...");
            byte[] signedApk = ApkCrypto.ApplyV2Signature(alignedZip, identity);

            Directory.CreateDirectory(outputDir);
            string slug = ProjectManager.Slugify(appName);
            string safeVer = verName.Replace(" ", "_").Replace("/", "_").Replace("\\", "_");
            string fileName = slug + "-v" + safeVer + "-c" + verCode + ".apk";
            string outPath = Path.Combine(outputDir, fileName);
            string partPath = outPath + ".part";
            File.WriteAllBytes(partPath, signedApk);
            if (File.Exists(outPath)) File.Delete(outPath);
            File.Move(partPath, outPath);

            string shaHex;
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(signedApk);
                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                shaHex = sb.ToString();
            }

            sw.Stop();
            res.OutputPath = outPath;
            res.FileName = fileName;
            res.Size = signedApk.Length;
            res.Sha256 = shaHex;
            res.ElapsedMs = sw.ElapsedMilliseconds;
            emit("DONE! " + fileName + " (" + signedApk.Length + " bytes) in " + sw.ElapsedMilliseconds + " ms.");
            return res;
        }

        private sealed class CdRecord
        {
            public byte[] NameBytes;
            public ushort Method;
            public uint Crc;
            public int CompSize;
            public int UncompSize;
            public int LocalOffset;
        }

        private static byte[] WriteAlignedZip(List<KeyValuePair<string, byte[]>> entries)
        {
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                List<CdRecord> records = new List<CdRecord>(entries.Count);
                ushort dosTime = 0;
                ushort dosDate = (ushort)(((2026 - 1980) << 9) | (1 << 5) | 1);

                for (int i = 0; i < entries.Count; i++)
                {
                    string name = entries[i].Key;
                    byte[] raw = entries[i].Value;
                    byte[] nameBytes = Encoding.UTF8.GetBytes(name);
                    uint crc = ComputeCrc32(raw);

                    bool mustStore = name == "resources.arsc"
                        || name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                        || name.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)
                        || name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase);

                    ushort method;
                    byte[] payload;
                    if (mustStore)
                    {
                        method = 0;
                        payload = raw;
                    }
                    else
                    {
                        byte[] deflated = DeflateRaw(raw);
                        if (deflated.Length < raw.Length)
                        {
                            method = 8;
                            payload = deflated;
                        }
                        else
                        {
                            method = 0;
                            payload = raw;
                        }
                    }

                    int localOff = (int)ms.Position;
                    ushort padLen = 0;
                    if (method == 0)
                    {
                        int dataStart = localOff + 30 + nameBytes.Length;
                        padLen = (ushort)((4 - (dataStart & 3)) & 3);
                    }

                    bw.Write((uint)0x04034B50);
                    bw.Write((ushort)20);
                    bw.Write((ushort)0x0800); // UTF-8
                    bw.Write(method);
                    bw.Write(dosTime);
                    bw.Write(dosDate);
                    bw.Write(crc);
                    bw.Write(payload.Length);
                    bw.Write(raw.Length);
                    bw.Write((ushort)nameBytes.Length);
                    bw.Write(padLen);
                    bw.Write(nameBytes);
                    for (int p = 0; p < padLen; p++) bw.Write((byte)0);
                    bw.Write(payload);

                    records.Add(new CdRecord
                    {
                        NameBytes = nameBytes,
                        Method = method,
                        Crc = crc,
                        CompSize = payload.Length,
                        UncompSize = raw.Length,
                        LocalOffset = localOff
                    });
                }

                int cdStart = (int)ms.Position;
                for (int i = 0; i < records.Count; i++)
                {
                    CdRecord r = records[i];
                    bw.Write((uint)0x02014B50);
                    bw.Write((ushort)20);
                    bw.Write((ushort)20);
                    bw.Write((ushort)0x0800);
                    bw.Write(r.Method);
                    bw.Write(dosTime);
                    bw.Write(dosDate);
                    bw.Write(r.Crc);
                    bw.Write(r.CompSize);
                    bw.Write(r.UncompSize);
                    bw.Write((ushort)r.NameBytes.Length);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write((uint)0);
                    bw.Write(r.LocalOffset);
                    bw.Write(r.NameBytes);
                }
                int cdSize = (int)ms.Position - cdStart;

                bw.Write((uint)0x06054B50);
                bw.Write((ushort)0);
                bw.Write((ushort)0);
                bw.Write((ushort)records.Count);
                bw.Write((ushort)records.Count);
                bw.Write(cdSize);
                bw.Write(cdStart);
                bw.Write((ushort)0);
                bw.Flush();
                return ms.ToArray();
            }
        }

        private static byte[] DeflateRaw(byte[] raw)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                using (DeflateStream ds = new DeflateStream(ms, CompressionLevel.Optimal, true))
                {
                    ds.Write(raw, 0, raw.Length);
                }
                return ms.ToArray();
            }
        }

        private static byte[] ResizeSquarePng(Bitmap src, int size)
        {
            int side = Math.Min(src.Width, src.Height);
            int sx = (src.Width - side) / 2;
            int sy = (src.Height - side) / 2;
            using (Bitmap dst = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(dst))
                {
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(src, new Rectangle(0, 0, size, size), new Rectangle(sx, sy, side, side), GraphicsUnit.Pixel);
                }
                using (MemoryStream ms = new MemoryStream())
                {
                    dst.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }

        private static uint[] BuildCrcTable()
        {
            uint[] t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++)
                {
                    c = ((c & 1) != 0) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                }
                t[i] = c;
            }
            return t;
        }

        private static uint ComputeCrc32(byte[] data)
        {
            uint c = 0xFFFFFFFFu;
            for (int i = 0; i < data.Length; i++)
            {
                c = CrcTable[(c ^ data[i]) & 0xFF] ^ (c >> 8);
            }
            return c ^ 0xFFFFFFFFu;
        }

        private static byte[] ReadAllBytes(Stream s)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[8192];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                return ms.ToArray();
            }
        }
    }
}
