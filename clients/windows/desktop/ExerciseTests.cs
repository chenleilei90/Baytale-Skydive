using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Skydive
{
    static partial class Tests
    {
        // 另开一个仅属于本测试的进程，避免把助手自身误当成外部应用。
        static int Fixture()
        {
            var app = new Application();
            var input = new TextBox { Text = "草稿", Margin = new Thickness(20), Height = 32 };
            var save = new Button { Content = "保存练习", Height = 40, Margin = new Thickness(20, 5, 20, 0) };
            var win = new Window { Width = 450, Height = 220, Title = "Skydive 本地测试窗口",
                WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true,
                Content = new StackPanel { Children = { input, save } } };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
            timer.Tick += delegate { win.Close(); };
            timer.Start();
            win.ContentRendered += delegate
            {
                input.Focus();
                win.Activate();
                Console.WriteLine(new WindowInteropHelper(win).Handle.ToInt64());
            };
            save.Click += delegate { Console.WriteLine(input.Text); };
            return app.Run(win);
        }

        static void Exercise()
        {
            var run = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--fixture")
            {
                UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8
            };
            using (var child = Process.Start(run))
            {
                try
                {
                    var h = new IntPtr(long.Parse(child.StandardOutput.ReadLine()));
                    Thread.Sleep(400);
                    var target = Target.Bind(h);
                    Check(target != null && target.Valid(), "只绑定合成窗口");
                    if (!target.ForegroundAllowed())
                    {
                        var testControl = Target.Inspect(h, child.Id).Single(c => c.Kind == "type");
                        testControl.Element.SetFocus();
                    }
                    for (int i = 0; i < 40 && !target.ForegroundAllowed(); i++) Thread.Sleep(100);
                    Check(target.ForegroundAllowed(), "测试窗口未获得焦点，已停止。请在测试窗口可见时点击其标题栏。");
                    foreach (string kind in new[] { "type", "click" })
                    {
                        var bytes = target.Capture();
                        Check(bytes.Length > 100, "窗口预览");
                        var element = Target.Inspect(h, child.Id).Single(c => c.Kind == kind && (kind != "click" || c.Name == "保存练习"));
                        var b = element.Bounds;
                        int x = (int)((b.X + b.Width / 2 - target.Bounds.X) * 1000 / target.Bounds.Width);
                        int y = (int)((b.Y + b.Height / 2 - target.Bounds.Y) * 1000 / target.Bounds.Height);
                        Console.WriteLine(target.Describe(kind, x, y));
                        Console.WriteLine(target.Execute(kind, x, y, kind == "click" ? "" : "月报 📝", CancellationToken.None));
                        RejectTarget(() => target.Execute(kind, x, y, "", CancellationToken.None), "不能复用授权");
                    }
                    var actual = child.StandardOutput.ReadLineAsync();
                    Check(actual.Wait(3000) && actual.Result == "月报 📝", "跨进程写入、保存、回读");
                    Console.WriteLine("Window integration passed: " + count);
                }
                finally { if (!child.HasExited) child.CloseMainWindow(); }
            }
        }
    }
}
