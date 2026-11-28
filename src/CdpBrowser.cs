using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace QuarkCookie
{
    /// <summary>
    /// 系统浏览器兜底方案：不依赖 WebView2 运行时，
    /// 用系统已装的 Edge / Chrome 打开登录页，通过本地调试端口读取 Cookie。
    /// </summary>
    internal class CdpBrowser : IDisposable
    {
        private Process _proc;
        private ClientWebSocket _ws;
        private int _msgId;
        private readonly string _profileDir;
        private readonly string _browserPath;

        public int Port { get; private set; }
        public bool Ready { get; private set; }

        public CdpBrowser()
        {
            _profileDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "QuarkCookieApp", "BrowserProfile");
            _browserPath = FindBrowser();
        }

        public static bool IsBrowserAvailable()
        {
            return FindBrowser() != null;
        }

        private static string FindBrowser()
        {
            var candidates = new List<string>();
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            candidates.Add(Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"));
            candidates.Add(Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe"));
            candidates.Add(Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"));
            candidates.Add(Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe"));
            candidates.Add(Path.Combine(local, @"Google\Chrome\Application\chrome.exe"));

            foreach (var c in candidates)
                if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c;
            return null;
        }

        private static int GetFreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int p = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return p;
        }

        public async Task<bool> StartAsync()
        {
            if (_browserPath == null) return false;

            Directory.CreateDirectory(_profileDir);
            Port = GetFreePort();

            var args = string.Join(" ", new[]
            {
                $"--user-data-dir=\"{_profileDir}\"",
                $"--remote-debugging-port={Port}",
                "--remote-debugging-address=127.0.0.1",
                "--no-first-run",
                "--no-default-browser-check",
                "--disable-features=Translate",
                "--app=https://pan.quark.cn/"
            });

            var psi = new ProcessStartInfo(_browserPath, args)
            {
                UseShellExecute = false,
                CreateNoWindow = false
            };
            _proc = Process.Start(psi);

            for (int i = 0; i < 120; i++)
            {
                await Task.Delay(250);
                var ver = await GetVersionAsync();
                if (ver != null)
                {
                    Ready = true;
                    Program.Log("CDP_READY " + ver);
                    return true;
                }
                if (_proc != null && _proc.HasExited) break;
            }
            return false;
        }

        private async Task<string> GetVersionAsync()
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create($"http://127.0.0.1:{Port}/json/version");
                req.Timeout = 1500;
                req.Proxy = null;
                using (var resp = (HttpWebResponse)await req.GetResponseAsync())
                using (var sr = new StreamReader(resp.GetResponseStream()))
                    return await sr.ReadToEndAsync();
            }
            catch
            {
                return null;
            }
        }

        private async Task<string> GetWsUrlAsync()
        {
            var json = await GetVersionAsync();
            if (json == null) return null;
            int i = json.IndexOf("\"webSocketDebuggerUrl\"", StringComparison.Ordinal);
            if (i < 0) return null;
            int q1 = json.IndexOf('"', json.IndexOf(':', i) + 1);
            int q2 = json.IndexOf('"', q1 + 1);
            if (q1 < 0 || q2 < 0) return null;
            return json.Substring(q1 + 1, q2 - q1 - 1);
        }

        private async Task EnsureConnectedAsync()
        {
            if (_ws != null && _ws.State == WebSocketState.Open) return;

            _ws?.Dispose();
            _ws = new ClientWebSocket();
            _ws.Options.Proxy = null;

            string url = await GetWsUrlAsync();
            if (url == null) throw new InvalidOperationException("调试端口未就绪");

            await _ws.ConnectAsync(new Uri(url), CancellationToken.None);
        }

        public async Task<string> GetCookiesJsonAsync()
        {
            await EnsureConnectedAsync();

            int id = ++_msgId;
            string payload = "{\"id\":" + id + ",\"method\":\"Storage.getCookies\",\"params\":{}}";
            var bytes = Encoding.UTF8.GetBytes(payload);
            await _ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);

            var buf = new byte[512 * 1024];
            for (int k = 0; k < 200; k++)
            {
                var sb = new StringBuilder();
                WebSocketReceiveResult r;
                do
                {
                    r = await _ws.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None);
                    if (r.MessageType == WebSocketMessageType.Close) return null;
                    sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
                } while (!r.EndOfMessage);

                string msg = sb.ToString();
                if (msg.Contains("\"id\":" + id)) return msg;
            }
            return null;
        }

        public void CloseBrowser()
        {
            try
            {
                if (_proc != null && !_proc.HasExited)
                {
                    _proc.CloseMainWindow();
                    if (!_proc.WaitForExit(2500)) _proc.Kill();
                }
            }
            catch { }
        }

        public void Dispose()
        {
            try { _ws?.Dispose(); } catch { }
            CloseBrowser();
            try { if (_proc != null) _proc.Dispose(); } catch { }
        }
    }
}
