using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Web.Script.Serialization;

namespace ApkForge
{
    public sealed class ProjectManager
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly JavaScriptSerializer Jss = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };

        public readonly string AppDataDir;
        public readonly string LocalDataDir;
        public readonly string ProjectsRoot;
        public readonly string SettingsPath;

        public ProjectManager(string overrideRoot)
        {
            if (!string.IsNullOrEmpty(overrideRoot))
            {
                AppDataDir = overrideRoot;
                LocalDataDir = overrideRoot;
            }
            else
            {
                AppDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ApkForge");
                LocalDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ApkForge");
            }
            ProjectsRoot = Path.Combine(LocalDataDir, "projects");
            SettingsPath = Path.Combine(AppDataDir, "settings.json");
            Directory.CreateDirectory(AppDataDir);
            Directory.CreateDirectory(ProjectsRoot);
        }

        public AppSettings LoadSettings()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    AppSettings s = Jss.Deserialize<AppSettings>(File.ReadAllText(SettingsPath, Utf8NoBom));
                    if (s != null)
                    {
                        if (string.IsNullOrEmpty(s.lang)) s.lang = Lang.DetectSystemLanguage();
                        if (string.IsNullOrEmpty(s.theme)) s.theme = "dark";
                        return s;
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        public void SaveSettings(AppSettings settings)
        {
            Directory.CreateDirectory(AppDataDir);
            WriteAtomicText(SettingsPath, Jss.Serialize(settings));
        }

        public List<ProjectData> ListProjects()
        {
            List<ProjectData> list = new List<ProjectData>();
            if (!Directory.Exists(ProjectsRoot)) return list;
            foreach (string dir in Directory.GetDirectories(ProjectsRoot))
            {
                string pj = Path.Combine(dir, "project.json");
                if (!File.Exists(pj)) continue;
                try
                {
                    ProjectData p = Jss.Deserialize<ProjectData>(File.ReadAllText(pj, Utf8NoBom));
                    if (p != null)
                    {
                        if (p.builds == null) p.builds = new List<BuildRecord>();
                        list.Add(p);
                    }
                }
                catch { }
            }
            list.Sort(delegate(ProjectData a, ProjectData b) { return b.updatedAt.CompareTo(a.updatedAt); });
            return list;
        }

        public string GetProjectDir(string id)
        {
            string safe = SanitizeId(id);
            return Path.Combine(ProjectsRoot, safe);
        }

        public string GetWwwDir(string id) { return Path.Combine(GetProjectDir(id), "www"); }
        public string GetBuildsDir(string id) { return Path.Combine(GetProjectDir(id), "builds"); }
        public string GetIconPath(string id) { return Path.Combine(GetProjectDir(id), "icon.png"); }

        public ProjectData CreateProject(string appName, string templateKey)
        {
            string id = "prj_" + Guid.NewGuid().ToString("N").Substring(0, 12);
            string dir = GetProjectDir(id);
            Directory.CreateDirectory(Path.Combine(dir, "www"));
            Directory.CreateDirectory(Path.Combine(dir, "builds"));

            string cleanName = string.IsNullOrWhiteSpace(appName) ? "My WebApp" : appName.Trim();
            string pkg = "com.apkforge." + Slugify(cleanName) + "_" + id.Substring(4, 4);

            ApkCrypto.SigningIdentity identity = ApkCrypto.GenerateIdentity(cleanName);
            SaveKeystore(dir, identity);

            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            ProjectData p = new ProjectData
            {
                id = id,
                appName = cleanName,
                packageId = pkg,
                versionName = "1.0",
                versionCode = 1,
                mode = templateKey == "url" ? "url" : "local",
                startUrl = templateKey == "url" ? "https://example.com" : "",
                certFingerprint = identity.Sha256Fingerprint,
                createdAt = now,
                updatedAt = now
            };

            SaveProject(p);
            File.WriteAllText(Path.Combine(dir, "www", "index.html"), StarterTemplates.GetHtml(templateKey, cleanName), Utf8NoBom);
            GenerateBadgeIcon(id, cleanName.Substring(0, 1).ToUpperInvariant(), "#10B981");
            return p;
        }

        public void SaveProject(ProjectData proj)
        {
            string dir = GetProjectDir(proj.id);
            Directory.CreateDirectory(dir);
            Directory.CreateDirectory(Path.Combine(dir, "www"));
            Directory.CreateDirectory(Path.Combine(dir, "builds"));
            proj.updatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            WriteAtomicText(Path.Combine(dir, "project.json"), Jss.Serialize(proj));
        }

        public void DeleteProject(string id)
        {
            string dir = GetProjectDir(id);
            if (!Directory.Exists(dir)) return;
            foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                try { File.SetAttributes(f, FileAttributes.Normal); } catch { }
            }
            Directory.Delete(dir, true);
        }

        public ProjectData DuplicateProject(ProjectData src)
        {
            string newId = "prj_" + Guid.NewGuid().ToString("N").Substring(0, 12);
            string srcDir = GetProjectDir(src.id);
            string dstDir = GetProjectDir(newId);
            CopyDirectory(srcDir, dstDir);
            string buildsDir = Path.Combine(dstDir, "builds");
            if (Directory.Exists(buildsDir)) Directory.Delete(buildsDir, true);
            Directory.CreateDirectory(buildsDir);

            ApkCrypto.SigningIdentity newKey = ApkCrypto.GenerateIdentity(src.appName);
            SaveKeystore(dstDir, newKey);

            ProjectData copy = Jss.Deserialize<ProjectData>(Jss.Serialize(src));
            copy.id = newId;
            copy.appName = (src.appName ?? "App") + " Copy";
            copy.packageId = SanitizePackageId((src.packageId ?? "com.apkforge.app") + "_copy");
            copy.certFingerprint = newKey.Sha256Fingerprint;
            copy.builds = new List<BuildRecord>();
            copy.createdAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            SaveProject(copy);
            return copy;
        }

        public ApkCrypto.SigningIdentity LoadOrCreateKeystore(ProjectData proj)
        {
            string dir = GetProjectDir(proj.id);
            string ksPath = Path.Combine(dir, "keystore.json");
            if (File.Exists(ksPath))
            {
                KeystoreData kd = Jss.Deserialize<KeystoreData>(File.ReadAllText(ksPath, Utf8NoBom));
                if (kd != null && !string.IsNullOrEmpty(kd.privateKeyPkcs8))
                    return ApkCrypto.FromKeystoreData(kd);
            }
            ApkCrypto.SigningIdentity id = ApkCrypto.GenerateIdentity(proj.appName);
            SaveKeystore(dir, id);
            proj.certFingerprint = id.Sha256Fingerprint;
            SaveProject(proj);
            return id;
        }

        private void SaveKeystore(string dir, ApkCrypto.SigningIdentity id)
        {
            WriteAtomicText(Path.Combine(dir, "keystore.json"), Jss.Serialize(id.ToKeystoreData()));
        }

        public List<string> ListWwwFiles(string id)
        {
            List<string> list = new List<string>();
            string www = GetWwwDir(id);
            if (!Directory.Exists(www)) return list;
            foreach (string f in Directory.GetFiles(www, "*", SearchOption.AllDirectories))
            {
                list.Add(f.Substring(www.Length).TrimStart('\\', '/').Replace('\\', '/'));
            }
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        public string ReadWwwFile(string id, string relPath)
        {
            string full = SafeWwwPath(id, relPath);
            if (!File.Exists(full)) return "";
            return File.ReadAllText(full, Utf8NoBom);
        }

        public void WriteWwwFile(string id, string relPath, string text)
        {
            string full = SafeWwwPath(id, relPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, text ?? "", Utf8NoBom);
        }

        public void DeleteWwwFile(string id, string relPath)
        {
            string full = SafeWwwPath(id, relPath);
            if (File.Exists(full)) File.Delete(full);
        }

        public int ImportFolderIntoWww(string id, string folderPath)
        {
            string www = GetWwwDir(id);
            Directory.CreateDirectory(www);
            int count = 0;
            foreach (string f in Directory.GetFiles(folderPath, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(folderPath.Length).TrimStart('\\', '/').Replace('\\', '/');
                if (string.IsNullOrEmpty(rel) || rel.Contains("..")) continue;
                string dst = SafeWwwPath(id, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(f, dst, true);
                count++;
            }
            return count;
        }

        public int ImportZipIntoWww(string id, string zipPath)
        {
            int count = 0;
            using (ZipArchive za = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry ze in za.Entries)
                {
                    if (string.IsNullOrEmpty(ze.Name)) continue;
                    string rel = ze.FullName.Replace('\\', '/').TrimStart('/');
                    if (rel.Contains("..")) continue;
                    string dst = SafeWwwPath(id, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    ze.ExtractToFile(dst, true);
                    count++;
                }
            }
            return count;
        }

        public void SetCustomIcon(string id, string imageFilePath)
        {
            using (Bitmap src = new Bitmap(imageFilePath))
            {
                int side = Math.Min(src.Width, src.Height);
                int sx = (src.Width - side) / 2;
                int sy = (src.Height - side) / 2;
                using (Bitmap dst = new Bitmap(512, 512, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(dst))
                    {
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(src, new Rectangle(0, 0, 512, 512), new Rectangle(sx, sy, side, side), GraphicsUnit.Pixel);
                    }
                    dst.Save(GetIconPath(id), ImageFormat.Png);
                }
            }
        }

        public void GenerateBadgeIcon(string id, string symbol, string hexColor)
        {
            Color c1 = ParseColor(hexColor, Color.FromArgb(16, 185, 129));
            Color c2 = Color.FromArgb(255, Math.Max(0, c1.R - 60), Math.Max(0, c1.G - 65), Math.Max(0, c1.B - 50));
            using (Bitmap bmp = new Bitmap(512, 512, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                using (GraphicsPath gp = RoundedRect(18, 18, 476, 476, 114))
                {
                    using (LinearGradientBrush lb = new LinearGradientBrush(new Point(0, 0), new Point(512, 512), c1, c2))
                    {
                        g.FillPath(lb, gp);
                    }
                    using (Pen rim = new Pen(Color.FromArgb(95, 255, 255, 255), 5f))
                    {
                        g.DrawPath(rim, gp);
                    }
                }

                string txt = string.IsNullOrWhiteSpace(symbol) ? "A" : symbol.Trim();
                if (txt.Length > 2) txt = txt.Substring(0, 2);
                using (Font f = new Font("Segoe UI", txt.Length == 1 ? 200f : 148f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(245, 248, 252)))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(txt, f, sb, new RectangleF(0, 8, 512, 512), sf);
                }

                Directory.CreateDirectory(GetProjectDir(id));
                bmp.Save(GetIconPath(id), ImageFormat.Png);
            }
        }

        public void ExportProjectZip(string id, string outZipPath)
        {
            string dir = GetProjectDir(id);
            if (File.Exists(outZipPath)) File.Delete(outZipPath);
            using (ZipArchive za = ZipFile.Open(outZipPath, ZipArchiveMode.Create))
            {
                foreach (string top in new string[] { "project.json", "keystore.json", "icon.png" })
                {
                    string f = Path.Combine(dir, top);
                    if (File.Exists(f)) za.CreateEntryFromFile(f, top, CompressionLevel.Optimal);
                }
                string www = Path.Combine(dir, "www");
                if (Directory.Exists(www))
                {
                    foreach (string f in Directory.GetFiles(www, "*", SearchOption.AllDirectories))
                    {
                        string rel = f.Substring(www.Length).TrimStart('\\', '/').Replace('\\', '/');
                        za.CreateEntryFromFile(f, "www/" + rel, CompressionLevel.Optimal);
                    }
                }
            }
        }

        public ProjectData ImportProjectZip(string zipPath)
        {
            string newId = "prj_" + Guid.NewGuid().ToString("N").Substring(0, 12);
            string dir = GetProjectDir(newId);
            Directory.CreateDirectory(Path.Combine(dir, "www"));
            Directory.CreateDirectory(Path.Combine(dir, "builds"));

            using (ZipArchive za = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry ze in za.Entries)
                {
                    if (string.IsNullOrEmpty(ze.Name)) continue;
                    string rel = ze.FullName.Replace('\\', '/').TrimStart('/');
                    if (rel.Contains("..")) continue;
                    if (rel == "project.json" || rel == "keystore.json" || rel == "icon.png" || rel.StartsWith("www/", StringComparison.Ordinal))
                    {
                        string dst = Path.Combine(dir, rel.Replace('/', '\\'));
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        ze.ExtractToFile(dst, true);
                    }
                }
            }

            string pj = Path.Combine(dir, "project.json");
            ProjectData proj = File.Exists(pj)
                ? Jss.Deserialize<ProjectData>(File.ReadAllText(pj, Utf8NoBom))
                : new ProjectData { appName = Path.GetFileNameWithoutExtension(zipPath) };
            if (proj == null) proj = new ProjectData();
            proj.id = newId;
            if (string.IsNullOrWhiteSpace(proj.appName)) proj.appName = "Imported App";
            if (string.IsNullOrWhiteSpace(proj.packageId)) proj.packageId = "com.apkforge." + Slugify(proj.appName);
            if (proj.builds == null) proj.builds = new List<BuildRecord>();
            else proj.builds.Clear();
            ApkCrypto.SigningIdentity key = LoadOrCreateKeystore(proj);
            proj.certFingerprint = key.Sha256Fingerprint;
            SaveProject(proj);
            return proj;
        }

        public BuildRecord BuildAndRecord(ProjectData proj, string customOutputDir, Action<string> log)
        {
            ApkCrypto.SigningIdentity identity = LoadOrCreateKeystore(proj);
            string projDir = GetProjectDir(proj.id);
            string outDir = string.IsNullOrWhiteSpace(customOutputDir) ? GetBuildsDir(proj.id) : customOutputDir;
            ApkBuilder.BuildResult r = ApkBuilder.BuildProject(proj, projDir, identity, outDir, log);

            BuildRecord rec = new BuildRecord
            {
                fileName = r.FileName,
                fullPath = r.OutputPath,
                versionName = proj.versionName,
                versionCode = proj.versionCode,
                packageId = SanitizePackageId(proj.packageId),
                size = r.Size,
                sha256 = r.Sha256,
                elapsedMs = r.ElapsedMs,
                builtAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            };
            if (proj.builds == null) proj.builds = new List<BuildRecord>();
            proj.builds.Insert(0, rec);
            if (proj.builds.Count > 50) proj.builds.RemoveRange(50, proj.builds.Count - 50);
            SaveProject(proj);
            return rec;
        }

        public static void BumpVersion(ProjectData proj, bool major)
        {
            int maj = 1, min = 0;
            if (!string.IsNullOrWhiteSpace(proj.versionName))
            {
                string[] parts = proj.versionName.Trim().Split('.');
                int.TryParse(parts[0], out maj);
                if (parts.Length > 1) int.TryParse(parts[1], out min);
            }
            if (major) { maj++; min = 0; }
            else { if (min >= 9) { maj++; min = 0; } else { min++; } }
            proj.versionName = maj + "." + min;
            proj.versionCode = Math.Max(1, proj.versionCode) + 1;
        }

        public static string SanitizePackageId(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            StringBuilder clean = new StringBuilder();
            foreach (char c in s)
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '_') clean.Append(c);
            }
            string str = clean.ToString();
            if (!str.Contains(".")) str = "com.apkforge." + (str.Length == 0 ? "app" : str);
            string[] segs = str.Split('.');
            List<string> valid = new List<string>();
            foreach (string seg in segs)
            {
                if (string.IsNullOrEmpty(seg)) continue;
                string item = seg;
                if (char.IsDigit(item[0]) || item[0] == '_') item = "a" + item;
                valid.Add(item);
            }
            if (valid.Count < 2) return "com.apkforge.app";
            return string.Join(".", valid.ToArray());
        }

        public static string Slugify(string name)
        {
            StringBuilder sb = new StringBuilder();
            string s = (name ?? "app").ToLowerInvariant();
            foreach (char c in s)
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_');
            }
            string res = sb.ToString().Trim('_');
            if (res.Length == 0) return "app";
            if (char.IsDigit(res[0])) res = "a" + res;
            return res.Length > 24 ? res.Substring(0, 24) : res;
        }

        private string SafeWwwPath(string id, string rel)
        {
            string www = Path.GetFullPath(GetWwwDir(id));
            string clean = (rel ?? "index.html").Replace('/', '\\').TrimStart('\\');
            string full = Path.GetFullPath(Path.Combine(www, clean));
            if (!full.StartsWith(www + "\\", StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("Invalid project file path.");
            return full;
        }

        private static string SanitizeId(string id)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in (id ?? "default"))
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-') sb.Append(c);
            }
            return sb.Length > 0 ? sb.ToString() : "default";
        }

        private static void WriteAtomicText(string path, string content)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, content, Utf8NoBom);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        private static void CopyDirectory(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(src))
                CopyDirectory(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        private static Color ParseColor(string hex, Color fallback)
        {
            try { return ColorTranslator.FromHtml(hex); } catch { return fallback; }
        }

        private static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            float d = r * 2f;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
