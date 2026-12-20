using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Skydive
{
    sealed class Overlay : Window
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr handle, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr handle, int index, int flags);
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly Border outline = new Border();
        readonly TextBlock caption = new TextBlock();
        Func<bool> valid;

        public Overlay()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            IsHitTestVisible = ShowActivated = ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SourceInitialized += delegate
            {
                var handle = new WindowInteropHelper(this).Handle;
                SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x20 | 0x08000000);
            };
            outline.CornerRadius = new CornerRadius(11);
            outline.BorderThickness = new Thickness(3);
            outline.BorderBrush = Paint("#15CCA7");
            outline.Background = Paint("#2415CCA7");
            caption.Foreground = Brushes.White;
            caption.FontSize = 14;
            caption.FontWeight = FontWeights.SemiBold;
            caption.TextTrimming = TextTrimming.CharacterEllipsis;
            var label = new Border { Child = caption, Padding = new Thickness(10, 5, 10, 5),
                Background = Paint("#106853"), CornerRadius = new CornerRadius(7),
                VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left };
            var grid = new Grid();
            outline.Margin = new Thickness(0, 0, 0, 36);
            outline.HorizontalAlignment = HorizontalAlignment.Left;
            grid.Children.Add(outline);
            grid.Children.Add(label);
            Content = grid;
            timer.Interval = TimeSpan.FromMilliseconds(90);
            timer.Tick += delegate { if (valid == null || !valid()) Clear(); };
        }

        internal static Brush Paint(string hex)
        {
            return (Brush)new BrushConverter().ConvertFromString(hex);
        }

        public void Clear() { timer.Stop(); Hide(); valid = null; }
        public void Mark(Rect pixels, string name, Func<bool> stillValid)
        {
            var source = HwndSource.FromHwnd(new WindowInteropHelper(this).EnsureHandle());
            var map = source.CompositionTarget.TransformFromDevice;
            var pos = map.Transform(pixels.TopLeft);
            var size = map.Transform((Vector)pixels.Size);
            Left = pos.X - 5;
            Top = pos.Y - 5;
            outline.Width = size.X + 10;
            Width = Math.Max(outline.Width, 215);
            Height = size.Y + 46;
            caption.Text = "↑  " + name;
            valid = stillValid;
            Show();
            timer.Start();
        }
    }

    sealed class PracticeWindow : Window
    {
        internal readonly Practice Data = new Practice();
        internal readonly TextBox TitleBox = new TextBox();
        readonly TextBlock info = new TextBlock();
        readonly Button save = new Button();
        readonly ScrollViewer scroll = new ScrollViewer();
        internal PracticeWindow()
        {
            Title = "Baytale Skydive  ·  练习模式";
            FontFamily = new FontFamily("Microsoft YaHei UI");
            FontSize = 14;
            Width = 548; Height = 365; MinWidth = 410; MinHeight = 310;
            Background = Overlay.Paint("#F4F7FA");
            var sheet = new StackPanel { Margin = new Thickness(25, 22, 25, 22) };
            var header = new DockPanel();
            save.Content = "保存"; save.Padding = new Thickness(22, 7, 22, 7);
            save.Background = Overlay.Paint("#116957"); save.Foreground = Brushes.White;
            save.BorderThickness = new Thickness(0);
            DockPanel.SetDock(save, Dock.Right);
            header.Children.Add(save);
            header.Children.Add(new TextBlock { Text = "练习文档", FontSize = 23, FontWeight = FontWeights.Bold, Foreground = Overlay.Paint("#152637") });
            sheet.Children.Add(header);
            sheet.Children.Add(new TextBlock { Text = "标题", Margin = new Thickness(0, 18, 0, 6) });
            TitleBox.Padding = new Thickness(9, 6, 9, 6); TitleBox.Text = Data.Title;
            TitleBox.TextChanged += delegate { Data.Title = TitleBox.Text; Data.Saved = false; Refresh(); };
            save.Click += delegate { Data.Resolve("点击保存", true); Refresh(); };
            sheet.Children.Add(TitleBox);
            info.Margin = new Thickness(0, 7, 0, 12); info.Foreground = Overlay.Paint("#496172");
            sheet.Children.Add(info);
            scroll.Height = 116; scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.Content = new TextBlock { Text = "1   仅指导时说「指出保存位置」，看看绿色标注。\n2   切换到代操作，说「把标题改成周报」。\n3   接着说「等等，改成月报」，再说「点击保存」。\n4   说「向下滚动两页」，查看文末。\n5   说「先停一下」或一秒内按两次 Esc。\n\n练习完成。这里的内容只保留到关闭窗口。",
                LineHeight = 28, TextWrapping = TextWrapping.Wrap, Foreground = Overlay.Paint("#33475D") };
            sheet.Children.Add(scroll);
            Content = sheet;
            Refresh();
        }
        void Refresh() { info.Text = Data.Saved ? "已保存到本次练习" : "仅在本机练习，不会读写真实文件"; }

        public FrameworkElement Apply(string input, bool control)
        {
            string key = Data.Resolve(input, control);
            if (key == null) return null;
            if (control && key == "title") TitleBox.Text = Data.Title;
            if (control && key == "down") scroll.PageDown();
            if (control && key == "up") scroll.PageUp();
            Refresh();
            if (key == "title") return TitleBox;
            if (key == "save") return save;
            return scroll;
        }
        public static Rect Bounds(FrameworkElement element)
        {
            return new Rect(element.PointToScreen(new Point()), element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight)));
        }
    }
}
