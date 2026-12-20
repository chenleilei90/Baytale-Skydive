using System;
using System.IO;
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
            // 在窗口加载前隔离指令文件，避免读写本机用户的偏好。
            memoryFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "panel-" + Guid.NewGuid().ToString("N"), "instructions.txt");
            Show();
            UpdateLayout();
            Tests.Check(IsLoaded && ActualWidth >= 600 && ActualHeight > 100, "悬浮条启动");
            Tests.Check(!session.Active && practice == null && scope.Text.Contains("未分享"), "无初始采集");
            Tests.Check(!RememberInstruction, "首次打开不记住指令");
            instructions = "只用中文";
            Tests.Check(SaveInstruction(instructions) && RememberInstruction, "保存指令后保持勾选");
            Tests.Check(SaveInstruction("") && !RememberInstruction && instructions == "只用中文", "取消记住仅保留本次指令");
            instructions = "";
            LoadInstruction();
            Tests.Check(!RememberInstruction, "清空后重启不再勾选");
            File.WriteAllText(memoryFile, "   ");
            LoadInstruction();
            Tests.Check(!RememberInstruction, "空白指令不恢复勾选");
            File.WriteAllText(memoryFile, "只用中文");
            LoadInstruction();
            Tests.Check(RememberInstruction && instructions == "只用中文", "重新加载已保存的指令");
            instructions = "未保存的新指令";
            using (File.OpenRead(memoryFile))
                Tests.Check(!SaveInstruction(instructions) && !RememberInstruction, "写入失败不把新指令标为已记住");
            Tests.Check(!session.Active && practice == null, "启动不共享");
            if (LocalModel.Installed)
            {
                StartChat();
                Tests.Check(session.Active && practice == null && target == null && !session.Control,
                    "直接提问进入本机对话，不打开练习或采集窗口");
                Stop();
            }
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
