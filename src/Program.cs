using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace ApkForge
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            string startTab = null;
            if (args != null && args.Length > 0)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--self-test", StringComparison.OrdinalIgnoreCase))
                    {
                        string outDir = (i + 1 < args.Length && !args[i + 1].StartsWith("-")) ? args[i + 1] : null;
                        return RunSelfTest(outDir);
                    }
                    if (string.Equals(args[i], "--screenshot", StringComparison.OrdinalIgnoreCase))
                    {
                        return RunScreenshotMode(args);
                    }
                    if (string.Equals(args[i], "--send-logs", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(args[i], "/sendlogs", StringComparison.OrdinalIgnoreCase))
                    {
                        return RunSendLogsCommand();
                    }
                    if (string.Equals(args[i], "--tab", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        startTab = args[i + 1];
                    }
                }
            }

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            ProjectManager pm = new ProjectManager(null);
            AppSettings initSettings = pm.LoadSettings();
            if (string.IsNullOrEmpty(initSettings.installId))
            {
                initSettings.installId = Guid.NewGuid().ToString("N");
                pm.SaveSettings(initSettings);
            }
            Lang.Current = initSettings.lang;
            TelemetryClient.Init(
                "ApkForge",
                VersionInfo.Current,
                TelemetryClient.DefaultEndpointUrl,
                initSettings.telemetryEnabled,
                initSettings.installId,
                initSettings.lang,
                null
            );

            // Wire all 3 crash handlers (per NEON_TELEMETRY_GUIDE section 4.3)
            app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
            {
                string report = TelemetryClient.SaveCrashForNextLaunch("ui_unhandled", e.Exception, TelemetryClient.CollectToolState(""));
                try { Dialogs.ShowCrashDialog(report, initSettings.theme != "light"); } catch { }
                e.Handled = false;
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Exception ex = e.ExceptionObject as Exception;
                if (ex != null) TelemetryClient.SaveCrashForNextLaunch("domain_unhandled", ex, TelemetryClient.CollectToolState(""));
            };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += delegate(object s, System.Threading.Tasks.UnobservedTaskExceptionEventArgs e)
            {
                TelemetryClient.TrackEventAsync("error", "unobserved_task", e.Exception, 0, false, TelemetryClient.CollectToolState(""));
                e.SetObserved();
            };

            TelemetryClient.RecordAction("app_launch", true, 0, initSettings.lang);
            if (initSettings.telemetryEnabled)
            {
                TelemetryClient.TrackEventAsync("start", "app_launch", null, 0, true, TelemetryClient.CollectToolState(""));
            }

            MainWindow win = new MainWindow(pm, null, null, startTab);
            app.Run(win);
            return 0;
        }

        private static int RunSendLogsCommand()
        {
            ProjectManager pm = new ProjectManager(null);
            AppSettings st = pm.LoadSettings();
            if (string.IsNullOrEmpty(st.installId))
            {
                st.installId = Guid.NewGuid().ToString("N");
                pm.SaveSettings(st);
            }
            Lang.Current = st.lang;
            TelemetryClient.Init(
                "ApkForge",
                VersionInfo.Current,
                TelemetryClient.DefaultEndpointUrl,
                st.telemetryEnabled,
                st.installId,
                st.lang,
                null
            );
            TelemetryClient.RecordAction("cli_send_logs", true, 0, st.telemetryEnabled ? "opt_in_on" : "manual_once");
            bool ok = TelemetryClient.SendActionLogNow("cli_send_logs");
            string msg = ok ? Lang.T("LogsSentOk") : Lang.T("LogsSentFail");
            try
            {
                Console.WriteLine(ok ? "SEND_LOGS_OK: " + msg : "SEND_LOGS_FAIL: " + msg);
            }
            catch { }
            try
            {
                if (Console.IsOutputRedirected == false && Environment.UserInteractive)
                {
                    MessageBox.Show(msg, "ApkForge --send-logs", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
                }
            }
            catch { }
            return ok ? 0 : 1;
        }

        private static int RunSelfTest(string exportApksDir)
        {
            string tmpRoot = Path.Combine(Path.GetTempPath(), "ApkForge_SelfTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                ProjectManager pm = new ProjectManager(tmpRoot);
                ProjectData p = pm.CreateProject("Тест Конструктор", "clicker");
                p.packageId = "com.master202p.selftest";
                p.orientation = "portrait";
                p.permInternet = true;
                p.permVibrate = true;
                p.permCamera = false;
                pm.SaveProject(p);

                // Build v1.0 (code 1)
                BuildRecord b1 = pm.BuildAndRecord(p, exportApksDir, null);
                if (!File.Exists(b1.fullPath) || b1.size < 30000)
                    throw new Exception("Build v1.0 output missing or too small.");

                // Verify built APK has 0 backslashes and replaced the -v4 launcher icon with project's custom icon
                using (System.IO.Compression.ZipArchive za = System.IO.Compression.ZipFile.OpenRead(b1.fullPath))
                {
                    bool foundWww = false, foundV4Icon = false;
                    foreach (System.IO.Compression.ZipArchiveEntry ze in za.Entries)
                    {
                        if (ze.FullName.Contains("\\")) throw new Exception("Backslash in built APK entry: " + ze.FullName);
                        if (ze.FullName == "assets/www/index.html") foundWww = true;
                        if (ze.FullName == "res/mipmap-xxxhdpi-v4/ic_launcher.png") foundV4Icon = true;
                    }
                    if (!foundWww) throw new Exception("Built APK missing forward-slash assets/www/index.html");
                    if (!foundV4Icon) throw new Exception("Built APK missing res/mipmap-xxxhdpi-v4/ic_launcher.png");
                }

                // Export .apkforge.zip and re-import (verifying keystore PKCS#8 round-trip!)
                string zipPath = Path.Combine(tmpRoot, "export.apkforge.zip");
                pm.ExportProjectZip(p.id, zipPath);
                ProjectData imported = pm.ImportProjectZip(zipPath);
                if (!string.Equals(imported.certFingerprint, p.certFingerprint, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Cert fingerprint mismatch after export/import round-trip.");

                // Bump version 1.0 -> 1.1 (code 2) and test 1.9 -> 2.0 rollover
                ProjectManager.BumpVersion(imported, false);
                if (imported.versionName != "1.1" || imported.versionCode != 2)
                    throw new Exception("Version bump 1.0->1.1 failed.");
                BuildRecord b2 = pm.BuildAndRecord(imported, exportApksDir, null);
                if (!File.Exists(b2.fullPath) || b2.size < 30000)
                    throw new Exception("Build v1.1 output missing.");

                ProjectData rolloverTest = new ProjectData { versionName = "1.9", versionCode = 10 };
                ProjectManager.BumpVersion(rolloverTest, false);
                if (rolloverTest.versionName != "2.0" || rolloverTest.versionCode != 11)
                    throw new Exception("Version rollover 1.9->2.0 failed: got " + rolloverTest.versionName);

                // Telemetry tests: 1) Opt-In OFF creates 0 files; 2) PII Scrubber strips all 5 sensitive patterns; 3) Action log persistence & instant wipe on OFF
                string qDir = Path.Combine(tmpRoot, "telemetry_q");
                TelemetryClient.Init("ApkForge", VersionInfo.Current, "http://127.0.0.1:1/unreachable", false, "id1111", "ru", qDir);
                TelemetryClient.RecordAction("test_off_act", true, 5, "C:\\Users\\Ivan\\secret.html");
                TelemetryClient.SaveCrashForNextLaunch("test_off", new Exception("off"), null);
                if (Directory.Exists(qDir) && (Directory.GetFiles(qDir, "pending-*.json").Length > 0 || File.Exists(TelemetryClient.ActionLogPath)))
                    throw new Exception("Telemetry wrote disk files while Opt-In was OFF!");

                string dirty = "Error in C:\\Users\\Ivan\\Videos\\secret.mp4 url=https://youtube.com/watch?v=abc mail=test@example.com ip=192.168.1.10 token=xyz123";
                string scrubbedJson = TelemetryClient.BuildEventJson("error", "test_scrub", new InvalidOperationException(dirty), 12, false, TelemetryClient.CollectToolState("local"));
                foreach (string forbidden in new string[] { "Ivan", "secret.mp4", "youtube.com", "test@example.com", "192.168.1.10", "xyz123" })
                {
                    if (scrubbedJson.IndexOf(forbidden, StringComparison.OrdinalIgnoreCase) >= 0)
                        throw new Exception("PII Scrubber leaked sensitive value: " + forbidden);
                }

                // Enable Opt-In -> action log & offline crash write files -> disable immediately deletes both & rotates installId
                string idAfterOn, idAfterOff;
                TelemetryClient.SetEnabled(true, out idAfterOn);
                TelemetryClient.RecordAction("build_apk", true, 24, "C:\\Users\\Ivan\\my_site.html https://example.com");
                if (!File.Exists(TelemetryClient.ActionLogPath))
                    throw new Exception("Opt-In ON did not persist action-log.jsonl");
                string logReportJson = TelemetryClient.BuildActionLogReportJson("test_send_logs");
                if (logReportJson.IndexOf("Ivan", StringComparison.OrdinalIgnoreCase) >= 0 || logReportJson.IndexOf("example.com", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new Exception("Action log report leaked PII!");
                TelemetryClient.SaveCrashForNextLaunch("offline_crash", new Exception("offline"), null);
                if (!Directory.Exists(qDir) || Directory.GetFiles(qDir, "pending-*.json").Length != 1)
                    throw new Exception("Offline crash did not write pending-*.json");

                TelemetryClient.SetEnabled(false, out idAfterOff);
                if (Directory.GetFiles(qDir, "pending-*.json").Length != 0 || File.Exists(TelemetryClient.ActionLogPath))
                    throw new Exception("Disabling telemetry did not clear pending-*.json and action-log.jsonl");
                if (string.Equals(idAfterOff, idAfterOn, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Disabling telemetry did not rotate install_id");

                Console.WriteLine("SELF_TEST_OK v1=" + b1.fullPath + " v2=" + b2.fullPath + " cert=" + p.certFingerprint + " telemetry=PASS");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("SELF_TEST_FAIL: " + ex);
                return 1;
            }
            finally
            {
                try { if (Directory.Exists(tmpRoot)) Directory.Delete(tmpRoot, true); } catch { }
            }
        }

        private static int RunScreenshotMode(string[] args)
        {
            string outPath = "preview.png";
            string lang = "ru";
            string theme = "dark";
            string tab = "build";
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--screenshot" && i + 1 < args.Length) outPath = args[i + 1];
                else if (args[i] == "--lang" && i + 1 < args.Length) lang = args[i + 1];
                else if (args[i] == "--theme" && i + 1 < args.Length) theme = args[i + 1];
                else if (args[i] == "--tab" && i + 1 < args.Length) tab = args[i + 1];
            }

            string tmpRoot = Path.Combine(Path.GetTempPath(), "ApkForge_Shot_" + Guid.NewGuid().ToString("N"));
            try
            {
                ProjectManager pm = new ProjectManager(tmpRoot);
                ProjectData p1 = pm.CreateProject("Neon Clicker", "clicker");
                p1.packageId = "com.master202p.neonclicker";
                pm.BuildAndRecord(p1, null, null);
                ProjectManager.BumpVersion(p1, false);
                pm.BuildAndRecord(p1, null, null);

                ProjectData p2 = pm.CreateProject("Smart Calculator", "calc");
                p2.packageId = "com.master202p.smartcalc";
                pm.SaveProject(p2);

                ProjectData p3 = pm.CreateProject("Focus Timer", "timer");
                p3.packageId = "com.master202p.focustimer";
                pm.SaveProject(p3);

                AppSettings st = pm.LoadSettings();
                st.lastProjectId = p1.id;
                st.lang = lang;
                st.theme = theme;
                st.telemetryPromptShown = true;
                pm.SaveSettings(st);

                Application app = new Application();
                MainWindow win = new MainWindow(pm, lang, theme, tab);
                win.ShowInTaskbar = false;
                win.Left = -4000;
                win.Top = -4000;
                win.Loaded += delegate
                {
                    DispatcherTimer dt = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(550) };
                    dt.Tick += delegate
                    {
                        dt.Stop();
                        win.RenderWindowScreenshot(outPath);
                        win.Close();
                        app.Shutdown();
                    };
                    dt.Start();
                };
                app.Run(win);
                return 0;
            }
            finally
            {
                try { if (Directory.Exists(tmpRoot)) Directory.Delete(tmpRoot, true); } catch { }
            }
        }
    }
}
