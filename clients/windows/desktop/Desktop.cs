using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("Baytale Skydive")]
[assembly: AssemblyProduct("Baytale Skydive")]
[assembly: AssemblyVersion("0.1.0.0")]

namespace Skydive
{
    sealed partial class Desktop : Window
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        readonly Session session = new Session();
        readonly Overlay marker = new Overlay();
        readonly DispatcherTimer poll = new DispatcherTimer();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly FrameworkElement panel;
        readonly TextBox prompt;
        readonly TextBlock status;
        readonly TextBlock scope;
        PracticeWindow practice;
        Forms.NotifyIcon tray;
        bool escapeDown, registered, closing;
        IntPtr handle;
        Window dialog = null;
        string hotkey = "Space";
        bool focusPrompt = true;
        int delay = 250;

        [STAThread]
        public static void Main()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.Run(new Desktop());
        }

        internal Desktop()
        {
            Title = "Baytale Skydive";
            Width = 695; SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            Topmost = AllowsTransparency = true;
            Background = Brushes.Transparent;
            FontFamily = new FontFamily("Microsoft YaHei UI");
            FontSize = 13;
            Left = SystemParameters.WorkArea.Left + (SystemParameters.WorkArea.Width - Width) / 2;
            Top = SystemParameters.WorkArea.Top + 24;
            using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("Panel.xaml"))
                panel = (FrameworkElement)XamlReader.Load(source);
            Content = panel;
            prompt = Find<TextBox>("Request");
            status = Find<TextBlock>("Status");
            scope = Find<TextBlock>("Scope");
            Find<FrameworkElement>("Grip").MouseLeftButtonDown += delegate { DragMove(); };
            prompt.TextChanged += delegate { Find<TextBlock>("Hint").Visibility = prompt.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; };
            prompt.KeyUp += delegate(object sender, System.Windows.Input.KeyEventArgs e)
            {
                if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; Submit(); }
            };
            Click("Run", Submit);
            Click("Practice", StartPractice);
            Click("Stop", Stop);
            Click("Mode", ChangeMode);
            Click("Clear", marker.Clear);
            Click("Hide", delegate { Stop(); Hide(); });
            Click("Exit", Close);
            Click("Choose", delegate { SelectWindow(); });
            Click("Mic", delegate { ToggleVoice(); });
            Click("Settings", delegate { Configure(); });
            SourceInitialized += delegate
            {
                handle = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(handle).AddHook(Messages);
            };
            Loaded += delegate
            {
                InstallTray();
                UpdateMode();
                status.Text = CanChat ? "可以直接提问。点「选窗口」让我看画面。" : "请选窗口配置模型，或点「练习」试用。";
                LoadInstruction();
                BindKey(hotkey);
                poll.Interval = TimeSpan.FromMilliseconds(30);
                poll.Tick += Poll;
                poll.Start();
            };
            StateChanged += delegate { if (WindowState == WindowState.Minimized) { Stop(); Hide(); } };
            Closing += delegate { closing = true; Stop(); };
            Closed += delegate
            {
                poll.Stop();
                if (registered) UnregisterHotKey(handle, 1);
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
                marker.Close();
            };
        }

        T Find<T>(string name) where T : FrameworkElement { return (T)panel.FindName(name); }
        void Click(string name, Action callback) { Find<Button>(name).Click += delegate { callback(); }; }

        void InstallTray()
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("显示助手", null, delegate { Reveal(); });
            menu.Items.Add("停止并结束分享", null, delegate { Stop(); });
            menu.Items.Add("退出", null, delegate { Close(); });
            tray = new Forms.NotifyIcon { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location), Text = Title,
                ContextMenuStrip = menu, Visible = true };
            tray.DoubleClick += delegate { Reveal(); };
        }

        void BindKey(string key)
        {
            if (registered) UnregisterHotKey(handle, 1);
            hotkey = key;
            registered = RegisterHotKey(handle, 1, 0x4006, key == "Space" ? 32u : (uint)key[0]);
            if (!registered) status.Text = "快捷键已被占用，请在设置中更换。托盘仍可打开助手。";
        }

        IntPtr Messages(IntPtr h, int message, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (message == 0x0312 && wp.ToInt32() == 1) { Reveal(); handled = true; }
            return IntPtr.Zero;
        }

        void Reveal()
        {
            if (dialog != null) { dialog.Activate(); return; }
            WindowState = WindowState.Normal; Show(); Activate();
            if (focusPrompt) prompt.Focus();
        }

        void Poll(object sender, EventArgs e)
        {
            bool down = GetAsyncKeyState(27) < 0;
            if (down && !escapeDown && session.Escape(clock.ElapsedMilliseconds)) Stop();
            escapeDown = down;
            WatchTarget();
        }

        void Stop()
        {
            session.Stop();
            marker.Clear();
            EndVoice();
            EndSharing();
            if (dialog != null && dialog.IsVisible) dialog.Close();
            if (practice != null) { var old = practice; practice = null; old.Close(); }
            prompt.Clear();
            UpdateMode();
            status.Text = "已停止。语音、分享和本轮任务都已关闭。";
        }

        void UpdateMode()
        {
            Find<Button>("Mode").Content = session.Control ? "代操作" : "仅指导";
            scope.Text = practice != null ? "练习模式" : CanChat ? "本机 AI · 未分享" : "未分享";
            Find<TextBlock>("Hint").Text = practice != null ? "试试「帮我指出保存位置」" :
                target != null ? "说说你想了解或操作的内容…" : CanChat ? "问我任何问题，或点击「语音」说话…" : "请先选择窗口或打开练习…";
            UpdateScope();
        }

        void StartPractice()
        {
            Stop();
            session.Begin(false);
            practice = new PracticeWindow { Owner = this };
            practice.Left = Math.Max(SystemParameters.WorkArea.Left, Math.Min(Left + (Width - practice.Width) / 2,
                SystemParameters.WorkArea.Right - practice.Width));
            practice.Top = Math.Max(SystemParameters.WorkArea.Top, Math.Min(Top + ActualHeight + 16,
                SystemParameters.WorkArea.Bottom - practice.Height));
            practice.Closed += delegate(object sender, EventArgs e)
            {
                if (sender == practice) { practice = null; if (!closing) Stop(); }
            };
            practice.Show(); UpdateMode(); Reveal();
            status.Text = "只在练习文档里演示。输入「指出保存位置」试试。";
        }

        void ChangeMode()
        {
            if (practice == null) { SelectWindow(); return; }
            session.Begin(!session.Control);
            marker.Clear();
            UpdateMode();
            status.Text = session.Control ? "仅操作练习文档。试试「把标题改成周报」。" : "只显示标注，不会修改文档。";
        }

        void Submit()
        {
            string input = prompt.Text.Trim();
            if (input.Length == 0) { prompt.Focus(); return; }
            prompt.Clear();
            Accept(input);
        }

        static bool IsStop(string input)
        {
            switch (input.Trim().TrimEnd('。', '！', '!'))
            {
                case "停": case "停止": case "先停一下": case "停一下": case "暂停": case "别动": case "结束分享": return true;
                default: return false;
            }
        }

        async void Accept(string input)
        {
            if (IsStop(input)) { Stop(); return; }
            if (!session.Active && !StartChat()) { prompt.Text = input; return; }
            int id = session.Interrupt();
            marker.Clear();
            if (practice == null) { Ask(input, id); return; }
            if (session.Control)
            {
                practice.Data.Prepare(input);
                string title = practice.Data.Title;
                bool saved = practice.Data.Saved;
                await System.Threading.Tasks.Task.Delay(delay);
                if (!session.Current(id) || practice == null) return;
                if (title != practice.Data.Title || saved != practice.Data.Saved)
                {
                    status.Text = "检测到手动修改，已取消本次练习操作。";
                    return;
                }
            }
            if (!session.Current(id) || practice == null) return;
            var element = practice.Apply(input, session.Control);
            if (element == null) { status.Text = "练习只支持下方示例。请一次说一个动作。"; return; }
            string label = element is Button ? "保存" : element is TextBox ? "标题" : "文档内容";
            var rect = PracticeWindow.Bounds(element);
            marker.Mark(rect, label, delegate { return session.Current(id) && element.IsVisible && PracticeWindow.Bounds(element) == rect; });
            status.Text = (session.Control ? "练习反馈 · " : "已标出 · ") + label + (element is TextBox ? "   " + practice.Data.Title : "");
            ReadReply(status.Text);
        }

        partial void SelectWindow();
        partial void WatchTarget();
        partial void EndSharing();
        partial void UpdateScope();
        partial void Ask(string input, int id);
        partial void ToggleVoice();
        partial void EndVoice();
        partial void ReadReply(string text);
        partial void Configure();
    }
}
