using System;
using System.Drawing;
using System.Net.Http;
using System.Windows.Forms;

namespace IpFloatingWindow
{
    public partial class Form1 : Form
    {
        private Label? ipLabel;
        private System.Windows.Forms.Timer? refreshTimer;
        private readonly HttpClient httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        private bool isDraggable = false;
        private bool isDragging = false;
        private Point dragStartPoint;
        private NotifyIcon? notifyIcon;
        private bool isRefreshing = false; // 防止重复刷新

        public Form1()
        {
            InitializeComponent();
            // 添加 User-Agent(伪装浏览器)
            httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

            this.Load += Form1_Load!;
            this.Shown += Form1_Shown!;
        }

        private void Form1_Load(object? sender, EventArgs e)
        {
            // ---- 窗口设置 ----
            this.FormBorderStyle = FormBorderStyle.None;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.BackColor = Color.Black;
            this.Opacity = 0.4;
            this.AutoSize = true;
            this.AutoSizeMode = AutoSizeMode.GrowAndShrink;

            // ---- IP 标签 ----
            ipLabel = new Label
            {
                AutoSize = true,
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Font = new Font("微软雅黑", 12, FontStyle.Bold),
                Padding = new Padding(10),
                Text = "正在获取 IP 信息..."
            };
            this.Controls.Add(ipLabel);

            // ---- 鼠标事件(窗体和 Label)----
            this.MouseDown += Form1_MouseDown;
            this.MouseMove += Form1_MouseMove;
            this.MouseUp += Form1_MouseUp;
            ipLabel.MouseDown += Form1_MouseDown;
            ipLabel.MouseMove += Form1_MouseMove;
            ipLabel.MouseUp += Form1_MouseUp;

            // ---- 定时器 ----
            refreshTimer = new System.Windows.Forms.Timer { Interval = 30000 };
            refreshTimer.Tick += RefreshTimer_Tick!;
            refreshTimer.Start();
            GetIpInfo(); // 首次立即获取

            // ---- 双击立即刷新(异步等待)----
            this.DoubleClick += (s, ev) => RefreshIpNow();
            ipLabel.DoubleClick += (s, ev) => RefreshIpNow();

            // ---- 窗口右键菜单(仅退出)----
            var windowMenu = new ContextMenuStrip();
            windowMenu.Items.Add("退出", null, (s, ev) => Application.Exit());
            this.ContextMenuStrip = windowMenu;

            // ---- 系统托盘 ----
            notifyIcon = new NotifyIcon
            {
                Icon = SystemIcons.Application,
                Text = "IpFloatingWindow",
                Visible = true
            };

            var trayMenu = new ContextMenuStrip();
            var toggleItem = new ToolStripMenuItem("允许拖动");
            toggleItem.Click += (s, ev) => ToggleDraggable();
            trayMenu.Items.Add(toggleItem);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("退出", null, (s, ev) =>
            {
                notifyIcon.Visible = true;
                Application.Exit();
            });
            notifyIcon.ContextMenuStrip = trayMenu;
            notifyIcon.DoubleClick += (s, ev) => ToggleDraggable();

            this.FormClosing += (s, ev) => { if (notifyIcon != null) notifyIcon.Visible = false; };

            //设置托盘图标
            notifyIcon.Icon = Properties.Resources.app;
        }

        private void Form1_Shown(object? sender, EventArgs e)
        {
            //大概屏幕正中央
            //this.StartPosition = FormStartPosition.CenterScreen;
            // 右上角
            var screen = Screen.FromControl(this) ?? Screen.PrimaryScreen ?? Screen.FromHandle(IntPtr.Zero);
            this.Left = screen.WorkingArea.Width - this.Width;
            this.Top = 0;
        }

        // ---- 手动刷新:停止定时器 → 等待请求完成 → 再启动定时器 ----
        private async void RefreshIpNow()
        {
            // 防止重复进入
            if (isRefreshing)
                return;
            isRefreshing = true;

            try
            {
                // 停止定时器
                refreshTimer?.Stop();

                // 等待异步请求完成(内部已处理所有异常,并更新UI)
                await GetIpInfoAsync();
            }
            finally
            {
                // 无论成功或失败,都重新启动定时器
                refreshTimer?.Start();
                isRefreshing = false;
            }
        }

        // ---- 切换拖动模式 ----
        private void ToggleDraggable()
        {
            isDraggable = !isDraggable;
            this.Opacity = isDraggable ? 0.9 : 0.7;
            if (notifyIcon != null && notifyIcon.ContextMenuStrip != null &&
                notifyIcon.ContextMenuStrip.Items[0] is ToolStripMenuItem trayItem)
                trayItem.Text = isDraggable ? "锁定位置" : "允许拖动";
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x0084;
            const int HTTRANSPARENT = -1;
            const int HTCLIENT = 1;

            if (m.Msg == WM_NCHITTEST)
            {
                m.Result = isDraggable ? (IntPtr)HTCLIENT : (IntPtr)HTTRANSPARENT;
                return;
            }
            base.WndProc(ref m);
        }

        // ---- 鼠标拖动事件 ----
        private void Form1_MouseDown(object? sender, MouseEventArgs e)
        {
            if (isDraggable && e.Button == MouseButtons.Left)
            {
                isDragging = true;
                dragStartPoint = new Point(e.X, e.Y);
            }
        }

        private void Form1_MouseMove(object? sender, MouseEventArgs e)
        {
            if (isDragging && isDraggable)
            {
                Point currentScreenPos = PointToScreen(e.Location);
                this.Left = currentScreenPos.X - dragStartPoint.X;
                this.Top = currentScreenPos.Y - dragStartPoint.Y;
            }
        }

        private void Form1_MouseUp(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                isDragging = false;
        }

        // ---- 定时器触发 ----
        private void RefreshTimer_Tick(object? sender, EventArgs e) => _ = GetIpInfoAsync();

        // ---- 入口(同步包装)----
        private void GetIpInfo() => _ = GetIpInfoAsync();

        // ---- 核心:获取IP(含重试,User-Agent)----
        private async System.Threading.Tasks.Task GetIpInfoAsync()
        {
            ipLabel!.Invoke(new Action(() => ipLabel!.Text = "正在获取 IP 信息..."));

            int maxRetries = 2;
            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                try
                {
                    var response = await httpClient.GetStringAsync("http://myip.ipip.net/");

                    string full = response.Trim();
                    string prefix = "来自于：";
                    int idx = full.IndexOf(prefix);
                    string displayText = idx >= 0 ? full.Substring(idx + prefix.Length) : full;
                    displayText = displayText.Replace("\n", "").Replace("\r", "").Trim();

                    // 去除末尾的域名(如 techavenue.net)
                    int lastSpace = displayText.LastIndexOf(' ');
                    if (lastSpace > 0)
                    {
                        string lastPart = displayText.Substring(lastSpace + 1);
                        if (lastPart.Contains('.') && !lastPart.Contains(' '))
                        {
                            displayText = displayText.Substring(0, lastSpace).Trim();
                        }
                    }

                    // 压缩多个空格为单个空格
                    displayText = System.Text.RegularExpressions.Regex.Replace(displayText, @"\s+", " ");

                    if (string.IsNullOrEmpty(displayText))
                        displayText = "未能解析出位置信息";

                    ipLabel!.Invoke(new Action(() => ipLabel!.Text = displayText));
                    return;
                }
                catch (Exception) when (attempt < maxRetries)
                {
                    await System.Threading.Tasks.Task.Delay(1000);
                    continue;
                }
                catch (Exception ex)
                {
                    string errorMsg = ex switch
                    {
                        TaskCanceledException or OperationCanceledException => "获取超时,请检查网络",
                        HttpRequestException => $"网络错误: {ex.Message}",
                        _ => $"获取失败: {ex.Message}"
                    };
                    ipLabel!.Invoke(new Action(() => ipLabel!.Text = errorMsg));
                    return;
                }
            }
        }
    }
}