using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using Microsoft.Win32.SafeHandles;
using Drawing = System.Drawing;

namespace Skydive
{
    sealed class Target
    {
        delegate bool Callback(IntPtr window, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(Callback callback, IntPtr data);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int relation);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder title, int size);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Edges rect);
        [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr h, out int affinity);
        [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("shcore.dll")] static extern int GetScaleFactorForMonitor(IntPtr monitor, out int scale);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int key, out int value, int size);
        [DllImport("kernel32.dll")] static extern SafeProcessHandle OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(SafeProcessHandle proc, out long start, out long end, out long kernel, out long user);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(SafeProcessHandle proc, int flags, StringBuilder path, ref int size);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPhysicalPoint(Drawing.Point point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, int flags);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, int flags);

        [StructLayout(LayoutKind.Sequential)] internal struct Edges { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Edges Bounds, Work; public int Flags; }

        internal struct Binding
        {
            public IntPtr Handle, Monitor;
            public int Pid, Dpi, Scale;
            public long Created;
            public string Title, App;
            public Rect Bounds;
            public Edges Screen;
        }

        static readonly int OwnPid = System.Diagnostics.Process.GetCurrentProcess().Id;
        readonly Binding window;
        Choice[] frame;
        Choice lastEdit;

        Target(Binding binding) { window = binding; }
        public Rect Bounds { get { return window.Bounds; } }
        public override string ToString() { return window.App + "  ·  " + window.Title; }

        static int Pid(IntPtr h)
        {
            int id;
            return GetWindowThreadProcessId(h, out id) != 0 ? id : 0;
        }

        // 轮询只查本地窗口和进程信息，不向目标发消息或遍历控件。
        static bool Read(IntPtr h, out Binding b)
        {
            b = new Binding { Handle = h, Pid = Pid(h) };
            int cloak;
            if (b.Pid == 0 || b.Pid == OwnPid || !IsWindowVisible(h) || !IsWindowEnabled(h) ||
                IsIconic(h) || IsHungAppWindow(h) || GetWindow(h, 4) != IntPtr.Zero ||
                (GetWindowLong(h, -20) & 0x08000080) != 0 || GetAncestor(h, 2) != h ||
                DwmGetWindowAttribute(h, 14, out cloak, 4) != 0 || cloak != 0 ||
                !Shareable(h)) return false;

            var title = new StringBuilder(1024);
            int length = GetWindowText(h, title, title.Capacity);
            if (length == 0 || length == title.Capacity - 1) return false;
            b.Title = title.ToString();
            using (var process = OpenProcess(0x1000, false, b.Pid))
            {
                long end, kernel, user;
                var path = new StringBuilder(1024);
                int size = path.Capacity;
                if (process.IsInvalid || !GetProcessTimes(process, out b.Created, out end, out kernel, out user) ||
                    b.Created == 0 || !QueryFullProcessImageName(process, 0, path, ref size)) return false;
                b.App = Path.GetFileNameWithoutExtension(path.ToString());
            }

            // 只在获取物理像素时切换线程的 DPI 上下文，不改变 WPF 的缩放。
            var previous = SetThreadDpiAwarenessContext((IntPtr)(-4));
            if (previous == IntPtr.Zero) return false;
            try
            {
                Edges rect;
                var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                b.Monitor = MonitorFromWindow(h, 0);
                b.Dpi = GetDpiForWindow(h);
                if (b.Dpi == 0 || b.Monitor == IntPtr.Zero || !GetMonitorInfo(b.Monitor, ref info) ||
                    GetScaleFactorForMonitor(b.Monitor, out b.Scale) != 0 || !GetWindowRect(h, out rect) ||
                    rect.Right <= rect.Left || rect.Bottom <= rect.Top) return false;
                b.Screen = info.Bounds;
                b.Bounds = new Rect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
                return b.Bounds.Width * b.Bounds.Height <= 34000000 && b.Pid == Pid(h);
            }
            finally { SetThreadDpiAwarenessContext(previous); }
        }

        internal static Target Bind(IntPtr h)
        {
            Binding current;
            return Read(h, out current) && !Sensitive(current.App + " " + current.Title) ? new Target(current) : null;
        }

        public static Target[] List()
        {
            var items = new List<Target>();
            EnumWindows(delegate(IntPtr h, IntPtr ignored)
            {
                var item = Bind(h);
                if (item != null) items.Add(item);
                return true;
            }, IntPtr.Zero);
            return items.GroupBy(item => item.ToString()).Where(group => group.Count() == 1).Select(group => group.Single()).ToArray();
        }

        public bool Valid()
        {
            Binding current;
            return Read(window.Handle, out current) && window.Equals(current);
        }

        public bool IsForeground() { return GetForegroundWindow() == window.Handle; }

        public bool ForegroundAllowed()
        {
            var h = GetForegroundWindow();
            return h == window.Handle || Pid(h) == OwnPid;
        }

        internal sealed class Refused : InvalidOperationException
        {
            public Refused(string message) : base(message) { }
        }

        static void Require(bool condition, string reason)
        {
            if (!condition) throw new Refused(reason);
        }

        const string Protected = "窗口包含敏感内容或无法核对控件，请改为手动操作。";
        const string Changed = "窗口或控件已改变，请重新选择窗口并确认。";
        const string Blocked = "目标被遮挡或焦点已改变，请移开遮挡后重试。";
        const string Stopped = "本轮操作已取消。";
        static readonly Regex Secrets = new Regex(
            @"密码|口令|密钥|验证码|校验码|动态码|安全码|凭据|助记词|私钥|登录|身份验证|Windows\s*安全中心|" +
            @"login|sign[\s_-]*in\b|logonui|access[\s_-]*token|(?:otp|pin)(?:field|code|box|input)|" +
            @"password|passcode|passphrase|credential|private[\s_-]*key|api[\s_-]*key|verification[\s_-]*code|" +
            @"security[\s_-]*code|one[\s_-]*time|authenticator|(?:^|[^a-z])(?:pin|otp|totp|cvv|cvc|mfa|2fa|token)(?:$|[^a-z])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        internal static bool Sensitive(string text) { return Secrets.IsMatch(text); }

        internal sealed class Choice
        {
            internal AutomationElement Element;
            internal string Kind, Name, Id, Value;
            internal Rect Bounds;
            internal int[] Runtime;
            internal bool Same(Choice other)
            {
                return Kind == other.Kind && Name == other.Name && Id == other.Id && Bounds == other.Bounds &&
                    Value == other.Value && Runtime.SequenceEqual(other.Runtime);
            }
        }

        internal static Choice[] Inspect(IntPtr handle, int pid)
        {
            var root = AutomationElement.FromHandle(handle);
            Require(root != null && root.Current.ProcessId == pid && !root.Current.IsPassword, Protected);
            var request = new CacheRequest { TreeFilter = Automation.RawViewCondition };
            foreach (var property in new[] { AutomationElement.ProcessIdProperty, AutomationElement.IsPasswordProperty,
                AutomationElement.NameProperty, AutomationElement.AutomationIdProperty, AutomationElement.HelpTextProperty,
                AutomationElement.ClassNameProperty, AutomationElement.IsOffscreenProperty, AutomationElement.IsEnabledProperty,
                AutomationElement.ControlTypeProperty, AutomationElement.BoundingRectangleProperty,
                AutomationElement.IsScrollPatternAvailableProperty })
                request.Add(property);
            var controls = new List<Choice>();
            using (request.Activate())
            {
                var nodes = root.FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
                Require(nodes.Count > 0, Protected);
                foreach (AutomationElement e in nodes)
                {
                    var c = e.Cached;
                    Require(c.ProcessId == pid && !c.IsPassword && !Sensitive(c.Name + " " + c.AutomationId + " " + c.HelpText + " " + c.ClassName), Protected);
                    if (c.IsOffscreen || !c.IsEnabled || c.BoundingRectangle.IsEmpty) continue;
                    string kind = c.ControlType == ControlType.Edit ? "type" :
                        c.ControlType == ControlType.Button ? "click" :
                        (bool)e.GetCachedPropertyValue(AutomationElement.IsScrollPatternAvailableProperty) ? "scroll" : null;
                    if (kind == null && c.ControlType != ControlType.ListItem && c.ControlType != ControlType.TabItem) continue;
                    var item = new Choice { Element = e, Kind = kind, Name = c.Name, Id = c.AutomationId,
                        Bounds = c.BoundingRectangle, Runtime = e.GetRuntimeId() };
                    if (kind == "type")
                    {
                        Require(false.Equals(e.GetCachedPropertyValue(AutomationElement.IsPasswordProperty, true)), Protected);
                        object value;
                        Require(e.TryGetCurrentPattern(ValuePattern.Pattern, out value), Protected);
                        item.Value = ((ValuePattern)value).Current.Value;
                        Require(!Sensitive(item.Value) && !NumericCode.IsMatch(item.Value), Protected);
                        if (((ValuePattern)value).Current.IsReadOnly || item.Value.Length > 400 ||
                            item.Value.Any(char.IsControl) || item.Value.Contains("\u2028") || item.Value.Contains("\u2029"))
                            item.Kind = "readonly";
                    }
                    if (kind == null)
                        item.Value = e.GetCurrentPropertyValue(SelectionItemPattern.IsSelectedProperty).ToString();
                    controls.Add(item);
                }
            }
            return controls.ToArray();
        }

        internal static Choice Pick(Choice[] controls, string kind, Point point)
        {
            var matches = controls.Where(c => c.Kind == kind && c.Bounds.Contains(point)).ToArray();
            Require(matches.Length == 1, "无法唯一确定该位置的控件，请手动操作。");
            return matches[0];
        }

        internal static Point Pixel(Rect bounds, int x, int y)
        {
            Require(x >= 0 && x < 1000 && y >= 0 && y < 1000, "位置超出已分享窗口。");
            return new Point(bounds.Left + Math.Floor(bounds.Width * x / 1000), bounds.Top + Math.Floor(bounds.Height * y / 1000));
        }

        internal static int Pages(string text)
        {
            Require(text != null && Regex.IsMatch(text, @"\A[+-]?[1-3]\z"), "每次只能滚动一至三页。");
            return int.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        }

        internal static bool Shareable(IntPtr h)
        {
            int affinity;
            return GetWindowDisplayAffinity(h, out affinity) && affinity == 0;
        }

        // 只请求目标自己绘制；失败或空白时不回退到整个桌面截取。
        internal static byte[] Print(IntPtr h, Rect bounds)
        {
            const string failed = "此窗口无法单独截图，请选择其他窗口。";
            Require(Shareable(h), Protected);
            using (var bitmap = new Drawing.Bitmap((int)bounds.Width, (int)bounds.Height, Drawing.Imaging.PixelFormat.Format32bppRgb))
            using (var stream = new MemoryStream())
            {
                using (var graphics = Drawing.Graphics.FromImage(bitmap))
                {
                    var dc = graphics.GetHdc();
                    try { Require(PrintWindow(h, dc, 2), failed); }
                    finally { graphics.ReleaseHdc(dc); }
                }
                var first = bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 2);
                bool varied = false;
                for (int y = 1; y < 32 && !varied; y++)
                    for (int x = 1; x < 32 && !varied; x++)
                        varied = bitmap.GetPixel(x * bitmap.Width / 32, y * bitmap.Height / 32) != first;
                Require(varied && Shareable(h), failed);
                bitmap.Save(stream, Drawing.Imaging.ImageFormat.Jpeg);
                return stream.ToArray();
            }
        }

        void Ready(CancellationToken token)
        {
            Require(!token.IsCancellationRequested, Stopped);
            Require(Valid(), "分享窗口已移动、关闭或发生变化，请重新选择。");
            Require(ForegroundAllowed(), "前台应用已切换，已暂停。");
        }

        public byte[] Capture() { return Capture(CancellationToken.None); }

        public byte[] Capture(CancellationToken token)
        {
            try
            {
                Interlocked.Exchange(ref frame, null);
                Ready(token);
                var before = Inspect(window.Handle, window.Pid);
                Ready(token);
                var bytes = Print(window.Handle, Bounds);
                Ready(token);
                var after = Inspect(window.Handle, window.Pid);
                CompareFrame(before, after);
                Ready(token);
                Interlocked.Exchange(ref frame, after);
                return bytes;
            }
            catch (Refused) { throw; }
            catch (Exception) { throw new Refused(Protected); }
        }

        static readonly Regex NumericCode = new Regex(@"\A\s*\d{4,8}\s*\z");
        internal static void CompareFrame(Choice[] before, Choice[] after)
        {
            Require(before.Length == after.Length && before.Zip(after, (a, b) => a.Same(b)).All(same => same), Changed);
        }

        internal static void CheckText(string value)
        {
            Require(!string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl) && !Sensitive(value) &&
                !NumericCode.IsMatch(value), "仅支持单行普通文字，敏感内容请手动输入。");
        }

        internal static void MatchEdit(Choice previous, Choice current)
        {
            Require(previous != null && previous.Same(current), "无法核对上次写入的输入框和内容，请手动检查。");
        }

        internal string Describe(string kind, int x, int y, bool correction = false)
        {
            var seen = frame;
            Require(seen != null, Changed);
            var item = Pick(seen, kind, Pixel(Bounds, x, y));
            if (correction) MatchEdit(lastEdit, item);
            if (!string.IsNullOrWhiteSpace(item.Name)) return item.Name;
            Require(kind != "click", "这里的按钮没有可核对的名称，请手动操作。");
            return kind == "type" ? "未命名输入框" : "未命名滚动区";
        }

        internal static Choice Take(ref Choice[] frame, string kind, Point point, CancellationToken token)
        {
            var seen = Interlocked.Exchange(ref frame, null);
            Require(!token.IsCancellationRequested, Stopped);
            Require(seen != null, Changed);
            return Pick(seen, kind, point);
        }

        // 窗口级和控件级均须命中。标签可能是按钮的子节点。
        void Guard(Choice choice, Point point, CancellationToken token)
        {
            Ready(token);
            var element = choice.Element;
            var h = WindowFromPhysicalPoint(new Drawing.Point((int)point.X, (int)point.Y));
            Require(IsForeground(), "操作窗口没有获得焦点，已取消。");
            Require(GetAncestor(h, 2) == window.Handle && Pid(h) == window.Pid, "目标位置被其他窗口遮挡，已取消。");
            var hit = AutomationElement.FromPoint(point);
            while (hit != null && hit.Current.ProcessId == window.Pid && !Automation.Compare(hit, element))
            {
                Require(!hit.Current.IsPassword, Protected);
                hit = TreeWalker.RawViewWalker.GetParent(hit);
            }
            Require(hit != null && Automation.Compare(hit, element) && element.Current.IsEnabled &&
                !element.Current.IsPassword && !element.Current.IsOffscreen, Blocked);
            Require(element.Current.Name == choice.Name && element.Current.BoundingRectangle == choice.Bounds &&
                Valid() && IsForeground(), Changed);
            Require(!token.IsCancellationRequested, Stopped);
        }

        public string Execute(string kind, int x, int y, string value, CancellationToken token, bool correction = false)
        {
            try
            {
                var point = Pixel(Bounds, x, y);
                var snapshot = frame;
                var saved = Take(ref frame, kind, point, token);
                var previous = Interlocked.Exchange(ref lastEdit, null);
                if (correction) MatchEdit(previous, saved);
                int pages = kind == "scroll" ? Pages(value) : 1;
                if (kind == "type") CheckText(value);
                if (kind == "click") Require(string.IsNullOrEmpty(value) && !string.IsNullOrWhiteSpace(saved.Name), Changed);
                Ready(token);
                if (!IsForeground())
                {
                    // 跨进程激活可能晚于系统调用返回。等待时不再抢焦点，任何取消都立即生效。
                    Require(SetForegroundWindow(window.Handle), "无法激活选定窗口，请先将它切到前台。");
                    for (int wait = 0; wait < 25 && !IsForeground(); wait++)
                    {
                        Require(!token.IsCancellationRequested && Valid(), Stopped);
                        var foreground = GetForegroundWindow();
                        Require(foreground == IntPtr.Zero || foreground == window.Handle || Pid(foreground) == OwnPid, Blocked);
                        Thread.Sleep(12);
                    }
                    Require(IsForeground(), "窗口未及时获得焦点，操作已取消。");
                }

                for (int i = 0; i < Math.Abs(pages); i++)
                {
                    Ready(token);
                    var current = Inspect(window.Handle, window.Pid);
                    if (i == 0) CompareFrame(snapshot, current);
                    var live = Pick(current, kind, point);
                    Require(saved.Same(live), Changed);
                    var element = live.Element;
                    if (kind == "click")
                    {
                        var button = (InvokePattern)element.GetCurrentPattern(InvokePattern.Pattern);
                        Guard(live, point, token);
                        button.Invoke();
                        return "已请求点击「" + live.Name + "」，请核对窗口中的结果。";
                    }
                    if (kind == "type")
                    {
                        Guard(live, point, token);
                        if (!element.Current.HasKeyboardFocus) element.SetFocus();
                        var field = (ValuePattern)element.GetCurrentPattern(ValuePattern.Pattern);
                        Guard(live, point, token);
                        Require(!field.Current.IsReadOnly && field.Current.Value == saved.Value && element.Current.HasKeyboardFocus, Changed);
                        Require(IsForeground() && !token.IsCancellationRequested, Stopped);
                        field.SetValue(value);
                        Require(field.Current.Value == value, "无法确认修改结果，请检查输入框。");
                        live.Value = value;
                        if (!token.IsCancellationRequested) lastEdit = live;
                        return "已替换并核对输入框全文。";
                    }
                    Require(kind == "scroll", Changed);
                    var scroll = (ScrollPattern)element.GetCurrentPattern(ScrollPattern.Pattern);
                    double before = scroll.Current.VerticalScrollPercent;
                    Require(scroll.Current.VerticallyScrollable && before >= 0, "此处无法翻页。");
                    Guard(live, point, token);
                    scroll.Scroll(ScrollAmount.NoAmount, pages > 0 ? ScrollAmount.LargeIncrement : ScrollAmount.LargeDecrement);
                    Require((scroll.Current.VerticalScrollPercent - before) * pages > 0, "未确认继续翻页，请检查窗口。");
                }
                return "已向" + (pages > 0 ? "下" : "上") + "翻了 " + Math.Abs(pages) + " 页。";
            }
            catch (Refused) { throw; }
            catch (Exception) { throw new Refused("无法核对控件或操作结果，请手动检查窗口。"); }
        }
    }
}
