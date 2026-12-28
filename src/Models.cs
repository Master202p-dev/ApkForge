using System;
using System.Collections.Generic;

namespace ApkForge
{
    public class AppSettings
    {
        public string lang { get; set; }
        public string theme { get; set; }
        public string lastProjectId { get; set; }
        public string customBuildsDir { get; set; }
        public bool telemetryEnabled { get; set; }
        public bool telemetryPromptShown { get; set; }
        public string installId { get; set; }
        public bool soundEnabled { get; set; }

        public AppSettings()
        {
            lang = Lang.DetectSystemLanguage();
            theme = "dark";
            lastProjectId = "";
            customBuildsDir = "";
            telemetryEnabled = false;
            telemetryPromptShown = false;
            installId = "";
            soundEnabled = true;
        }
    }

    public class KeystoreData
    {
        public string privateKeyPkcs8 { get; set; }
        public string publicKeyX509 { get; set; }
        public string certDer { get; set; }
        public string serialHex { get; set; }
        public string sha256Fingerprint { get; set; }
    }

    public class BuildRecord
    {
        public string fileName { get; set; }
        public string fullPath { get; set; }
        public string versionName { get; set; }
        public int versionCode { get; set; }
        public string packageId { get; set; }
        public long size { get; set; }
        public string sha256 { get; set; }
        public long elapsedMs { get; set; }
        public string builtAt { get; set; }
    }

    public class ProjectData
    {
        public string id { get; set; }
        public string appName { get; set; }
        public string packageId { get; set; }
        public string versionName { get; set; }
        public int versionCode { get; set; }
        public string mode { get; set; }
        public string startUrl { get; set; }
        public string entryFile { get; set; }
        public string orientation { get; set; }
        public bool fullscreen { get; set; }
        public string statusBarColor { get; set; }
        public string navBarColor { get; set; }
        public bool keepScreenOn { get; set; }
        public bool zoomEnabled { get; set; }
        public bool backButtonHistory { get; set; }
        public bool splashEnabled { get; set; }
        public string splashColor { get; set; }
        public int splashDurationMs { get; set; }
        public string customUserAgent { get; set; }
        public bool permInternet { get; set; }
        public bool permCamera { get; set; }
        public bool permAudio { get; set; }
        public bool permLocation { get; set; }
        public bool permVibrate { get; set; }
        public string certFingerprint { get; set; }
        public long createdAt { get; set; }
        public long updatedAt { get; set; }
        public List<BuildRecord> builds { get; set; }

        public ProjectData()
        {
            versionName = "1.0";
            versionCode = 1;
            mode = "local";
            startUrl = "";
            entryFile = "index.html";
            orientation = "auto";
            statusBarColor = "#0B1110";
            navBarColor = "#0B1110";
            splashColor = "#0B1110";
            splashEnabled = true;
            splashDurationMs = 350;
            backButtonHistory = true;
            permInternet = true;
            permVibrate = true;
            customUserAgent = "";
            builds = new List<BuildRecord>();
        }
    }

    public static class StarterTemplates
    {
        public static string GetHtml(string key, string appName)
        {
            string safe = (appName ?? "My App").Replace("<", "&lt;").Replace(">", "&gt;");
            if (key == "clicker")
            {
                return "<!doctype html>\r\n<html lang=\"ru\">\r\n<head>\r\n  <meta charset=\"utf-8\">\r\n  <meta name=\"viewport\" content=\"width=device-width,initial-scale=1,user-scalable=no\">\r\n  <title>" + safe + "</title>\r\n  <style>\r\n    *{box-sizing:border-box}body{margin:0;min-height:100vh;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:22px;background:#0B1110;color:#F2F7F5;font-family:system-ui,sans-serif;padding:24px}\r\n    .score{font-size:68px;font-weight:800;font-variant-numeric:tabular-nums;color:#34D399}\r\n    .orb{width:184px;height:184px;border-radius:50%;border:2px solid rgba(52,211,153,.5);background:radial-gradient(circle at 30% 30%,#34D399,#059669);color:#042216;font-size:24px;font-weight:800;cursor:pointer;transition:transform 85ms ease;box-shadow:0 16px 40px rgba(16,185,129,.28)}\r\n    .orb:active{transform:scale(.91)}\r\n    .meta{color:#9CB3AB;font-size:13px}\r\n  </style>\r\n</head>\r\n<body>\r\n  <div class=\"score\" id=\"s\">0</div>\r\n  <button class=\"orb\" id=\"tap\">TAP</button>\r\n  <div class=\"meta\" id=\"ver\">" + safe + "</div>\r\n  <script>\r\n    let n = +(localStorage.getItem('score') || 0);\r\n    const s = document.getElementById('s');\r\n    s.textContent = n;\r\n    document.getElementById('tap').onclick = () => {\r\n      n++; s.textContent = n; localStorage.setItem('score', n);\r\n      if (window.ApkForge) ApkForge.vibrate(18);\r\n    };\r\n    if (window.ApkForge) document.getElementById('ver').textContent = ApkForge.getAppName() + ' v' + ApkForge.getVersion();\r\n  </script>\r\n</body>\r\n</html>\r\n";
            }
            if (key == "calc")
            {
                return "<!doctype html>\r\n<html lang=\"ru\">\r\n<head>\r\n  <meta charset=\"utf-8\">\r\n  <meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\r\n  <title>" + safe + "</title>\r\n  <style>\r\n    *{box-sizing:border-box}body{margin:0;min-height:100vh;display:flex;flex-direction:column;justify-content:flex-end;background:#0B1110;color:#F2F7F5;font-family:system-ui,sans-serif;padding:18px}\r\n    .disp{font-size:46px;font-weight:700;text-align:right;padding:18px 8px;word-break:break-all;font-variant-numeric:tabular-nums}\r\n    .grid{display:grid;grid-template-columns:repeat(4,1fr);gap:10px}\r\n    button{height:64px;border-radius:16px;border:1px solid rgba(255,255,255,.1);background:#121B19;color:#F2F7F5;font-size:22px;font-weight:600;cursor:pointer}\r\n    button:active{transform:scale(.94)}\r\n    .op{background:#182B25;color:#34D399}.eq{background:#10B981;color:#042216;font-weight:800}\r\n  </style>\r\n</head>\r\n<body>\r\n  <div class=\"disp\" id=\"d\">0</div>\r\n  <div class=\"grid\" id=\"g\"></div>\r\n  <script>\r\n    const keys=['C','(',')','/','7','8','9','*','4','5','6','-','1','2','3','+','0','.','⌫','='];\r\n    let exp=''; const d=document.getElementById('d'); const g=document.getElementById('g');\r\n    keys.forEach(k=>{\r\n      const b=document.createElement('button'); b.textContent=k;\r\n      if('/+-*'.includes(k)) b.className='op'; if(k==='=') b.className='eq';\r\n      b.onclick=()=>{\r\n        if(k==='C') exp='';\r\n        else if(k==='⌫') exp=exp.slice(0,-1);\r\n        else if(k==='='){ try{ exp=String(Function('return ('+(exp||'0')+')')()); }catch{ exp='Err'; } }\r\n        else exp+=k;\r\n        d.textContent=exp||'0';\r\n      };\r\n      g.appendChild(b);\r\n    });\r\n  </script>\r\n</body>\r\n</html>\r\n";
            }
            if (key == "notes")
            {
                return "<!doctype html>\r\n<html lang=\"ru\">\r\n<head>\r\n  <meta charset=\"utf-8\">\r\n  <meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\r\n  <title>" + safe + "</title>\r\n  <style>\r\n    *{box-sizing:border-box}body{margin:0;background:#0B1110;color:#F2F7F5;font-family:system-ui,sans-serif;padding:20px}\r\n    h1{margin:0 0 14px;font-size:22px;color:#34D399}\r\n    .row{display:flex;gap:8px;margin-bottom:14px}\r\n    input{flex:1;padding:12px;border-radius:12px;border:1px solid rgba(255,255,255,.14);background:#121B19;color:#F2F7F5;font-size:15px}\r\n    button{padding:12px 16px;border-radius:12px;border:0;background:#10B981;color:#042216;font-weight:700;cursor:pointer}\r\n    .item{display:flex;justify-content:space-between;align-items:center;padding:12px 14px;border-radius:12px;background:#121B19;border:1px solid rgba(255,255,255,.08);margin-bottom:8px}\r\n    .del{background:rgba(248,113,113,.16);color:#F87171;padding:6px 11px}\r\n  </style>\r\n</head>\r\n<body>\r\n  <h1>" + safe + "</h1>\r\n  <div class=\"row\"><input id=\"inp\" placeholder=\"Новая задача...\"><button id=\"add\">+</button></div>\r\n  <div id=\"list\"></div>\r\n  <script>\r\n    let items = JSON.parse(localStorage.getItem('tasks') || '[]');\r\n    function draw(){\r\n      document.getElementById('list').innerHTML = items.map((t,i) =>\r\n        '<div class=\"item\"><span>' + t.replace(/</g,'&lt;') + '</span><button class=\"del\" onclick=\"rm(' + i + ')\">×</button></div>'\r\n      ).join('');\r\n    }\r\n    window.rm = i => { items.splice(i,1); localStorage.setItem('tasks', JSON.stringify(items)); draw(); };\r\n    document.getElementById('add').onclick = () => {\r\n      const v = inp.value.trim(); if(!v) return;\r\n      items.unshift(v); inp.value=''; localStorage.setItem('tasks', JSON.stringify(items)); draw();\r\n    };\r\n    draw();\r\n  </script>\r\n</body>\r\n</html>\r\n";
            }
            if (key == "timer")
            {
                return "<!doctype html>\r\n<html lang=\"ru\">\r\n<head>\r\n  <meta charset=\"utf-8\">\r\n  <meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\r\n  <title>" + safe + "</title>\r\n  <style>\r\n    *{box-sizing:border-box}body{margin:0;min-height:100vh;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:20px;background:#0B1110;color:#F2F7F5;font-family:system-ui,sans-serif;padding:24px}\r\n    .time{font-size:64px;font-weight:800;font-variant-numeric:tabular-nums;color:#34D399}\r\n    .row{display:flex;gap:12px}\r\n    button{padding:13px 24px;border-radius:14px;border:1px solid rgba(255,255,255,.12);background:#121B19;color:#F2F7F5;font-size:16px;font-weight:700;cursor:pointer}\r\n    .pri{background:#10B981;color:#042216;border:0}\r\n  </style>\r\n</head>\r\n<body>\r\n  <div class=\"time\" id=\"t\">25:00</div>\r\n  <div class=\"row\"><button class=\"pri\" id=\"go\">Старт</button><button id=\"rst\">Сброс</button></div>\r\n  <script>\r\n    let sec=1500, tm=null; const el=document.getElementById('t');\r\n    function draw(){ el.textContent = String(Math.floor(sec/60)).padStart(2,'0')+':'+String(sec%60).padStart(2,'0'); }\r\n    document.getElementById('go').onclick=()=>{\r\n      if(tm){ clearInterval(tm); tm=null; go.textContent='Старт'; return; }\r\n      go.textContent='Пауза';\r\n      tm=setInterval(()=>{ if(sec>0){ sec--; draw(); } else { clearInterval(tm); tm=null; if(window.ApkForge) ApkForge.vibrate(250); } },1000);\r\n    };\r\n    document.getElementById('rst').onclick=()=>{ clearInterval(tm); tm=null; sec=1500; go.textContent='Старт'; draw(); };\r\n  </script>\r\n</body>\r\n</html>\r\n";
            }
            if (key == "url")
            {
                return "<!doctype html>\r\n<html lang=\"ru\">\r\n<head>\r\n  <meta charset=\"utf-8\">\r\n  <meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\r\n  <title>" + safe + "</title>\r\n  <style>body{margin:0;min-height:100vh;display:grid;place-items:center;background:#0B1110;color:#F2F7F5;font-family:system-ui,sans-serif;text-align:center;padding:24px}h2{color:#34D399}p{color:#9CB3AB}button{padding:12px 20px;border-radius:12px;border:0;background:#10B981;color:#042216;font-weight:700}</style>\r\n</head>\r\n<body><div><h2>Нет подключения к сети</h2><p>Проверьте интернет и попробуйте снова.</p><button onclick=\"location.reload()\">Повторить</button></div></body>\r\n</html>\r\n";
            }
            return "<!doctype html>\r\n<html lang=\"ru\">\r\n<head>\r\n  <meta charset=\"utf-8\">\r\n  <meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\r\n  <title>" + safe + "</title>\r\n  <style>\r\n    *{box-sizing:border-box}\r\n    body{margin:0;min-height:100vh;display:grid;place-items:center;background:#0B1110;color:#F2F7F5;font-family:system-ui,sans-serif;padding:24px}\r\n    .card{max-width:380px;width:100%;padding:28px;border-radius:20px;background:#121B19;border:1px solid rgba(255,255,255,.12);text-align:center}\r\n    h1{margin:0 0 8px;font-size:24px;color:#34D399}\r\n    p{margin:0 0 20px;color:#9CB3AB;line-height:1.5}\r\n    button{width:100%;padding:13px 18px;border-radius:12px;border:0;background:#10B981;color:#042216;font-size:15px;font-weight:700;cursor:pointer}\r\n    button:active{transform:scale(.96)}\r\n  </style>\r\n</head>\r\n<body>\r\n  <div class=\"card\">\r\n    <h1>" + safe + "</h1>\r\n    <p>Офлайн Android-приложение, собранное в ApkForge.</p>\r\n    <button onclick=\"ping()\">Проверить нативный мост</button>\r\n  </div>\r\n  <script>\r\n    function ping(){\r\n      if(window.ApkForge){\r\n        ApkForge.vibrate(25);\r\n        ApkForge.showToast(ApkForge.getAppName() + ' v' + ApkForge.getVersion());\r\n      } else {\r\n        alert('" + safe + "');\r\n      }\r\n    }\r\n  </script>\r\n</body>\r\n</html>\r\n";
        }
    }
}
