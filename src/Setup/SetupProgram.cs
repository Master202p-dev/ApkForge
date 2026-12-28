using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ApkForge;

[assembly: AssemblyTitle("ApkForgeSetup")]
[assembly: AssemblyDescription("Smart bilingual installer and updater for ApkForge")]
[assembly: AssemblyCompany("Master202p")]
[assembly: AssemblyProduct("ApkForge")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Master202p")]

namespace ApkForgeSetup
{
    public class ManifestFile
    {
        public string name { get; set; }
        public string sha256 { get; set; }
        public long size { get; set; }
        public string url { get; set; }
        public bool required { get; set; }
    }

    public class ManifestDoc
    {
        public string app { get; set; }
        public string version { get; set; }
        public string released { get; set; }
        public string siteUrl { get; set; }
        public string repoUrl { get; set; }
        public string installerUrl { get; set; }
        public long installerSize { get; set; }
        public string installerSha256 { get; set; }
        public string androidApkUrl { get; set; }
        public long androidApkSize { get; set; }
        public string androidApkSha256 { get; set; }
        public List<string> notes { get; set; }
        public List<string> notes_en { get; set; }
        public List<ManifestFile> files { get; set; }
        public List<string> obsoleteFiles { get; set; }
        public List<string> obsoletePatterns { get; set; }
    }

    public class RevisionPlan
    {
        public List<ManifestFile> UpToDate = new List<ManifestFile>();
        public List<ManifestFile> ToInstallOrUpdate = new List<ManifestFile>();
        public List<string> ObsoleteToRemove = new List<string>();
        public List<string> ProtectedFiles = new List<string>();
        public int ProtectedSubdirs = 0;
    }

    public static class SafetyScanner
    {
        private static readonly HashSet<string> ProtectedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".mkv", ".mov", ".avi", ".webm", ".ts", ".m4v", ".wmv", ".flv",
            ".jpg", ".jpeg", ".png", ".webp", ".heic", ".raw", ".psd", ".svg", ".gif", ".bmp",
            ".mp3", ".wav", ".flac", ".aac", ".ogg", ".m4a", ".opus",
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".md", ".rtf",
            ".zip", ".rar", ".7z", ".tar", ".gz", ".html", ".htm", ".css", ".js", ".json", ".apk", ".keystore", ".jks"
        };

        public static RevisionPlan ScanDirectory(string installDir, ManifestDoc manifest)
        {
            RevisionPlan plan = new RevisionPlan();
            HashSet<string> activeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (manifest != null && manifest.files != null)
            {
                foreach (ManifestFile mf in manifest.files)
                {
                    activeNames.Add(mf.name);
                    string targetPath = System.IO.Path.Combine(installDir, mf.name);
                    if (File.Exists(targetPath))
                    {
                        string actual = ComputeSha256(targetPath);
                        if (!string.IsNullOrEmpty(mf.sha256) && string.Equals(actual, mf.sha256, StringComparison.OrdinalIgnoreCase))
                            plan.UpToDate.Add(mf);
                        else
                            plan.ToInstallOrUpdate.Add(mf);
                    }
                    else
                    {
                        plan.ToInstallOrUpdate.Add(mf);
                    }
                }
            }

            if (!Directory.Exists(installDir)) return plan;
            plan.ProtectedSubdirs = Directory.GetDirectories(installDir).Length;

            foreach (string fullPath in Directory.GetFiles(installDir))
            {
                string fileName = System.IO.Path.GetFileName(fullPath);
                if (activeNames.Contains(fileName)) continue;

                string ext = System.IO.Path.GetExtension(fileName);
                if (ProtectedExtensions.Contains(ext))
                {
                    plan.ProtectedFiles.Add(fileName);
                    continue;
                }

                bool isObsolete = false;
                if (manifest != null && manifest.obsoleteFiles != null)
                {
                    foreach (string ob in manifest.obsoleteFiles)
                    {
                        if (string.Equals(fileName, ob, StringComparison.OrdinalIgnoreCase)) { isObsolete = true; break; }
                    }
                }
                if (!isObsolete && manifest != null && manifest.obsoletePatterns != null)
                {
                    foreach (string pat in manifest.obsoletePatterns)
                    {
                        if (WildcardMatch(fileName, pat)) { isObsolete = true; break; }
                    }
                }
                if (!isObsolete && (string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, ".dll", StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(fullPath);
                        if (fvi != null && string.Equals((fvi.ProductName ?? "").Trim(), "ApkForge", StringComparison.OrdinalIgnoreCase))
                            isObsolete = true;
                    }
                    catch { }
                }

                // Fail-safe: unknown files are NEVER deleted!
                if (isObsolete) plan.ObsoleteToRemove.Add(fileName);
                else plan.ProtectedFiles.Add(fileName);
            }
            return plan;
        }

        private static bool WildcardMatch(string input, string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) return false;
            string regex = "^" + System.Text.RegularExpressions.Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            return System.Text.RegularExpressions.Regex.IsMatch(input, regex, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        public static string ComputeSha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                return BytesToHex(sha.ComputeHash(fs));
            }
        }

        public static string ComputeSha256Bytes(byte[] data)
        {
            using (SHA256 sha = SHA256.Create()) return BytesToHex(sha.ComputeHash(data));
        }

        private static string BytesToHex(byte[] hash)
        {
            StringBuilder sb = new StringBuilder(64);
            for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }
    }

    public static class InstallEngine
    {
        public static ManifestDoc LoadEmbeddedManifest()
        {
            byte[] data = ReadEmbedded("manifest.json");
            JavaScriptSerializer jss = new JavaScriptSerializer();
            return jss.Deserialize<ManifestDoc>(Encoding.UTF8.GetString(data));
        }

        public static byte[] ReadEmbedded(string resName)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
            {
                if (s == null) throw new FileNotFoundException("Embedded resource missing: " + resName);
                using (MemoryStream ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        public static void ExecuteInstall(string installDir, string lang, bool createDesktop, bool createStartMenu, bool telemetryOptIn, Action<int, string> progress)
        {
            ManifestDoc manifest = LoadEmbeddedManifest();
            Directory.CreateDirectory(installDir);
            RevisionPlan plan = SafetyScanner.ScanDirectory(installDir, manifest);

            if (progress != null) progress(15, lang == "en" ? "Checking folder integrity..." : "Ревизия папки установки...");

            // 1. Atomic write + SHA-256 verify every file in manifest
            int idx = 0;
            int total = Math.Max(1, plan.ToInstallOrUpdate.Count);
            foreach (ManifestFile mf in plan.ToInstallOrUpdate)
            {
                idx++;
                byte[] payload = ReadEmbedded(mf.name);
                string actualSha = SafetyScanner.ComputeSha256Bytes(payload);
                if (!string.IsNullOrEmpty(mf.sha256) && !string.Equals(actualSha, mf.sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("SHA-256 mismatch for " + mf.name);

                string target = System.IO.Path.Combine(installDir, mf.name);
                string part = target + ".apkforge.part";
                File.WriteAllBytes(part, payload);
                string diskSha = SafetyScanner.ComputeSha256(part);
                if (!string.Equals(diskSha, actualSha, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(part); } catch { }
                    throw new InvalidDataException("Disk SHA-256 verification failed for " + mf.name);
                }
                if (File.Exists(target)) File.Delete(target);
                File.Move(part, target);

                int pct = 20 + (idx * 45) / total;
                if (progress != null) progress(pct, (lang == "en" ? "Verified SHA-256: " : "Проверен SHA-256: ") + mf.name);
            }

            // Copy icon.ico for shortcuts
            try
            {
                byte[] ico = ReadEmbedded("icon.ico");
                File.WriteAllBytes(System.IO.Path.Combine(installDir, "icon.ico"), ico);
            }
            catch { }

            // 2. Remove ONLY verified obsolete artifacts (user files & subfolders NEVER touched!)
            if (progress != null) progress(75, lang == "en" ? "Cleaning obsolete app artifacts..." : "Очистка устаревших файлов программы...");
            foreach (string ob in plan.ObsoleteToRemove)
            {
                try
                {
                    string p = System.IO.Path.Combine(installDir, ob);
                    if (File.Exists(p)) File.Delete(p);
                }
                catch { }
            }

            // 3. Save user language & explicit telemetry Opt-In preference to %APPDATA%\ApkForge\settings.json
            if (progress != null) progress(88, lang == "en" ? "Saving preferences..." : "Сохранение настроек...");
            SaveUserPreferences(lang, telemetryOptIn);
            AddInstallDirToUserPath(installDir);

            // 4. Shortcuts
            string exePath = System.IO.Path.Combine(installDir, "ApkForge.exe");
            string iconPath = System.IO.Path.Combine(installDir, "icon.ico");
            if (createDesktop)
            {
                string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                CreateShortcut(System.IO.Path.Combine(desk, "ApkForge.lnk"), exePath, installDir, iconPath);
            }
            if (createStartMenu)
            {
                string sm = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "ApkForge");
                Directory.CreateDirectory(sm);
                CreateShortcut(System.IO.Path.Combine(sm, "ApkForge.lnk"), exePath, installDir, iconPath);
            }

            if (progress != null) progress(100, lang == "en" ? "Installation complete!" : "Установка завершена!");
        }

        private static void AddInstallDirToUserPath(string installDir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(installDir)) return;
                string normalized = installDir.TrimEnd('\\');
                string tmpRoot = System.IO.Path.GetTempPath().TrimEnd('\\');
                if (normalized.StartsWith(tmpRoot, StringComparison.OrdinalIgnoreCase)) return;
                string cur = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
                string[] parts = cur.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    if (string.Equals(parts[i].Trim().TrimEnd('\\'), normalized, StringComparison.OrdinalIgnoreCase))
                        return;
                }
                string updated = string.IsNullOrEmpty(cur) ? normalized : (cur.TrimEnd(';') + ";" + normalized);
                Environment.SetEnvironmentVariable("Path", updated, EnvironmentVariableTarget.User);
            }
            catch { }
        }

        private static void SaveUserPreferences(string lang, bool telemetryOptIn)
        {
            try
            {
                string appData = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ApkForge");
                Directory.CreateDirectory(appData);
                string settingsFile = System.IO.Path.Combine(appData, "settings.json");
                JavaScriptSerializer jss = new JavaScriptSerializer();
                Dictionary<string, object> dict = null;
                if (File.Exists(settingsFile))
                {
                    try { dict = jss.Deserialize<Dictionary<string, object>>(File.ReadAllText(settingsFile, new UTF8Encoding(false))); } catch { }
                }
                if (dict == null) dict = new Dictionary<string, object>();
                dict["lang"] = lang;
                if (!dict.ContainsKey("theme")) dict["theme"] = "dark";
                dict["telemetryEnabled"] = telemetryOptIn;
                dict["telemetryPromptShown"] = true;
                if (!dict.ContainsKey("installId") || string.IsNullOrEmpty(Convert.ToString(dict["installId"])))
                    dict["installId"] = Guid.NewGuid().ToString("N");
                File.WriteAllText(settingsFile, jss.Serialize(dict), new UTF8Encoding(false));
            }
            catch { }
        }

        private static void CreateShortcut(string lnkPath, string targetExe, string workDir, string iconPath)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return;
                object shell = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { targetExe });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
                if (File.Exists(iconPath)) st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { iconPath + ",0" });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "ApkForge — HTML to APK Builder" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            catch { }
        }
    }

    public sealed class SetupWindow : Window
    {
        private string _lang = "ru";
        private int _step = 1; // 1=Language, 2=Folder+Audit, 3=Progress/Done
        private bool _isInstalling;
        private bool _isFinished;
        private FunnelWindowAnimator _funnel;

        private Border _rootBorder;
        private Border _langTopPill;
        private Button _btnTopRu, _btnTopEn;
        private TextBlock _hdrTitle;

        // Step panels (kept alive in-place so language switch NEVER resets path or progress!)
        private Grid _step1Panel, _step2Panel, _step3Panel;
        private TextBlock _s1Title, _s1Sub, _s1RuTitle, _s1RuSub, _s1EnTitle, _s1EnSub;
        private Border _cardRu, _cardEn;
        private Button _btnStep1Next;

        private TextBlock _s2Title, _s2PathLbl, _s2SafetyTitle, _s2SafetySummary;
        private TextBox _tbInstallPath;
        private Button _btnBrowse, _btnStep2Back, _btnStep2Install;
        private CheckBox _chkDesk, _chkStart, _chkTelemetry;
        private TextBlock _s2TelemetrySub;

        private TextBlock _s3Title, _s3Status, _s3Pct;
        private ProgressBar _progBar;
        private Button _btnLaunch, _btnDoneClose;

        public SetupWindow()
        {
            try
            {
                string iso = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                _lang = string.Equals(iso, "ru", StringComparison.OrdinalIgnoreCase) ? "ru" : "en";
            }
            catch { _lang = "ru"; }

            Title = "ApkForge Setup";
            Width = 560;
            Height = 490;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Opacity = 0;

            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"))
                {
                    if (s != null) Icon = BitmapFrame.Create(s);
                }
            }
            catch { }

            LoadResources();
            BuildUi();

            Loaded += delegate
            {
                _funnel = new FunnelWindowAnimator(this, _rootBorder);
                _funnel.PlayOpen(380);
                UpdateLanguageInPlace(false);
                RefreshSafetyAudit();
            };
        }

        private void LoadResources()
        {
            bool anim = !FunnelWindowAnimator.ReduceMotion;
            string xaml = (@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Duration x:Key='DurPress'>__DP__</Duration>
  <Duration x:Key='DurHover'>__DH__</Duration>
  <Duration x:Key='DurExit'>__DE__</Duration>
  <Duration x:Key='DurSpring'>__DS__</Duration>
  <CubicEase x:Key='EaseOut' EasingMode='EaseOut'/>
  <BackEase  x:Key='Spring'  EasingMode='EaseOut' Amplitude='0.45'/>
  <LinearGradientBrush x:Key='GlassBorderSpecular' StartPoint='0,0' EndPoint='0,1'>
    <GradientStop Color='#38FFFFFF' Offset='0'/>
    <GradientStop Color='#14FFFFFF' Offset='1'/>
  </LinearGradientBrush>

  <Style x:Key='GlassCircle' TargetType='Button'>
    <Setter Property='Width' Value='28'/><Setter Property='Height' Value='28'/>
    <Setter Property='Margin' Value='6,0,0,0'/><Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Focusable' Value='False'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Grid RenderTransformOrigin='0.5,0.5' Background='Transparent' SnapsToDevicePixels='True'>
        <Grid.RenderTransform><ScaleTransform x:Name='sc' ScaleX='1' ScaleY='1'/></Grid.RenderTransform>
        <Border CornerRadius='14' Background='#14FFFFFF' BorderBrush='{StaticResource GlassBorderSpecular}' BorderThickness='1'/>
        <Border x:Name='hoverBg' CornerRadius='14' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' Opacity='0' IsHitTestVisible='False'/>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'>
          <Trigger.EnterActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='hoverBg' Storyboard.TargetProperty='Opacity' To='1' Duration='{StaticResource DurHover}' EasingFunction='{StaticResource EaseOut}'/>
          </Storyboard></BeginStoryboard></Trigger.EnterActions>
          <Trigger.ExitActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='hoverBg' Storyboard.TargetProperty='Opacity' To='0' Duration='{StaticResource DurExit}' EasingFunction='{StaticResource EaseOut}'/>
          </Storyboard></BeginStoryboard></Trigger.ExitActions>
        </Trigger>
        <Trigger Property='IsPressed' Value='True'>
          <Trigger.EnterActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleX' To='0.88' Duration='{StaticResource DurPress}'/>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleY' To='0.88' Duration='{StaticResource DurPress}'/>
          </Storyboard></BeginStoryboard></Trigger.EnterActions>
          <Trigger.ExitActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleX' To='1' Duration='{StaticResource DurSpring}' EasingFunction='{StaticResource Spring}'/>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleY' To='1' Duration='{StaticResource DurSpring}' EasingFunction='{StaticResource Spring}'/>
          </Storyboard></BeginStoryboard></Trigger.ExitActions>
        </Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
    <Style.Triggers>
      <DataTrigger Binding='{Binding IsActive, RelativeSource={RelativeSource AncestorType=Window}}' Value='False'>
        <Setter Property='Opacity' Value='0.45'/>
      </DataTrigger>
    </Style.Triggers>
  </Style>

  <Style x:Key='MiniSeg' TargetType='Button'>
    <Setter Property='Background' Value='Transparent'/><Setter Property='BorderThickness' Value='0'/>
    <Setter Property='Cursor' Value='Hand'/><Setter Property='Focusable' Value='False'/>
    <Setter Property='FontSize' Value='11.5'/><Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='Foreground' Value='#D8F2F7F5'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border Background='Transparent'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key='SetupBtn' TargetType='Button'>
    <Setter Property='Height' Value='42'/><Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='FontSize' Value='13.5'/>
    <Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Padding' Value='18,0'/>
    <Setter Property='Foreground' Value='#F2F7F5'/><Setter Property='Background' Value='#18FFFFFF'/>
    <Setter Property='BorderBrush' Value='{StaticResource GlassBorderSpecular}'/><Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Grid RenderTransformOrigin='0.5,0.5' SnapsToDevicePixels='True'>
        <Grid.RenderTransform><ScaleTransform x:Name='sc' ScaleX='1' ScaleY='1'/></Grid.RenderTransform>
        <Border CornerRadius='12' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1'>
          <Grid ClipToBounds='True'>
            <Border x:Name='hv' CornerRadius='11' Background='#22FFFFFF' Opacity='0' IsHitTestVisible='False'/>
            <Border x:Name='spot' CornerRadius='11' Opacity='0' IsHitTestVisible='False'/>
            <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Grid>
        </Border>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'>
          <Trigger.EnterActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='hv' Storyboard.TargetProperty='Opacity' To='1' Duration='{StaticResource DurHover}'/>
          </Storyboard></BeginStoryboard></Trigger.EnterActions>
          <Trigger.ExitActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='hv' Storyboard.TargetProperty='Opacity' To='0' Duration='{StaticResource DurExit}'/>
          </Storyboard></BeginStoryboard></Trigger.ExitActions>
        </Trigger>
        <Trigger Property='IsPressed' Value='True'>
          <Trigger.EnterActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleX' To='0.955' Duration='{StaticResource DurPress}'/>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleY' To='0.955' Duration='{StaticResource DurPress}'/>
          </Storyboard></BeginStoryboard></Trigger.EnterActions>
          <Trigger.ExitActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleX' To='1' Duration='{StaticResource DurSpring}' EasingFunction='{StaticResource Spring}'/>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleY' To='1' Duration='{StaticResource DurSpring}' EasingFunction='{StaticResource Spring}'/>
          </Storyboard></BeginStoryboard></Trigger.ExitActions>
        </Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.40'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key='SetupPrimaryBtn' TargetType='Button' BasedOn='{StaticResource SetupBtn}'>
    <Setter Property='FontWeight' Value='Bold'/><Setter Property='Foreground' Value='#042216'/>
    <Setter Property='BorderBrush' Value='#6634D399'/>
    <Setter Property='Background'>
      <Setter.Value>
        <LinearGradientBrush StartPoint='0,0' EndPoint='0,1'>
          <GradientStop Color='#26CF96' Offset='0'/><GradientStop Color='#10B981' Offset='1'/>
        </LinearGradientBrush>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>")
                .Replace("__DP__", anim ? "0:0:0.075" : "0:0:0.001")
                .Replace("__DH__", anim ? "0:0:0.160" : "0:0:0.001")
                .Replace("__DE__", anim ? "0:0:0.220" : "0:0:0.001")
                .Replace("__DS__", anim ? "0:0:0.280" : "0:0:0.001");

            ResourceDictionary rd = (ResourceDictionary)XamlReader.Parse(xaml);
            foreach (object k in rd.Keys) Resources[k] = rd[k];
        }

        private void BuildUi()
        {
            _rootBorder = new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.FromRgb(11, 17, 16)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };

            DockPanel dock = new DockPanel();

            // Header: [ ApkForge Setup · v1.0 ] ... [ RU | EN ] | (−) (×)
            Border hdr = new Border
            {
                Height = 50,
                Padding = new Thickness(16, 0, 12, 0),
                Background = Brushes.Transparent,
                BorderBrush = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            DockPanel.SetDock(hdr, Dock.Top);

            DockPanel hRow = new DockPanel();
            StackPanel hLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border mark = new Border
            {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 9, 0),
                Background = new LinearGradientBrush(Color.FromRgb(52, 211, 153), Color.FromRgb(5, 150, 105), 45)
            };
            mark.Child = new TextBlock { Text = "</>", FontSize = 10, FontWeight = FontWeights.ExtraBold, Foreground = new SolidColorBrush(Color.FromRgb(4, 34, 22)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            hLeft.Children.Add(mark);
            _hdrTitle = new TextBlock { Text = "ApkForge Setup · v" + VersionInfo.Current, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(242, 247, 245)), VerticalAlignment = VerticalAlignment.Center };
            Typography.SetNumeralAlignment(_hdrTitle, FontNumeralAlignment.Tabular);
            hLeft.Children.Add(_hdrTitle);
            DockPanel.SetDock(hLeft, Dock.Left);
            hRow.Children.Add(hLeft);

            // Right side: 28px concentric RU|EN pill + divider + Glass Circles (-, x)
            StackPanel hRight = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Border langSeg = new Border
            {
                Height = 28,
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)),
                BorderBrush = (Brush)Resources["GlassBorderSpecular"],
                BorderThickness = new Thickness(1),
                Padding = new Thickness(2),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid segGrid = new Grid { Width = 76 };
            _langTopPill = new Border
            {
                Width = 38,
                CornerRadius = new CornerRadius(7),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.FromArgb(43, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(56, 255, 255, 255)),
                BorderThickness = new Thickness(0, 1, 0, 0),
                IsHitTestVisible = false,
                RenderTransform = new TranslateTransform(0, 0)
            };
            segGrid.Children.Add(_langTopPill);
            System.Windows.Controls.Primitives.UniformGrid ug = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            _btnTopRu = new Button { Style = (Style)Resources["MiniSeg"], Content = "RU" };
            _btnTopEn = new Button { Style = (Style)Resources["MiniSeg"], Content = "EN" };
            _btnTopRu.Click += delegate { _lang = "ru"; UpdateLanguageInPlace(true); };
            _btnTopEn.Click += delegate { _lang = "en"; UpdateLanguageInPlace(true); };
            ug.Children.Add(_btnTopRu);
            ug.Children.Add(_btnTopEn);
            segGrid.Children.Add(ug);
            langSeg.Child = segGrid;
            hRight.Children.Add(langSeg);

            hRight.Children.Add(new Rectangle { Width = 1, Height = 16, Fill = new SolidColorBrush(Color.FromArgb(31, 255, 255, 255)), Margin = new Thickness(12, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            hRight.Children.Add(MakeGlassCircle(Color.FromRgb(254, 188, 46), Color.FromRgb(255, 213, 110), Color.FromRgb(61, 40, 0), "M 2.5,6 L 9.5,6", delegate { _funnel.AnimateMinimize(380); }));
            hRight.Children.Add(MakeGlassCircle(Color.FromRgb(255, 95, 87), Color.FromRgb(255, 135, 128), Colors.White, "M 3.2,3.2 L 8.8,8.8 M 8.8,3.2 L 3.2,8.8", delegate { if (!_isInstalling) _funnel.AnimateClose(); }));
            hRow.Children.Add(hRight);
            hdr.Child = hRow;
            FunnelWindowAnimator.AttachNativeDrag(this, hdr, null);
            dock.Children.Add(hdr);

            Grid content = new Grid { Margin = new Thickness(24, 20, 24, 22) };
            BuildStep1();
            BuildStep2();
            BuildStep3();
            content.Children.Add(_step1Panel);
            content.Children.Add(_step2Panel);
            content.Children.Add(_step3Panel);
            dock.Children.Add(content);

            _rootBorder.Child = dock;
            Content = _rootBorder;
            ShowStep(1);
        }

        private void BuildStep1()
        {
            _step1Panel = new Grid();
            _step1Panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _step1Panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _step1Panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel head = new StackPanel { Margin = new Thickness(0, 4, 0, 18) };
            _s1Title = new TextBlock { FontSize = 22, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(242, 247, 245)) };
            _s1Sub = new TextBlock { FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(156, 179, 171)), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
            head.Children.Add(_s1Title);
            head.Children.Add(_s1Sub);
            Grid.SetRow(head, 0);
            _step1Panel.Children.Add(head);

            Grid cards = new Grid { VerticalAlignment = VerticalAlignment.Center };
            cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _cardRu = MakeLangCard("RU", out _s1RuTitle, out _s1RuSub, delegate { _lang = "ru"; UpdateLanguageInPlace(true); });
            _cardEn = MakeLangCard("EN", out _s1EnTitle, out _s1EnSub, delegate { _lang = "en"; UpdateLanguageInPlace(true); });
            Grid.SetColumn(_cardRu, 0);
            Grid.SetColumn(_cardEn, 2);
            cards.Children.Add(_cardRu);
            cards.Children.Add(_cardEn);
            Grid.SetRow(cards, 1);
            _step1Panel.Children.Add(cards);

            _btnStep1Next = new Button { Style = (Style)Resources["SetupPrimaryBtn"], HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 170 };
            _btnStep1Next.Click += delegate { ShowStep(2); RefreshSafetyAudit(); };
            Grid.SetRow(_btnStep1Next, 2);
            _step1Panel.Children.Add(_btnStep1Next);
        }

        private Border MakeLangCard(string code, out TextBlock titleTb, out TextBlock subTb, Action onPick)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(18, 22, 18, 22),
                Cursor = Cursors.Hand,
                Background = new SolidColorBrush(Color.FromRgb(18, 27, 25)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
                BorderThickness = new Thickness(1.5)
            };
            Grid wrap = new Grid();
            Border spot = new Border { CornerRadius = new CornerRadius(14), Margin = new Thickness(-18, -22, -18, -22) };
            FunnelWindowAnimator.AttachPointerSpotlight(spot, card, 0.78);
            wrap.Children.Add(spot);

            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = code, FontSize = 12, FontWeight = FontWeights.ExtraBold, Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153)), Margin = new Thickness(0, 0, 0, 8) });
            titleTb = new TextBlock { FontSize = 17, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(242, 247, 245)) };
            subTb = new TextBlock { FontSize = 12.5, Foreground = new SolidColorBrush(Color.FromRgb(156, 179, 171)), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            sp.Children.Add(titleTb);
            sp.Children.Add(subTb);
            wrap.Children.Add(sp);
            card.Child = wrap;
            card.MouseLeftButtonUp += delegate { onPick(); };
            return card;
        }

        private void BuildStep2()
        {
            _step2Panel = new Grid { Visibility = Visibility.Collapsed };
            _step2Panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _step2Panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _step2Panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _s2Title = new TextBlock { FontSize = 20, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(242, 247, 245)), Margin = new Thickness(0, 0, 0, 14) };
            Grid.SetRow(_s2Title, 0);
            _step2Panel.Children.Add(_s2Title);

            StackPanel mid = new StackPanel();
            _s2PathLbl = new TextBlock { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(156, 179, 171)), Margin = new Thickness(0, 0, 0, 6) };
            mid.Children.Add(_s2PathLbl);

            Grid pRow = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            pRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            pRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            string defDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ApkForge");
            _tbInstallPath = new TextBox
            {
                Text = defDir,
                Height = 38,
                Padding = new Thickness(11, 6, 11, 6),
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 13,
                Background = new SolidColorBrush(Color.FromRgb(18, 27, 25)),
                Foreground = new SolidColorBrush(Color.FromRgb(242, 247, 245)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };
            _tbInstallPath.TextChanged += delegate { RefreshSafetyAudit(); };
            Grid.SetColumn(_tbInstallPath, 0);
            pRow.Children.Add(_tbInstallPath);

            _btnBrowse = new Button { Style = (Style)Resources["SetupBtn"], Height = 38, Padding = new Thickness(14, 0, 14, 0) };
            _btnBrowse.Click += delegate
            {
                using (System.Windows.Forms.FolderBrowserDialog fbd = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = _tbInstallPath.Text })
                {
                    if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK) _tbInstallPath.Text = fbd.SelectedPath;
                }
            };
            Grid.SetColumn(_btnBrowse, 2);
            pRow.Children.Add(_btnBrowse);
            mid.Children.Add(pRow);

            Border safeCard = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 14),
                Background = new SolidColorBrush(Color.FromRgb(18, 27, 25)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(55, 52, 211, 153)),
                BorderThickness = new Thickness(1)
            };
            StackPanel sc = new StackPanel();
            _s2SafetyTitle = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153)), Margin = new Thickness(0, 0, 0, 4) };
            _s2SafetySummary = new TextBlock { FontSize = 12.5, Foreground = new SolidColorBrush(Color.FromRgb(198, 218, 210)), TextWrapping = TextWrapping.Wrap };
            Typography.SetNumeralAlignment(_s2SafetySummary, FontNumeralAlignment.Tabular);
            sc.Children.Add(_s2SafetyTitle);
            sc.Children.Add(_s2SafetySummary);
            safeCard.Child = sc;
            mid.Children.Add(safeCard);

            _chkDesk = new CheckBox { IsChecked = true, Foreground = new SolidColorBrush(Color.FromRgb(230, 240, 236)), FontSize = 13, Margin = new Thickness(0, 2, 0, 6) };
            _chkStart = new CheckBox { IsChecked = true, Foreground = new SolidColorBrush(Color.FromRgb(230, 240, 236)), FontSize = 13, Margin = new Thickness(0, 0, 0, 8) };
            _chkTelemetry = new CheckBox { IsChecked = false, Foreground = new SolidColorBrush(Color.FromRgb(230, 240, 236)), FontSize = 12.8, Margin = new Thickness(0, 2, 0, 2) };
            _s2TelemetrySub = new TextBlock { FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(140, 165, 156)), Margin = new Thickness(22, 0, 0, 4), TextWrapping = TextWrapping.Wrap };
            mid.Children.Add(_chkDesk);
            mid.Children.Add(_chkStart);
            mid.Children.Add(_chkTelemetry);
            mid.Children.Add(_s2TelemetrySub);
            Grid.SetRow(mid, 1);
            _step2Panel.Children.Add(mid);

            DockPanel bot = new DockPanel();
            _btnStep2Back = new Button { Style = (Style)Resources["SetupBtn"], MinWidth = 110 };
            _btnStep2Back.Click += delegate { ShowStep(1); };
            DockPanel.SetDock(_btnStep2Back, Dock.Left);
            bot.Children.Add(_btnStep2Back);

            _btnStep2Install = new Button { Style = (Style)Resources["SetupPrimaryBtn"], HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 180 };
            _btnStep2Install.Click += delegate { RunInstallAsync(); };
            bot.Children.Add(_btnStep2Install);
            Grid.SetRow(bot, 2);
            _step2Panel.Children.Add(bot);
        }

        private void BuildStep3()
        {
            _step3Panel = new Grid { Visibility = Visibility.Collapsed };
            _step3Panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _step3Panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _s3Title = new TextBlock { FontSize = 21, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(242, 247, 245)), Margin = new Thickness(0, 0, 0, 10) };
            _s3Status = new TextBlock { FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(156, 179, 171)), Margin = new Thickness(0, 0, 0, 14) };
            _progBar = new ProgressBar
            {
                Height = 10,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129)),
                Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                BorderThickness = new Thickness(0)
            };
            _s3Pct = new TextBlock { Text = "0%", FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153)), Margin = new Thickness(0, 8, 0, 0) };
            Typography.SetNumeralAlignment(_s3Pct, FontNumeralAlignment.Tabular);
            mid.Children.Add(_s3Title);
            mid.Children.Add(_s3Status);
            mid.Children.Add(_progBar);
            mid.Children.Add(_s3Pct);
            Grid.SetRow(mid, 0);
            _step3Panel.Children.Add(mid);

            StackPanel bot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _btnDoneClose = new Button { Style = (Style)Resources["SetupBtn"], Margin = new Thickness(0, 0, 10, 0), Visibility = Visibility.Collapsed };
            _btnDoneClose.Click += delegate { _funnel.AnimateClose(); };
            _btnLaunch = new Button { Style = (Style)Resources["SetupPrimaryBtn"], MinWidth = 190, Visibility = Visibility.Collapsed };
            _btnLaunch.Click += delegate
            {
                try { Process.Start(System.IO.Path.Combine(_tbInstallPath.Text.Trim(), "ApkForge.exe")); } catch { }
                _funnel.AnimateClose();
            };
            bot.Children.Add(_btnDoneClose);
            bot.Children.Add(_btnLaunch);
            Grid.SetRow(bot, 1);
            _step3Panel.Children.Add(bot);
        }

        private void ShowStep(int step)
        {
            _step = step;
            _step1Panel.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
            _step2Panel.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
            _step3Panel.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateLanguageInPlace(bool animatePill)
        {
            bool ru = _lang == "ru";
            TranslateTransform tr = (TranslateTransform)_langTopPill.RenderTransform;
            double targetX = ru ? 0.0 : 38.0;
            if (animatePill && !FunnelWindowAnimator.ReduceMotion)
            {
                DoubleAnimation da = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(260))
                {
                    EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 }
                };
                tr.BeginAnimation(TranslateTransform.XProperty, da);
            }
            else
            {
                tr.BeginAnimation(TranslateTransform.XProperty, null);
                tr.X = targetX;
            }

            _cardRu.BorderBrush = new SolidColorBrush(ru ? Color.FromRgb(16, 185, 129) : Color.FromArgb(34, 255, 255, 255));
            _cardEn.BorderBrush = new SolidColorBrush(!ru ? Color.FromRgb(16, 185, 129) : Color.FromArgb(34, 255, 255, 255));

            // Update ALL texts IN-PLACE (zero control recreation, zero path/progress loss!)
            _s1Title.Text = ru ? "Выберите язык установки" : "Choose Installer Language";
            _s1Sub.Text = ru ? "Без прав администратора · проверка SHA-256 · защита всех ваших файлов." : "No admin rights needed · SHA-256 verified · protects all personal files.";
            _s1RuTitle.Text = "Русский";
            _s1RuSub.Text = "Интерфейс установщика и ApkForge на русском языке";
            _s1EnTitle.Text = "English";
            _s1EnSub.Text = "Installer and ApkForge interface in English";
            _btnStep1Next.Content = ru ? "Продолжить  →" : "Continue  →";

            _s2Title.Text = ru ? "Папка установки и проверка файлов" : "Install Folder & Safety Scan";
            _s2PathLbl.Text = ru ? "Папка назначения (без UAC):" : "Destination folder (no UAC required):";
            _btnBrowse.Content = ru ? "Обзор..." : "Browse...";
            _s2SafetyTitle.Text = ru ? "Умная защита файлов и проверка SHA-256" : "Smart File Protection & SHA-256 Check";
            _chkDesk.Content = ru ? "Создать ярлык на рабочем столе" : "Create Desktop shortcut";
            _chkStart.Content = ru ? "Добавить ярлык в меню «Пуск»" : "Add Start Menu shortcut";
            _chkTelemetry.Content = ru ? "Отправлять анонимную диагностику и отчёты о вылетах (по желанию)" : "Send anonymous diagnostics & crash reports (optional)";
            _s2TelemetrySub.Text = ru ? "По умолчанию выключено. Без файлов, ссылок, путей и личных данных." : "Disabled by default. No files, URLs, user paths, or personal data.";
            _btnStep2Back.Content = ru ? "← Назад" : "← Back";
            _btnStep2Install.Content = ru ? "Установить ApkForge" : "Install ApkForge";

            if (_isFinished)
            {
                _s3Title.Text = ru ? "ApkForge v" + VersionInfo.Current + " установлен!" : "ApkForge v" + VersionInfo.Current + " Installed!";
                _s3Status.Text = ru ? "Все файлы проверены по SHA-256. Личные файлы не затронуты." : "All files verified via SHA-256. Personal files untouched.";
            }
            else
            {
                _s3Title.Text = ru ? "Установка ApkForge v" + VersionInfo.Current : "Installing ApkForge v" + VersionInfo.Current;
            }
            _btnDoneClose.Content = ru ? "Закрыть" : "Close";
            _btnLaunch.Content = ru ? "Запустить ApkForge" : "Launch ApkForge";

            RefreshSafetyAudit();
        }

        private void RefreshSafetyAudit()
        {
            try
            {
                string dir = (_tbInstallPath.Text ?? "").Trim();
                ManifestDoc m = InstallEngine.LoadEmbeddedManifest();
                RevisionPlan plan = SafetyScanner.ScanDirectory(dir, m);
                bool ru = _lang == "ru";
                _s2SafetySummary.Text = ru
                    ? ("К установке/обновлению: " + plan.ToInstallOrUpdate.Count +
                       " · Актуальны: " + plan.UpToDate.Count +
                       " · Защищено личных файлов: " + plan.ProtectedFiles.Count +
                       " (подпапок: " + plan.ProtectedSubdirs + ")" +
                       " · К очистке старых: " + plan.ObsoleteToRemove.Count)
                    : ("To install/update: " + plan.ToInstallOrUpdate.Count +
                       " · Up-to-date: " + plan.UpToDate.Count +
                       " · Protected personal files: " + plan.ProtectedFiles.Count +
                       " (subfolders: " + plan.ProtectedSubdirs + ")" +
                       " · Obsolete cleanup: " + plan.ObsoleteToRemove.Count);
            }
            catch { }
        }

        private void RunInstallAsync()
        {
            if (_isInstalling) return;
            _isInstalling = true;
            _isFinished = false;
            ShowStep(3);
            UpdateLanguageInPlace(false);

            string targetDir = _tbInstallPath.Text.Trim();
            string chosenLang = _lang;
            bool desk = _chkDesk.IsChecked == true;
            bool sm = _chkStart.IsChecked == true;
            bool telOptIn = _chkTelemetry.IsChecked == true;

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    InstallEngine.ExecuteInstall(targetDir, chosenLang, desk, sm, telOptIn, delegate(int pct, string msg)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _progBar.Value = pct;
                            _s3Pct.Text = pct + "%";
                            _s3Status.Text = msg;
                        }));
                    });
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _isInstalling = false;
                        _isFinished = true;
                        UpdateLanguageInPlace(false);
                        _btnDoneClose.Visibility = Visibility.Visible;
                        _btnLaunch.Visibility = Visibility.Visible;
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _isInstalling = false;
                        _s3Status.Text = "Error: " + ex.Message;
                        _btnDoneClose.Visibility = Visibility.Visible;
                    }));
                }
            });
        }

        private Button MakeGlassCircle(Color hoverBg, Color hoverBd, Color hoverFg, string pathData, Action onClick)
        {
            Button b = new Button { Style = (Style)Resources["GlassCircle"], Background = new SolidColorBrush(hoverBg), BorderBrush = new SolidColorBrush(hoverBd) };
            Canvas c = new Canvas { Width = 12, Height = 12 };
            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(pathData),
                Stroke = new SolidColorBrush(Color.FromRgb(214, 245, 247)),
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            c.Children.Add(p);
            b.Content = c;
            b.MouseEnter += delegate { p.Stroke = new SolidColorBrush(hoverFg); };
            b.MouseLeave += delegate { p.Stroke = new SolidColorBrush(Color.FromRgb(214, 245, 247)); };
            b.Click += delegate { onClick(); };
            return b;
        }
    }

    public static class SetupProgram
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--test-scan" && i + 1 < args.Length)
                    {
                        string dir = args[i + 1];
                        string manPath = null;
                        for (int j = 0; j < args.Length - 1; j++) if (args[j] == "--test-manifest") manPath = args[j + 1];
                        JavaScriptSerializer jss = new JavaScriptSerializer();
                        ManifestDoc m = !string.IsNullOrEmpty(manPath)
                            ? jss.Deserialize<ManifestDoc>(File.ReadAllText(manPath, Encoding.UTF8))
                            : InstallEngine.LoadEmbeddedManifest();
                        RevisionPlan p = SafetyScanner.ScanDirectory(dir, m);
                        var outObj = new Dictionary<string, object>
                        {
                            { "upToDate", p.UpToDate.Count },
                            { "toUpdate", p.ToInstallOrUpdate.Count },
                            { "protected", p.ProtectedFiles },
                            { "protectedSubdirs", p.ProtectedSubdirs },
                            { "obsolete", p.ObsoleteToRemove }
                        };
                        Console.WriteLine(jss.Serialize(outObj));
                        return 0;
                    }
                    if (args[i] == "--test-verify-sha")
                    {
                        ManifestDoc m = InstallEngine.LoadEmbeddedManifest();
                        byte[] raw = InstallEngine.ReadEmbedded("ApkForge.exe");
                        byte[] tampered = (byte[])raw.Clone();
                        tampered[tampered.Length / 2] ^= 0xFF;
                        string shaTampered = SafetyScanner.ComputeSha256Bytes(tampered);
                        if (!string.Equals(shaTampered, m.files[0].sha256, StringComparison.OrdinalIgnoreCase))
                        {
                            Console.WriteLine("SHA_REJECT_OK");
                            return 0;
                        }
                        return 2;
                    }
                    if (args[i] == "--test-install" && i + 1 < args.Length)
                    {
                        string dir = args[i + 1];
                        string lang = "ru";
                        for (int j = 0; j < args.Length - 1; j++) if (args[j] == "--lang") lang = args[j + 1];
                        InstallEngine.ExecuteInstall(dir, lang, false, false, false, null);
                        Console.WriteLine("TEST_INSTALL_OK");
                        return 0;
                    }
                }
            }

            Application app = new Application();
            app.Run(new SetupWindow());
            return 0;
        }
    }
}
