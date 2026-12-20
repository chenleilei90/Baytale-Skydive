using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Skydive
{
    static partial class Tests
    {
        static partial void PanelTests()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var desktop = new Desktop { ShowActivated = false, ShowInTaskbar = false };
            try { desktop.CheckPanel(); }
            finally { desktop.Close(); app.Shutdown(); }
        }
    }

    sealed partial class Desktop
    {
        internal void CheckPanel()
        {
            Show();
            UpdateLayout();
            Tests.Check(IsLoaded && ActualWidth >= 600 && ActualHeight > 100, "悬浮条启动");
            Tests.Check(!session.Active && practice == null && scope.Text == "未分享", "无初始采集");
            StartPractice();
            Accept("指出保存位置");
            Tests.Check(marker.IsVisible && !practice.Data.Saved, "标注保存");
            marker.Clear();
            Tests.Check(!marker.IsVisible, "清除");
            delay = 0;
            ChangeMode();
            Accept("把标题改成周报");
            Tests.Check(practice.TitleBox.Text == "周报", "控件输入");
            Accept("等等，改成月报");
            Tests.Check(practice.TitleBox.Text == "月报", "纠正控件输入");
            Accept("点击保存");
            Tests.Check(practice.Data.Saved, "真实练习控件保存");
            Accept("先停一下");
            Tests.Check(!session.Active && practice == null && !marker.IsVisible, "口令停止");
        }
    }
}
