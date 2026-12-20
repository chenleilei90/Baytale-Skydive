using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Skydive
{
    sealed class Sheet : Window
    {
        readonly StackPanel body = new StackPanel { Margin = new Thickness(22) };
        public Sheet(Window owner, string title)
        {
            Owner = owner;
            Title = title;
            FontFamily = owner.FontFamily; FontSize = 14;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Width = 500;
            MaxHeight = SystemParameters.WorkArea.Height * .90;
            MaxWidth = SystemParameters.WorkArea.Width;
            SizeToContent = SizeToContent.Height;
            Background = Overlay.Paint("#F5F8FB");
            Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        public T Add<T>(T element) where T : FrameworkElement
        {
            element.Margin = new Thickness(0, 0, 0, 10);
            body.Children.Add(element);
            return element;
        }
        public void Note(string text)
        {
            Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Overlay.Paint("#233A51"), LineHeight = 23 });
        }

        public TextBox Field(string value)
        {
            return Add(new TextBox { Text = value, Padding = new Thickness(7, 5, 7, 5), MaxLength = 500 });
        }

        public ComboBox Pick(object[] choices, int index)
        {
            return Add(new ComboBox { ItemsSource = choices, SelectedIndex = index, Padding = new Thickness(7, 5, 7, 5) });
        }

        public void Preview(byte[] jpeg)
        {
            var image = new BitmapImage();
            using (var stream = new MemoryStream(jpeg))
            {
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
            }
            var preview = new Image { Source = image, MaxHeight = 255, Stretch = Stretch.Uniform };
            var scroll = Add(new ScrollViewer { Content = preview, MaxHeight = 320, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            Action("切换原图大小", delegate
            {
                bool fit = preview.MaxHeight == 255;
                preview.MaxHeight = fit ? double.PositiveInfinity : 255;
                preview.Width = fit ? image.PixelWidth : double.NaN;
                scroll.HorizontalScrollBarVisibility = fit ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            });
        }

        public void Action(string title, Action callback)
        {
            var b = Add(new Button { Content = title, Padding = new Thickness(12, 8, 12, 8), Background = Overlay.Paint("#136A5B"),
                Foreground = Brushes.White, BorderThickness = new Thickness(0) });
            b.Click += delegate { callback(); };
        }

        public void Confirm(string title)
        {
            Action(title, delegate { DialogResult = true; });
            Add(new Button { Content = "取消", Padding = new Thickness(8, 5, 8, 5), IsCancel = true });
        }
    }

    sealed partial class Desktop
    {
        string memoryFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Baytale Skydive", "instructions.txt");
        string instructions = "";
        string savedInstruction = "";
        bool RememberInstruction { get { return savedInstruction.Length != 0 && savedInstruction == instructions; } }
        string locale = "zh-CN";
        bool spoken;
        bool once;
        bool Confirm(Sheet sheet, string action)
        {
            if (dialog != null || closing) return false;
            dialog = sheet;
            try
            {
                sheet.Confirm(action);
                if (target != null) sheet.Deactivated += delegate
                {
                    if (sheet.IsVisible && sheet.DialogResult == null) PauseTarget("确认窗口已失去焦点");
                };
                return sheet.ShowDialog() == true;
            }
            finally { dialog = null; }
        }

        partial void Configure()
        {
            Stop();
            var sheet = new Sheet(this, "设置  ·  Baytale Skydive");
            sheet.Note("显示助手的快捷键");
            string[] keys = { "Space", "B", "J", "K" };
            var key = sheet.Pick(new[] { "Ctrl + Shift + 空格", "Ctrl + Shift + B", "Ctrl + Shift + J", "Ctrl + Shift + K" }, Array.IndexOf(keys, hotkey));
            sheet.Note("本机语音识别");
            var speech = sheet.Pick(new[] { "普通话", "English (US)" }, locale == "zh-CN" ? 0 : 1);
            var single = sheet.Add(new CheckBox { Content = "只听一句，识别后自动关麦", IsChecked = once });
            var read = sheet.Add(new CheckBox { Content = "用系统语音朗读反馈", IsChecked = spoken });
            var focus = sheet.Add(new CheckBox { Content = "唤出时将光标放进指令框", IsChecked = focusPrompt });
            sheet.Note("操作前等待时间");
            var speed = sheet.Pick(new[] { "快速  ·  0.25 秒", "适中  ·  0.7 秒", "慢速  ·  1.5 秒" }, delay == 250 ? 0 : delay == 700 ? 1 : 2);
            sheet.Note("自定义指令会随每轮请求发送给所选模型。请勿填入隐私或密钥。");
            var memo = sheet.Field(instructions);
            var remember = sheet.Add(new CheckBox { Content = "在这台电脑记住自定义指令，其他选项仅本次生效", IsChecked = RememberInstruction });
            sheet.Action("清除记忆和本轮会话", delegate
            {
                if (SaveInstruction(""))
                {
                    instructions = ""; memo.Clear(); remember.IsChecked = false;
                    status.Text = "本机记忆已清空，已发送的内容无法撤回。";
                }
            });
            if (!Confirm(sheet, "应用设置")) return;
            locale = speech.SelectedIndex == 0 ? "zh-CN" : "en-US";
            once = single.IsChecked == true;
            spoken = read.IsChecked == true;
            focusPrompt = focus.IsChecked == true;
            delay = new[] { 250, 700, 1500 }[speed.SelectedIndex];
            instructions = memo.Text.Trim();
            status.Text = "设置已更新。开始新的练习或重新选择窗口。";
            SaveInstruction(remember.IsChecked == true ? instructions : "");
            BindKey(keys[key.SelectedIndex]);
        }

        bool SaveInstruction(string text)
        {
            try
            {
                if (text.Length != 0 || File.Exists(memoryFile))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(memoryFile));
                    File.WriteAllText(memoryFile, text);
                }
                savedInstruction = text;
                return true;
            }
            catch (IOException) { status.Text = "未能写入本机偏好。请检查文件占用。"; }
            catch (UnauthorizedAccessException) { status.Text = "未能写入本机偏好。请检查目录权限。"; }
            return false;
        }

        void LoadInstruction()
        {
            instructions = savedInstruction = "";
            try
            {
                if (File.Exists(memoryFile))
                {
                    string saved = File.ReadAllText(memoryFile);
                    if (saved.Length <= 500) instructions = savedInstruction = saved.Trim();
                }
            }
            catch (IOException) { status.Text = "暂时无法读取已保存的指令。"; }
            catch (UnauthorizedAccessException) { status.Text = "无法读取指令，请检查目录权限。"; }
        }
    }
}
