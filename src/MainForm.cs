using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using static QuarkCookie.Program;

namespace QuarkCookie
{
    internal class MainForm : Form
    {
        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HTCAPTION = 0x2;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

        private WebView2 _web;
        private Panel _loginPanel;
        private Panel _resultPanel;
        private RoundPanel _webCard;
        private RoundPanel _cookieCard;
        private TextBox _cookieBox;
        private Label _statusLabel;
        private Dot _statusDot;
        private RoundedButton _copyBtn;
        private Label _copyHint;
        private Label _subTitle;
        private System.Windows.Forms.Timer _pollTimer;
        private System.Windows.Forms.Timer _pulseTimer;
        private bool _busy;
        private bool _captured;
        private string _cookie = "";
        private bool _pulseOn;
        private Panel _overlay;
        private Label _ovTitle;
        private Label _ovDetail;
        private RoundedButton _ovButton;
        private CdpBrowser _cdp;
        private IconButton _maxBtn;
        private Rectangle _restoreBounds;
        private bool _useCdp;

        private readonly bool _forceTopMost;

        public MainForm(bool forceTopMost = false)
        {
            _forceTopMost = forceTopMost;
            Text = "夸克 Cookie";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(900, 660);
            MinimumSize = new Size(620, 520);
            ResizeRedraw = true;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            Font = Theme.FontBody;
            KeyPreview = true;

            BuildTitleBar();
            BuildLoginPanel();
            BuildResultPanel();
            BuildOverlay();

            Load += OnLoadAsync;
            Shown += (s2, e2) =>
            {
                Log($"SHOWN bounds={Bounds} visible={Visible} state={WindowState} screen={Screen.FromControl(this).Bounds}");
                TopMost = true;
                Activate();
                if (_forceTopMost) return;
                var t = new System.Windows.Forms.Timer { Interval = 900 };
                t.Tick += (a, b) => { t.Stop(); t.Dispose(); TopMost = false; };
                t.Start();
            };
            Resize += (s, e) => ApplyRoundRegion();
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        private void ApplyRoundRegion()
        {
            if (WindowState == FormWindowState.Minimized) return;
            if (WindowState == FormWindowState.Maximized) { Region = null; return; }
            using (var path = Theme.RoundRect(new Rectangle(0, 0, Width, Height), 14))
                Region = new Region(path);
        }

        // ---------------- 标题栏 ----------------
        /// <summary>
        /// 只保留夸克登录卡片并居中显示：隐藏页面其余部分，按实测偏移校正位置，
        /// 并持续复检（二维码刷新会导致节点重绘）。找不到卡片时退回整页显示。
        /// </summary>
        private const string FocusLoginJs = @"
(function(){
  if (window.__qcFocus) return;
  window.__qcFocus = true;

  function apply(){
    var modal = document.querySelector('[class*=""LoginComponent--modal""]');
    if(!modal){ document.documentElement.style.overflow='auto'; return; }

    // 隐藏同层其它节点，只留登录卡片这条链
    var n = modal;
    while(n && n.parentElement){
      var p = n.parentElement, kids = p.children;
      for(var i=0;i<kids.length;i++){
        var c = kids[i];
        if(c===n || c.contains(modal)) continue;
        c.style.setProperty('display','none','important');
      }
      n = p;
    }

    // 先归零再按实测偏移居中，兼容存在 transform 祖先的情况
    modal.style.setProperty('position','fixed','important');
    modal.style.setProperty('left','0px','important');
    modal.style.setProperty('top','0px','important');
    modal.style.setProperty('right','auto','important');
    modal.style.setProperty('bottom','auto','important');
    modal.style.setProperty('margin','0','important');
    modal.style.setProperty('transform','none','important');
    modal.style.setProperty('z-index','2147483600','important');

    var r = modal.getBoundingClientRect();
    // 随窗口自适应放大，但不过度拉伸
    var scale = Math.min(window.innerWidth / (r.width + 160), window.innerHeight / (r.height + 160), 1.7);
    if (!isFinite(scale) || scale < 1) scale = 1;
    modal.style.setProperty('transform-origin','50% 50%','important');
    modal.style.setProperty('transform','scale(' + scale + ')','important');

    // transform 围绕元素中心缩放，所以按未缩放时的中心对齐视口中心
    var dx = window.innerWidth  / 2 - r.width  / 2 - r.x;
    var dy = window.innerHeight / 2 - r.height / 2 - r.y;
    modal.style.setProperty('left', dx + 'px','important');
    modal.style.setProperty('top',  dy + 'px','important');

    document.documentElement.style.setProperty('overflow','hidden','important');
    document.body.style.setProperty('overflow','hidden','important');
    document.body.style.setProperty('background','#F4F5F7','important');
  }

  function start(){
    apply();
    // 二维码刷新 / 组件重绘后重新校正
    setInterval(apply, 1500);
    window.addEventListener('resize', apply);
  }

  if(document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start);
  else start();
})();
";

        private void BuildTitleBar()
        {
            var bar = new Panel { Location = new Point(0, 0), Size = new Size(ClientSize.Width, 46), BackColor = Theme.Bg };
            bar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            bar.MouseDown += DragWindow;
            Controls.Add(bar);

            var logo = new LogoMark { Location = new Point(18, 13), Size = new Size(20, 20) };
            logo.MouseDown += DragWindow;
            bar.Controls.Add(logo);

            var title = new Label
            {
                Text = "夸克 Cookie",
                Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold),
                ForeColor = Theme.Text,
                AutoSize = false,
                Location = new Point(46, 0),
                Size = new Size(200, 46),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            title.MouseDown += DragWindow;
            bar.Controls.Add(title);

            var close = new IconButton { Mode = IconButton.Kind.Close, Size = new Size(26, 26) };
            close.Location = new Point(ClientSize.Width - 44, 10);
            close.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            close.Click += (s, e) => Close();
            bar.Controls.Add(close);

            var maxi = new IconButton { Mode = IconButton.Kind.Maximize, Size = new Size(26, 26) };
            maxi.Location = new Point(ClientSize.Width - 76, 10);
            maxi.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            maxi.Click += (s, e) => ToggleMaximize();
            bar.Controls.Add(maxi);
            _maxBtn = maxi;

            var min = new IconButton { Mode = IconButton.Kind.Minimize, Size = new Size(26, 26) };
            min.Location = new Point(ClientSize.Width - 108, 10);
            min.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            min.Click += (s, e) => WindowState = FormWindowState.Minimized;
            bar.Controls.Add(min);

            // 双击标题栏最大化 / 还原
            EventHandler dbl = (s2, e2) =>
            {
                if (e2 is MouseEventArgs me && me.Button == MouseButtons.Left && me.Clicks == 2)
                    ToggleMaximize();
            };
            bar.DoubleClick += dbl;
            logo.DoubleClick += dbl;
            title.DoubleClick += dbl;
        }

        private void ToggleMaximize()
        {
            if (WindowState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Normal;
                if (_restoreBounds.Width > 0) Bounds = _restoreBounds;
            }
            else
            {
                _restoreBounds = Bounds;
                WindowState = FormWindowState.Maximized;
            }
            if (_maxBtn != null)
                _maxBtn.Mode = WindowState == FormWindowState.Maximized
                    ? IconButton.Kind.Restore : IconButton.Kind.Maximize;
            ApplyRoundRegion();
        }

        // 无边框窗口的八向缩放
        private const int WM_NCHITTEST = 0x0084;
        private const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != WM_NCHITTEST) return;
            if (WindowState == FormWindowState.Maximized) return;

            var p = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF,
                                            (m.LParam.ToInt32() >> 16) & 0xFFFF));
            int g = 6;
            bool left = p.X <= g, right = p.X >= ClientSize.Width - g;
            bool top = p.Y <= g, bottom = p.Y >= ClientSize.Height - g;

            int hit = 0;
            if (left && top) hit = HTTOPLEFT;
            else if (right && top) hit = HTTOPRIGHT;
            else if (left && bottom) hit = HTBOTTOMLEFT;
            else if (right && bottom) hit = HTBOTTOMRIGHT;
            else if (left) hit = HTLEFT;
            else if (right) hit = HTRIGHT;
            else if (top) hit = HTTOP;
            else if (bottom) hit = HTBOTTOM;

            if (hit != 0) m.Result = (IntPtr)hit;
        }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
        }

        // ---------------- 登录页 ----------------
        private void BuildLoginPanel()
        {
            _loginPanel = new Panel
            {
                Location = new Point(18, 54),
                Size = new Size(ClientSize.Width - 36, ClientSize.Height - 72),
                BackColor = Color.Transparent
            };
            _loginPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_loginPanel);

            _webCard = new RoundPanel
            {
                Location = new Point(0, 0),
                Size = new Size(_loginPanel.Width, _loginPanel.Height - 46),
                Radius = 12,
                FillColor = Color.White,
                StrokeColor = Theme.Border
            };
            _webCard.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _loginPanel.Controls.Add(_webCard);

            const int inset = 12;
            _web = new WebView2
            {
                Location = new Point(inset, inset),
                Size = new Size(_webCard.Width - inset * 2, _webCard.Height - inset * 2),
                DefaultBackgroundColor = Color.White
            };
            _web.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _webCard.Controls.Add(_web);

            _statusDot = new Dot { Location = new Point(2, 0), Size = new Size(14, 24), DotColor = Theme.Warn };
            _statusDot.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            _loginPanel.Controls.Add(_statusDot);
            _statusDot.Location = new Point(2, _loginPanel.Height - 34);

            _statusLabel = new Label
            {
                Text = "正在启动…",
                Font = Theme.FontSmall,
                ForeColor = Theme.SubText,
                AutoSize = false,
                Location = new Point(22, _loginPanel.Height - 40),
                Size = new Size(420, 30),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            _statusLabel.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            _loginPanel.Controls.Add(_statusLabel);

            var hint = new Label
            {
                Text = "登录成功后自动识别并复制 Cookie",
                Font = Theme.FontSmall,
                ForeColor = ColorTranslator.FromHtml("#B0B5BD"),
                AutoSize = false,
                Location = new Point(_loginPanel.Width - 300, _loginPanel.Height - 40),
                Size = new Size(300, 30),
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = Color.Transparent
            };
            hint.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            _loginPanel.Controls.Add(hint);
        }

        // ---------------- 结果页 ----------------
        private void BuildResultPanel()
        {
            _resultPanel = new Panel
            {
                Location = new Point(18, 54),
                Size = new Size(ClientSize.Width - 36, ClientSize.Height - 72),
                BackColor = Color.Transparent,
                Visible = false
            };
            _resultPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_resultPanel);

            var card = new RoundPanel
            {
                Location = new Point(0, 0),
                Size = new Size(_resultPanel.Width, _resultPanel.Height - 46),
                Radius = 12,
                FillColor = Color.White,
                StrokeColor = Theme.Border
            };
            card.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _resultPanel.Controls.Add(card);

            var badge = new CheckBadge { Location = new Point(34, 34), Size = new Size(44, 44) };
            card.Controls.Add(badge);

            var title = new Label
            {
                Text = "Cookie 已获取",
                Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold),
                ForeColor = Theme.Text,
                AutoSize = true,
                Location = new Point(92, 34),
                BackColor = Color.Transparent
            };
            card.Controls.Add(title);

            _subTitle = new Label
            {
                Text = "登录态已识别",
                Font = Theme.FontSmall,
                ForeColor = Theme.SubText,
                AutoSize = true,
                Location = new Point(94, 66),
                BackColor = Color.Transparent
            };
            card.Controls.Add(_subTitle);

            _cookieCard = new RoundPanel
            {
                Location = new Point(34, 108),
                Size = new Size(card.Width - 34 - 34 - 152, card.Height - 108 - 74),
                Radius = 10,
                FillColor = ColorTranslator.FromHtml("#FAFBFC"),
                StrokeColor = Theme.Border
            };
            _cookieCard.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            card.Controls.Add(_cookieCard);

            _cookieBox = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = ColorTranslator.FromHtml("#FAFBFC"),
                ForeColor = ColorTranslator.FromHtml("#3A4048"),
                Font = Theme.FontMono,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                Location = new Point(14, 14),
                Size = new Size(_cookieCard.Width - 28, _cookieCard.Height - 28)
            };
            _cookieBox.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _cookieCard.Controls.Add(_cookieBox);

            _copyBtn = new RoundedButton
            {
                Text = "一键复制",
                Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold),
                Size = new Size(136, 46),
                Radius = 10
            };
            _copyBtn.Location = new Point(card.Width - 34 - 136, 108);
            _copyBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _copyBtn.Click += (s, e) => DoCopy(true);
            card.Controls.Add(_copyBtn);

            _copyHint = new Label
            {
                Text = "已自动复制到剪贴板",
                Font = Theme.FontSmall,
                ForeColor = Theme.Success,
                AutoSize = false,
                Size = new Size(136, 24),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent
            };
            _copyHint.Location = new Point(card.Width - 34 - 136, 162);
            _copyHint.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            card.Controls.Add(_copyHint);

            var again = new LinkLabel2
            {
                Text = "重新获取",
                Font = Theme.FontSmall,
                Size = new Size(80, 24)
            };
            again.Location = new Point(card.Width - 34 - 136, 196);
            again.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            again.Click += (s, e) => BackToLogin();
            card.Controls.Add(again);
        }

        // ---------------- 生命周期 ----------------
        private async void OnLoadAsync(object sender, EventArgs e)
        {
            ApplyRoundRegion();
            _pollTimer = new System.Windows.Forms.Timer { Interval = 1200 };
            _pollTimer.Tick += async (a, b) => await PollAsync();

            _pulseTimer = new System.Windows.Forms.Timer { Interval = 700 };
            _pulseTimer.Tick += (a, b) =>
            {
                _pulseOn = !_pulseOn;
                if (!_captured && _statusDot != null)
                    _statusDot.DotColor = _pulseOn ? Theme.Warn : ColorTranslator.FromHtml("#FDD9A0");
            };
            _pulseTimer.Start();

            await InitWebViewAsync();
        }

        private async Task InitWebViewAsync()
        {
            try
            {
                SetStatus("正在启动浏览器内核…", Theme.Warn);
                string udf = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "QuarkCookieApp", "WebView2");
                var env = await CoreWebView2Environment.CreateAsync(null, udf);
                await _web.EnsureCoreWebView2Async(env);

                var core = _web.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;

                core.NavigationCompleted += async (s, a) =>
                {
                    Log($"NAV_DONE ok={a.IsSuccess} status={a.HttpStatusCode} url={core.Source}");
                    SetStatus("请在窗口内登录夸克网盘", Theme.Warn);
                    await PollAsync();
                };

                Log("WEBVIEW_READY ver=" + core.Environment.BrowserVersionString);

                string js = FocusLoginJs;
                await core.AddScriptToExecuteOnDocumentCreatedAsync(js);

                core.Navigate("https://pan.quark.cn/");
                if (_pollTimer != null) _pollTimer.Start();
            }
            catch (Exception ex)
            {
                Log("WEBVIEW_FAIL: " + ex);

                // 不要求用户安装任何东西：直接用系统已有的 Edge / Chrome 打开登录页
                await StartFallbackBrowserAsync();
            }
        }

        // ---------------- 运行环境引导层 ----------------
        private void BuildOverlay()
        {
            _overlay = new Panel
            {
                Location = new Point(18, 54),
                Size = new Size(ClientSize.Width - 36, ClientSize.Height - 72),
                BackColor = Color.Transparent,
                Visible = false
            };
            _overlay.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_overlay);

            var card = new RoundPanel
            {
                Location = new Point(0, 0),
                Size = new Size(_overlay.Width, _overlay.Height - 46),
                Radius = 12,
                FillColor = Color.White,
                StrokeColor = Theme.Border
            };
            card.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _overlay.Controls.Add(card);

            EventHandler relayout = (s3, e3) =>
            {
                int total = 40 + 12 + 70 + 26 + 44; // 标题 + 间距 + 说明 + 间距 + 按钮
                int top = Math.Max(60, (card.Height - total) / 2);
                _ovTitle.Location = new Point(60, top);
                _ovTitle.Size = new Size(card.Width - 120, 40);
                _ovDetail.Location = new Point(70, top + 52);
                _ovDetail.Size = new Size(card.Width - 140, 70);
                _ovButton.Location = new Point((card.Width - 160) / 2, top + 148);
            };
            card.SizeChanged += relayout;
            card.Resize += relayout;

            _ovTitle = new Label
            {
                Text = "还差一步",
                Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold),
                ForeColor = Theme.Text,
                AutoSize = false,
                Size = new Size(card.Width - 120, 40),
                Location = new Point(60, 120),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent
            };
            _ovTitle.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            card.Controls.Add(_ovTitle);

            _ovDetail = new Label
            {
                Text = "",
                Font = new Font("Microsoft YaHei UI", 9.5f),
                ForeColor = Theme.SubText,
                AutoSize = false,
                Size = new Size(card.Width - 140, 70),
                Location = new Point(70, 168),
                TextAlign = ContentAlignment.TopCenter,
                BackColor = Color.Transparent
            };
            _ovDetail.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            card.Controls.Add(_ovDetail);

            _ovButton = new RoundedButton
            {
                Text = "重试",
                Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold),
                Size = new Size(160, 44),
                Radius = 10
            };
            _ovButton.Location = new Point((card.Width - 160) / 2, 264);
            _ovButton.Anchor = AnchorStyles.Top;
            _ovButton.Click += async (s2, e2) => await OverlayActionAsync();
            card.Controls.Add(_ovButton);
            card.SizeChanged += relayout;
        }

        private void ShowOverlay(string title, string detail, string button)
        {
            if (_ovTitle != null) _ovTitle.Text = title;
            if (_ovDetail != null) _ovDetail.Text = detail;
            if (_ovButton != null) { _ovButton.Text = button; _ovButton.Enabled = true; }
            if (_overlay != null)
            {
                _overlay.Visible = true;
                _overlay.BringToFront();
            }
        }

        private void HideOverlay()
        {
            if (_overlay != null) _overlay.Visible = false;
        }

        private async Task OverlayActionAsync()
        {
            HideOverlay();
            if (_useCdp)
            {
                if (_cdp != null) { _cdp.Dispose(); _cdp = null; }
                await StartFallbackBrowserAsync();
            }
            else
            {
                await InitWebViewAsync();
            }
        }

        private Panel _fallbackCard;

        /// <summary>
        /// 零安装兜底：用系统自带 Edge/Chrome 打开登录页，通过本地调试端口读取 Cookie。
        /// </summary>
        private async Task StartFallbackBrowserAsync()
        {
            if (!CdpBrowser.IsBrowserAvailable())
            {
                SetStatus("未找到可用的浏览器", ColorTranslator.FromHtml("#F04438"));
                ShowOverlay("没有可用的浏览器",
                    "系统里没有找到 Edge 或 Chrome。\n请确认系统浏览器可用后点重试。", "重试");
                return;
            }

            SetStatus("正在用系统浏览器打开登录页…", Theme.Warn);
            _useCdp = true;

            if (_cdp == null) _cdp = new CdpBrowser();
            bool ok = await _cdp.StartAsync();

            if (!ok)
            {
                SetStatus("浏览器启动失败", ColorTranslator.FromHtml("#F04438"));
                ShowOverlay("启动失败",
                    "系统浏览器没有正常响应。\n请重试，或手动打开 pan.quark.cn 登录后点重试。", "重试");
                return;
            }

            if (_webCard != null) _webCard.Visible = false;
            ShowFallbackPlaceholder();
            SetStatus("请在弹出的浏览器窗口中登录夸克网盘", Theme.Warn);
            if (_pollTimer != null) _pollTimer.Start();
        }

        private void ShowFallbackPlaceholder()
        {
            if (_fallbackCard != null) { _fallbackCard.Visible = true; return; }

            _fallbackCard = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(_loginPanel.Width, _loginPanel.Height - 46),
                BackColor = Color.Transparent
            };
            _fallbackCard.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _loginPanel.Controls.Add(_fallbackCard);
            _fallbackCard.BringToFront();

            var card = new RoundPanel
            {
                Location = new Point(0, 0),
                Size = new Size(_fallbackCard.Width, _fallbackCard.Height),
                Radius = 12,
                FillColor = Color.White,
                StrokeColor = Theme.Border
            };
            card.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _fallbackCard.Controls.Add(card);

            var icon = new CheckBadge { Location = new Point(40, 44), Size = new Size(38, 38) };
            card.Controls.Add(icon);

            var title = new Label
            {
                Text = "登录窗口已弹出",
                Font = new Font("Microsoft YaHei UI", 13.5f, FontStyle.Bold),
                ForeColor = Theme.Text,
                AutoSize = true,
                Location = new Point(92, 44),
                BackColor = Color.Transparent
            };
            card.Controls.Add(title);

            var desc = new Label
            {
                Text = "已用系统浏览器打开夸克网盘登录页。\n完成登录后，这里会自动显示 Cookie。",
                Font = new Font("Microsoft YaHei UI", 9.5f),
                ForeColor = Theme.SubText,
                AutoSize = false,
                Size = new Size(card.Width - 120, 54),
                Location = new Point(94, 80),
                BackColor = Color.Transparent
            };
            card.Controls.Add(desc);

            var tip = new Label
            {
                Text = "没看到浏览器窗口？可能被其他窗口挡住了，检查任务栏。",
                Font = Theme.FontSmall,
                ForeColor = ColorTranslator.FromHtml("#A9AFB8"),
                AutoSize = false,
                Size = new Size(card.Width - 120, 24),
                Location = new Point(94, 140),
                BackColor = Color.Transparent
            };
            card.Controls.Add(tip);
        }

        private void SetStatus(string text, Color color)
        {
            if (_statusLabel != null) _statusLabel.Text = text;
            if (_statusDot != null) _statusDot.DotColor = color;
        }

        // ---------------- 抓取 ----------------
        private async Task PollAsync()
        {
            if (_captured || _busy) return;

            string json = null;
            if (_useCdp)
            {
                if (_cdp == null || !_cdp.Ready) return;
                _busy = true;
                try { json = await _cdp.GetCookiesJsonAsync(); }
                catch { json = null; }
                finally { _busy = false; }
            }
            else
            {
                var core = _web?.CoreWebView2;
                if (core == null) return;
                _busy = true;
                try { json = await core.CallDevToolsProtocolMethodAsync("Storage.getCookies", "{}"); }
                catch { json = null; }
                finally { _busy = false; }
            }

            if (json == null) return;

            try
            {
                var cookie = ParseCookies(json, out int count, out bool loggedIn);
                if (loggedIn && !string.IsNullOrEmpty(cookie))
                {
                    _captured = true;
                    _cookie = cookie;
                    if (_pollTimer != null) _pollTimer.Stop();
                    if (_pulseTimer != null) _pulseTimer.Stop();
                    ShowResult(count);
                    DoCopy(false);
                    if (_useCdp && _cdp != null) _cdp.CloseBrowser();
                }
            }
            catch
            {
                // 忽略轮询期的临时异常
            }
            finally
            {
                _busy = false;
            }
        }

        private static string ParseCookies(string json, out int count, out bool loggedIn)
        {
            count = 0;
            loggedIn = false;
            var order = new List<string>();
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            using (var doc = JsonDocument.Parse(json))
            {
                JsonElement root = doc.RootElement;
                // WebView2 返回的是 result 本体；CDP 原始消息多一层 result
                if (!root.TryGetProperty("cookies", out JsonElement arr) &&
                    root.TryGetProperty("result", out JsonElement res) &&
                    res.TryGetProperty("cookies", out arr))
                {
                    // 已定位到 cookies
                }
                if (arr.ValueKind != JsonValueKind.Array) return "";

                foreach (var c in arr.EnumerateArray())
                {
                    string domain = c.TryGetProperty("domain", out var d) ? (d.GetString() ?? "") : "";
                    if (!domain.Contains("quark.cn")) continue;

                    string name = c.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "";
                    if (string.IsNullOrEmpty(name)) continue;

                    if (c.TryGetProperty("expires", out var exp))
                    {
                        double e = exp.GetDouble();
                        if (e > 0 && e < now) continue;
                    }

                    string value = c.TryGetProperty("value", out var v) ? (v.GetString() ?? "") : "";
                    if (!map.ContainsKey(name)) order.Add(name);
                    map[name] = value;

                    if (name == "__puus" || name == "__pus") loggedIn = true;
                }
            }

            count = order.Count;
            var parts = new List<string>(count);
            foreach (var k in order) parts.Add(k + "=" + map[k]);
            return string.Join("; ", parts);
        }

        private void ShowResult(int count)
        {
            _subTitle.Text = $"共 {count} 项 Cookie · 登录态完整";
            _cookieBox.Text = _cookie;
            _loginPanel.Visible = false;
            _resultPanel.Visible = true;
            _resultPanel.BringToFront();
            _copyHint.Text = "已自动复制到剪贴板";
            _copyHint.ForeColor = Theme.Success;
            _copyBtn.Text = "一键复制";
        }

        private void DoCopy(bool manual)
        {
            if (string.IsNullOrEmpty(_cookie)) return;
            try
            {
                Clipboard.SetText(_cookie);
                _copyHint.Text = "已复制到剪贴板";
                _copyHint.ForeColor = Theme.Success;
                if (manual)
                {
                    _copyBtn.Text = "已复制";
                    var rt = new System.Windows.Forms.Timer { Interval = 1500 };
                    rt.Tick += (a2, b2) => { rt.Stop(); rt.Dispose(); if (!IsDisposed) _copyBtn.Text = "一键复制"; };
                    rt.Start();
                }
            }
            catch
            {
                _copyHint.Text = "复制失败，请手动选择";
                _copyHint.ForeColor = ColorTranslator.FromHtml("#F04438");
            }
        }

        private void BackToLogin()
        {
            _captured = false;
            _cookie = "";
            _cookieBox.Text = "";
            _resultPanel.Visible = false;
            _loginPanel.Visible = true;
            if (_fallbackCard != null) _fallbackCard.Visible = false;
            _copyBtn.Text = "一键复制";
            if (_pulseTimer != null) _pulseTimer.Start();

            if (_useCdp)
            {
                SetStatus("正在重新打开登录页…", Theme.Warn);
                if (_cdp != null) { _cdp.Dispose(); _cdp = null; }
                var t = new System.Windows.Forms.Timer { Interval = 100 };
                t.Tick += async (a, b) =>
                {
                    t.Stop(); t.Dispose();
                    await StartFallbackBrowserAsync();
                };
                t.Start();
                return;
            }

            SetStatus("请在窗口内登录夸克网盘", Theme.Warn);
            if (_pollTimer != null) _pollTimer.Start();
            try { _web.CoreWebView2?.Navigate("https://pan.quark.cn/"); } catch { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _pollTimer?.Stop();
            _pulseTimer?.Stop();
            try { _cdp?.Dispose(); } catch { }
            try { _web?.Dispose(); } catch { }
            base.OnFormClosed(e);
        }
    }

    internal class LogoMark : Control
    {
        public LogoMark()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Theme.RoundRect(r, 6))
            using (var b = new LinearGradientBrush(r, ColorTranslator.FromHtml("#4A80FF"),
                       ColorTranslator.FromHtml("#2F6BFF"), 45f))
                g.FillPath(b, path);

            using (var p = new Pen(Color.White, 2.2f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                float s = Width;
                g.DrawArc(p, s * 0.28f, s * 0.28f, s * 0.44f, s * 0.44f, 40, 280);
                g.DrawLine(p, s * 0.68f, s * 0.5f, s * 0.86f, s * 0.5f);
            }
        }
    }
}
