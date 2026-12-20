using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Skydive
{
    static partial class Tests
    {
        static void RejectTarget(Action action, string test)
        {
            try { action(); }
            catch (InvalidOperationException) { Check(true, test); return; }
            throw new InvalidOperationException(test);
        }

        static T BackgroundTarget<T>(Func<T> action)
        {
            var frame = new DispatcherFrame();
            var task = Task.Run(action);
            task.ContinueWith(t => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            return task.GetAwaiter().GetResult();
        }

        static partial void TargetTests()
        {
            var original = new Target.Binding { Handle = (IntPtr)42, Pid = 80, Created = 10, Dpi = 96,
                Bounds = new Rect(-1200, 12, 1000, 500), Title = "合成窗口" };
            var changed = original;
            Check(original.Equals(changed), "原窗口仍有效");
            changed.Dpi = 144;
            Check(!original.Equals(changed), "缩放 100% → 150% 失效");
            changed = original; changed.Created++;
            Check(!original.Equals(changed), "进程号复用失效");
            changed = original; changed.Title += "*";
            Check(!original.Equals(changed), "标题改变失效");
            changed = original; changed.Bounds.Offset(1200, 0);
            Check(!original.Equals(changed), "移动到另一屏失效");
            changed = original; changed.Bounds.Width++;
            Check(!original.Equals(changed), "窗口缩放失效");
            var point = Target.Pixel(original.Bounds, 500, 500);
            Check(point == new Point(-700, 262), "负坐标屏幕定位");
            Check(Target.Pixel(new Rect(0, 0, 1500, 750), 500, 500) == new Point(750, 375), "150% 物理像素定位");
            RejectTarget(() => Target.Pixel(original.Bounds, -1, 500), "左侧越界");
            RejectTarget(() => Target.Pixel(original.Bounds, 1, 1000), "下方越界");
            Check(Target.Pages("+3") == 3 && Target.Pages("-2") == -2, "滚动方向和页数");
            foreach (string s in new[] { "0", "4", "-4", "1.5", "1\n" })
                RejectTarget(() => Target.Pages(s), "滚动页数错误");
            foreach (string s in new[] { "请输入验证码", "密码", "Security Code", "OTP", "API Key", "PasswordBox", "otpInput", "AccessToken" })
                Check(Target.Sensitive(s), "敏感内容 " + s);
            Check(!Target.Sensitive("保存周报"), "普通控件");

            // 只按本测试创建的句柄检查自建控件，全程不枚举桌面或接管焦点。
            var box = new TextBox { Text = "样本" };
            var save = new Button { Content = "保存" };
            var stack = new StackPanel { Children = { box, save } };
            var window = new Window { Title = "合成窗口", Width = 360, Height = 180, Content = stack,
                ShowActivated = false, ShowInTaskbar = false };
            try
            {
                window.Show();
                window.UpdateLayout();
                var handle = new WindowInteropHelper(window).Handle;
                int pid = Process.GetCurrentProcess().Id;
                Func<Target.Choice[]> read = () => BackgroundTarget(() => Target.Inspect(handle, pid));
                Check(Target.Shareable(handle), "普通合成窗口允许截图");
                var bytes = BackgroundTarget(() => Target.Print(handle, new Rect(0, 0, 360, 180)));
                Check(bytes.Length > 100 && bytes[0] == 255 && bytes[1] == 216, "合成窗口输出 JPEG");
                RejectTarget(() => Target.CheckText("123456"), "禁止输入验证码");
                RejectTarget(() => Target.CheckText("示例\n换行"), "禁止多行指令");
                Target.CheckText("  周报🎤，二  ");
                var controls = read();
                var button = controls.Single(c => c.Kind == "click" && c.Name == "保存");
                var edit = controls.Single(c => c.Kind == "type");
                var at = new Point(button.Bounds.Left + 6, button.Bounds.Top + 6);
                Check(Target.Pick(controls, "click", at) == button, "命中样本按钮");
                RejectTarget(() => Target.Pick(new[] { button, button }, "click", at), "控件重叠");
                RejectTarget(() => Target.Pick(controls, "type", at), "操作类型不符");
                var pending = controls;
                RejectTarget(() => Target.Take(ref pending, "click", at, new CancellationToken(true)), "取消后不得执行");
                RejectTarget(() => Target.Take(ref pending, "click", at, CancellationToken.None), "旧画面已失效");
                pending = controls;
                Check(Target.Take(ref pending, "click", at, CancellationToken.None) == button && pending == null,
                    "同一画面只允许一次操作");
                Check(edit.Same(read().Single(c => c.Kind == "type")), "控件未改变");
                Target.MatchEdit(edit, read().Single(c => c.Kind == "type"));
                RejectTarget(() => Target.MatchEdit(null, edit), "未执行过输入不能改口覆盖");
                box.Text = "已接管";
                RejectTarget(() => Target.MatchEdit(edit, read().Single(c => c.Kind == "type")), "纠正前必须与上次写入内容一致");
                Check(!edit.Same(read().Single(c => c.Kind == "type")), "手动改写后不得覆盖");
                RejectTarget(() => Target.CompareFrame(controls, read()), "其他输入框变化时旧按钮也不得执行");
                box.AcceptsReturn = true;
                box.Text = "一段草稿\r\n第二段";
                Check(!read().Any(c => c.Kind == "type"), "拒绝替换多行内容");
                box.AcceptsReturn = false;
                box.Text = "123456";
                RejectTarget(() => read(), "不得分享疑似验证码");
                box.IsReadOnly = true;
                RejectTarget(() => read(), "只读框中的疑似验证码也不能分享");
                box.IsReadOnly = false;
                box.Text = "样本";
                stack.Children.Add(new PasswordBox());
                window.UpdateLayout();
                RejectTarget(() => read(), "密码控件禁止分享");
            }
            finally { window.Close(); }
        }
    }
}
