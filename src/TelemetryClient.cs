using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace ApkForge
{
    /// <summary>
    /// Strict Opt-In (default OFF) anonymous diagnostic & crash reporting client.
    /// Zero secrets embedded — posts only scrubbed anonymous JSON to the public telemetry Worker.
    /// </summary>
    public static class TelemetryClient
    {
        public const string DefaultEndpointUrl = "https://master202p-telemetry.master202p.workers.dev/v1/event";
        private const int MAX_EVENTS_PER_DAY = 20;
        private const int HTTP_TIMEOUT_MS = 4000;
        private const int MAX_PENDING_FILES = 15;
        private const int MAX_ACTION_LOG_LINES = 60;

        private static readonly object _sync = new object();
        private static readonly HashSet<string> _sentFingerprints = new HashSet<string>();
        private static readonly List<string> _actionLog = new List<string>();
        private static readonly DateTime _sessionStartUtc = DateTime.UtcNow;
        private static int _sessionActionCount;
        private static int _sessionBuildCount;
        private static Func<Dictionary<string, object>> _contextProvider;
        private static string _appName = "ApkForge";
        private static string _appVersion = "1.0";
        private static string _endpointUrl = DefaultEndpointUrl;
        private static string _lang = "ru";
        private static bool _enabled;
        private static string _installId = "";
        private static int _sentToday;
        private static string _dayKey = "";
        private static string _queueDirOverride = "";

        public static bool IsEnabled { get { lock (_sync) { return _enabled; } } }
        public static string InstallId { get { lock (_sync) { return _installId; } } }

        public static string QueueDir
        {
            get
            {
                if (!string.IsNullOrEmpty(_queueDirOverride)) return _queueDirOverride;
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    string.IsNullOrEmpty(_appName) ? "ApkForge" : _appName,
                    "telemetry");
            }
        }

        public static string ActionLogPath
        {
            get { return Path.Combine(QueueDir, "action-log.jsonl"); }
        }

        public static void Init(string appName, string appVersionXY, string endpointUrl, bool optIn, string installId, string lang, string queueDirOverride)
        {
            lock (_sync)
            {
                _appName = appName;
                _appVersion = appVersionXY;
                _endpointUrl = endpointUrl ?? "";
                _enabled = optIn;
                _installId = string.IsNullOrEmpty(installId) ? Guid.NewGuid().ToString("N") : installId;
                _lang = lang == "en" ? "en" : "ru";
                _queueDirOverride = queueDirOverride ?? "";
                _sentToday = 0;
                _dayKey = "";
                _sentFingerprints.Clear();
                _actionLog.Clear();
            }
            if (optIn)
            {
                LoadActionLogFromDisk();
                FlushPendingAsync();
            }
            else
            {
                ClearPending();
            }
        }

        public static void SetLang(string lang)
        {
            lock (_sync) { _lang = lang == "en" ? "en" : "ru"; }
        }

        public static void SetContextProvider(Func<Dictionary<string, object>> provider)
        {
            lock (_sync) { _contextProvider = provider; }
        }

        public static void IncrementSessionBuilds()
        {
            lock (_sync) { _sessionBuildCount++; }
        }

        public static string FormatSessionStats()
        {
            int sec = Math.Max(0, (int)(DateTime.UtcNow - _sessionStartUtc).TotalSeconds);
            string dur = sec >= 60 ? ((sec / 60) + "m" + (sec % 60) + "s") : (sec + "s");
            int acts, builds;
            lock (_sync) { acts = _sessionActionCount; builds = _sessionBuildCount; }
            return dur + " / " + acts + " acts / " + builds + " builds";
        }

        public static void SetEnabled(bool optIn, out string newInstallId)
        {
            lock (_sync)
            {
                _enabled = optIn;
                if (!optIn)
                {
                    _installId = Guid.NewGuid().ToString("N");
                    _actionLog.Clear();
                }
                newInstallId = _installId;
            }
            if (!optIn) ClearPending();
            else
            {
                LoadActionLogFromDisk();
                FlushPendingAsync();
            }
        }

        /// <summary>
        /// Records a scrubbed, anonymous action line (never stores filenames, URLs, or personal data).
        /// Persists to telemetry/action-log.jsonl ONLY when Opt-In is enabled.
        /// </summary>
        public static void RecordAction(string action, bool ok, long durationMs, string detail)
        {
            string cleanAct = TelemetryScrubber.Clean(action ?? "action", 40);
            string cleanDet = TelemetryScrubber.Clean(detail ?? "", 64);
            string ts = DateTime.UtcNow.ToString("HH:mm:ss");
            string line = ts + "Z | " + cleanAct + " | " + (ok ? "OK" : "FAIL") + " | " + Math.Max(0, durationMs) + "ms";
            if (!string.IsNullOrEmpty(cleanDet)) line += " | " + cleanDet;

            bool persist = false;
            lock (_sync)
            {
                _sessionActionCount++;
                _actionLog.Add(line);
                if (_actionLog.Count > MAX_ACTION_LOG_LINES)
                    _actionLog.RemoveRange(0, _actionLog.Count - MAX_ACTION_LOG_LINES);
                persist = _enabled;
            }
            if (persist) SaveActionLogToDisk();
        }

        public static string[] GetActionLogSnapshot()
        {
            return GetRecentActionLog(MAX_ACTION_LOG_LINES);
        }

        public static string[] GetRecentActionLog(int maxLines)
        {
            lock (_sync)
            {
                if (_actionLog.Count == 0)
                    return new string[] { DateTime.UtcNow.ToString("HH:mm:ss") + "Z | session_idle | OK | 0ms" };
                int take = Math.Min(maxLines, _actionLog.Count);
                int start = _actionLog.Count - take;
                string[] res = new string[take];
                _actionLog.CopyTo(start, res, 0, take);
                return res;
            }
        }

        /// <summary>Synchronous (<5ms) session summary enqueue on clean exit when Opt-In is ON.</summary>
        public static void SaveSessionSummaryOnExit()
        {
            if (!IsEnabled) return;
            int acts;
            lock (_sync) { acts = _sessionActionCount; }
            if (acts < 2) return;
            RecordAction("app_close", true, 0, FormatSessionStats());
            SavePending(BuildActionLogReportJson("session_summary"));
        }

        public static string BuildActionLogReportJson(string triggerAction)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["app"] = _appName;
            d["version"] = _appVersion;
            d["event"] = "log";
            d["ts_utc"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            d["install_id"] = _installId;
            d["os_ver"] = Environment.OSVersion.Version.ToString();
            d["arch"] = Environment.Is64BitOperatingSystem ? "x64" : "x86";
            d["dotnet"] = Environment.Version.ToString();
            d["lang"] = _lang;
            d["action"] = TelemetryScrubber.Clean(string.IsNullOrEmpty(triggerAction) ? "send_logs" : triggerAction, 64);
            d["duration_ms"] = 0;
            d["ok"] = true;
            d["mem_mb"] = (int)(Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024));
            d["free_disk_gb"] = GetFreeDiskGb();
            d["tools"] = CollectToolState("action_log");
            d["action_log"] = GetActionLogSnapshot();
            JavaScriptSerializer js = new JavaScriptSerializer();
            return js.Serialize(d);
        }

        public static bool SendActionLogNow(string triggerAction)
        {
            string json = BuildActionLogReportJson(triggerAction);
            return TryPostJson(json);
        }

        public static void SendActionLogAsync(string triggerAction, Action<bool> onDone)
        {
            string json = BuildActionLogReportJson(triggerAction);
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = TryPostJson(json);
                if (onDone != null) onDone(ok);
            });
        }

        private static void LoadActionLogFromDisk()
        {
            try
            {
                string path = ActionLogPath;
                if (!File.Exists(path)) return;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                lock (_sync)
                {
                    int start = Math.Max(0, lines.Length - MAX_ACTION_LOG_LINES);
                    for (int i = start; i < lines.Length; i++)
                    {
                        string cleaned = TelemetryScrubber.Clean(lines[i], 160).Trim();
                        if (!string.IsNullOrEmpty(cleaned)) _actionLog.Add(cleaned);
                    }
                    if (_actionLog.Count > MAX_ACTION_LOG_LINES)
                        _actionLog.RemoveRange(0, _actionLog.Count - MAX_ACTION_LOG_LINES);
                }
            }
            catch { }
        }

        private static void SaveActionLogToDisk()
        {
            try
            {
                string[] snap;
                lock (_sync)
                {
                    if (!_enabled) return;
                    snap = _actionLog.ToArray();
                }
                Directory.CreateDirectory(QueueDir);
                File.WriteAllLines(ActionLogPath, snap, new UTF8Encoding(false));
            }
            catch { }
        }

        public static Dictionary<string, object> CollectToolState(string mode)
        {
            Dictionary<string, object> tools = new Dictionary<string, object>();
            tools["platform"] = "windows";
            tools["webview2"] = PreviewHostWindow.DetectWebView2Version();
            tools["runtime"] = "api24-34";
            tools["signing"] = "v1+v2";
            Func<Dictionary<string, object>> provider;
            lock (_sync) { provider = _contextProvider; }
            if (provider != null)
            {
                try
                {
                    Dictionary<string, object> extra = provider();
                    if (extra != null)
                    {
                        foreach (KeyValuePair<string, object> kv in extra)
                        {
                            if (!string.IsNullOrEmpty(kv.Key) && kv.Value != null)
                                tools[kv.Key] = TelemetryScrubber.Clean(Convert.ToString(kv.Value), 48);
                        }
                    }
                }
                catch { }
            }
            if (!string.IsNullOrEmpty(mode)) tools["mode"] = TelemetryScrubber.Clean(mode, 24);
            tools["session"] = FormatSessionStats();
            return tools;
        }

        public static string BuildSampleJson()
        {
            return BuildEventJson("op", "build_apk", null, 28, true, CollectToolState("local"));
        }

        public static string BuildEventJson(string eventType, string action, Exception ex, long durationMs, bool ok, Dictionary<string, object> tools)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["app"] = _appName;
            d["version"] = _appVersion;
            d["event"] = eventType; // "crash" | "error" | "op" | "start" | "log"
            d["ts_utc"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            d["install_id"] = _installId;
            d["os_ver"] = Environment.OSVersion.Version.ToString();
            d["arch"] = Environment.Is64BitOperatingSystem ? "x64" : "x86";
            d["dotnet"] = Environment.Version.ToString();
            d["lang"] = _lang;
            d["action"] = TelemetryScrubber.Clean(action, 64);
            d["duration_ms"] = Math.Max(0, durationMs);
            d["ok"] = ok;
            d["mem_mb"] = (int)(Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024));
            d["free_disk_gb"] = GetFreeDiskGb();
            if (tools != null) d["tools"] = tools;
            if (eventType == "op" || eventType == "error" || eventType == "crash")
            {
                d["action_log"] = GetRecentActionLog(15);
            }

            if (ex != null)
            {
                string excType = ex.GetType().FullName ?? "Exception";
                string msg = TelemetryScrubber.Clean(ex.Message, 400);
                string stack = TelemetryScrubber.Clean(ex.StackTrace ?? "", 2500);
                d["exc_type"] = excType;
                d["message"] = msg;
                d["stack"] = stack;
                d["fingerprint"] = ComputeFingerprint(_appName + "|" + _appVersion + "|" + excType + "|" + TopFrame(stack));
            }

            JavaScriptSerializer js = new JavaScriptSerializer();
            return js.Serialize(d);
        }

        public static void TrackEventAsync(string eventType, string action, Exception ex, long durationMs, bool ok, Dictionary<string, object> tools)
        {
            if (!IsEnabled || string.IsNullOrEmpty(_endpointUrl)) return;
            string json = BuildEventJson(eventType, action, ex, durationMs, ok, tools);
            string fp = "";
            if (ex != null)
            {
                string cleanStack = TelemetryScrubber.Clean(ex.StackTrace ?? "", 2500);
                fp = ComputeFingerprint(_appName + "|" + _appVersion + "|" + (ex.GetType().FullName ?? "Exception") + "|" + TopFrame(cleanStack));
            }
            if (!ReserveQuota(fp)) return;

            ThreadPool.QueueUserWorkItem(delegate
            {
                if (!TryPostJson(json)) SavePending(json);
            });
        }

        /// <summary>Synchronous non-blocking crash save (<10 ms, no network wait).</summary>
        public static string SaveCrashForNextLaunch(string action, Exception ex, Dictionary<string, object> tools)
        {
            string json = BuildEventJson("crash", action, ex, 0, false, tools);
            if (IsEnabled) SavePending(json);
            return json;
        }

        /// <summary>One-off manual crash report send from Crash Dialog (does NOT enable background telemetry).</summary>
        public static bool SendReportNow(string json)
        {
            return TryPostJson(json);
        }

        public static void FlushPendingAsync()
        {
            if (!IsEnabled || string.IsNullOrEmpty(_endpointUrl)) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (!Directory.Exists(QueueDir)) return;
                    string[] files = Directory.GetFiles(QueueDir, "pending-*.json");
                    Array.Sort(files);
                    for (int i = 0; i < files.Length; i++)
                    {
                        if (!IsEnabled) break;
                        string payload = File.ReadAllText(files[i], Encoding.UTF8);
                        if (TryPostJson(payload))
                        {
                            try { File.Delete(files[i]); } catch { }
                        }
                        else break;
                    }
                }
                catch { }
            });
        }

        private static bool ReserveQuota(string fp)
        {
            lock (_sync)
            {
                string today = DateTime.UtcNow.ToString("yyyy-MM-dd");
                if (_dayKey != today) { _dayKey = today; _sentToday = 0; _sentFingerprints.Clear(); }
                if (_sentToday >= MAX_EVENTS_PER_DAY) return false;
                if (!string.IsNullOrEmpty(fp) && _sentFingerprints.Contains(fp)) return false;
                _sentToday++;
                if (!string.IsNullOrEmpty(fp)) _sentFingerprints.Add(fp);
                return true;
            }
        }

        private static bool TryPostJson(string json)
        {
            if (string.IsNullOrEmpty(_endpointUrl) || string.IsNullOrEmpty(json) || json.Length > 16000) return false;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(_endpointUrl);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Timeout = HTTP_TIMEOUT_MS;
                req.ReadWriteTimeout = HTTP_TIMEOUT_MS;
                req.UserAgent = "Master202p-Telemetry/1.0";
                byte[] data = Encoding.UTF8.GetBytes(json);
                req.ContentLength = data.Length;
                using (Stream st = req.GetRequestStream()) st.Write(data, 0, data.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    return code >= 200 && code < 300;
                }
            }
            catch { return false; }
        }

        private static void SavePending(string json)
        {
            try
            {
                Directory.CreateDirectory(QueueDir);
                string[] existing = Directory.GetFiles(QueueDir, "pending-*.json");
                if (existing.Length >= MAX_PENDING_FILES)
                {
                    Array.Sort(existing);
                    try { File.Delete(existing[0]); } catch { }
                }
                string path = Path.Combine(QueueDir, "pending-" + DateTime.UtcNow.Ticks + ".json");
                File.WriteAllText(path, json, new UTF8Encoding(false));
            }
            catch { }
        }

        public static void ClearPending()
        {
            try
            {
                if (!Directory.Exists(QueueDir)) return;
                string[] files = Directory.GetFiles(QueueDir, "pending-*.json");
                for (int i = 0; i < files.Length; i++)
                {
                    try { File.Delete(files[i]); } catch { }
                }
                if (File.Exists(ActionLogPath))
                {
                    try { File.Delete(ActionLogPath); } catch { }
                }
            }
            catch { }
        }

        private static string TopFrame(string stack)
        {
            if (string.IsNullOrEmpty(stack)) return "";
            string[] lines = stack.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return lines.Length > 0 ? lines[0].Trim() : "";
        }

        private static string ComputeFingerprint(string raw)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] b = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                StringBuilder sb = new StringBuilder(16);
                for (int i = 0; i < 8; i++) sb.Append(b[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static int GetFreeDiskGb()
        {
            try
            {
                string root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
                DriveInfo di = new DriveInfo(root);
                return (int)(di.AvailableFreeSpace / (1024L * 1024L * 1024L));
            }
            catch { return -1; }
        }
    }
}
