using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace ApkForge
{
    /// <summary>
    /// Lightweight loopback HTTP server (127.0.0.1) serving active project's www/ files
    /// for crisp instant preview inside the app and in the system browser.
    /// </summary>
    public sealed class PreviewServer : IDisposable
    {
        private HttpListener _listener;
        private Thread _thread;
        private volatile bool _running;
        private volatile string _rootDir = "";
        public int Port { get; private set; }
        public string BaseUrl { get { return Port > 0 ? ("http://127.0.0.1:" + Port + "/") : ""; } }

        public void Start(string wwwDir)
        {
            _rootDir = wwwDir ?? "";
            if (_running) return;
            try
            {
                Port = FindFreePort();
                _listener = new HttpListener();
                _listener.Prefixes.Add("http://127.0.0.1:" + Port + "/");
                _listener.Start();
                _running = true;
                _thread = new Thread(ServeLoop);
                _thread.IsBackground = true;
                _thread.Start();
            }
            catch
            {
                Port = 0;
                _running = false;
            }
        }

        public void SetRoot(string wwwDir)
        {
            _rootDir = wwwDir ?? "";
        }

        private void ServeLoop()
        {
            while (_running)
            {
                try
                {
                    HttpListenerContext ctx = _listener.GetContext();
                    HandleRequest(ctx);
                }
                catch
                {
                    if (!_running) break;
                }
            }
        }

        private void HandleRequest(HttpListenerContext ctx)
        {
            try
            {
                string rawPath = Uri.UnescapeDataString(ctx.Request.Url.AbsolutePath ?? "/");
                string rel = rawPath.TrimStart('/');
                if (string.IsNullOrEmpty(rel)) rel = "index.html";
                if (rel.Contains("..") || string.IsNullOrEmpty(_rootDir))
                {
                    ctx.Response.StatusCode = 404;
                    ctx.Response.Close();
                    return;
                }
                string full = Path.GetFullPath(Path.Combine(_rootDir, rel.Replace('/', '\\')));
                string rootFull = Path.GetFullPath(_rootDir);
                if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
                {
                    ctx.Response.StatusCode = 404;
                    ctx.Response.Close();
                    return;
                }
                byte[] data = File.ReadAllBytes(full);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = GuessMime(full);
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.ContentLength64 = data.Length;
                ctx.Response.OutputStream.Write(data, 0, data.Length);
                ctx.Response.Close();
            }
            catch
            {
                try { ctx.Response.Close(); } catch { }
            }
        }

        private static string GuessMime(string path)
        {
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".html": case ".htm": return "text/html; charset=utf-8";
                case ".css": return "text/css; charset=utf-8";
                case ".js": case ".mjs": return "application/javascript; charset=utf-8";
                case ".json": return "application/json; charset=utf-8";
                case ".svg": return "image/svg+xml";
                case ".png": return "image/png";
                case ".jpg": case ".jpeg": return "image/jpeg";
                case ".webp": return "image/webp";
                case ".gif": return "image/gif";
                case ".ico": return "image/x-icon";
                case ".mp3": return "audio/mpeg";
                case ".wav": return "audio/wav";
                case ".ogg": return "audio/ogg";
                case ".mp4": return "video/mp4";
                case ".woff2": return "font/woff2";
                case ".ttf": return "font/ttf";
                default: return "application/octet-stream";
            }
        }

        private static int FindFreePort()
        {
            TcpListener tl = new TcpListener(IPAddress.Loopback, 0);
            tl.Start();
            int p = ((IPEndPoint)tl.LocalEndpoint).Port;
            tl.Stop();
            return p;
        }

        public void Dispose()
        {
            _running = false;
            try { if (_listener != null) _listener.Stop(); } catch { }
            try { if (_listener != null) _listener.Close(); } catch { }
        }
    }
}
