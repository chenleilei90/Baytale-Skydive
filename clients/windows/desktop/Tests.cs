using System;
using System.Text;

namespace Skydive
{
    static partial class Tests
    {
        static int count;
        internal static void Check(bool ok, string test)
        {
            if (!ok) throw new InvalidOperationException(test);
            ++count;
        }

        static partial void TargetTests();
        static partial void SpeechTests();
        static partial void ModelTests();
        static partial void PanelTests();

        [STAThread]
        public static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            try
            {
                if (args.Length == 1 && args[0] == "--fixture") return Fixture();
                if (args.Length == 1 && args[0] == "--exercise") { Exercise(); return 0; }
                var s = new Session();
                Check(!s.Active && !s.Control && !s.Current(0), "启动时无授权");
                int guide = s.Begin(false);
                Check(s.Current(guide) && !s.Control, "指导无执行权限");
                int action = s.Begin(true);
                Check(s.Control && !s.Current(guide), "变更模式作废旧回复");
                var token = s.Token;
                int revision = s.Interrupt();
                Check(token.IsCancellationRequested && !s.Current(action) && s.Current(revision), "改口取消旧任务");
                Check(!s.Escape(23) && !s.Escape(1024) && s.Escape(1900), "双按时间窗口");
                Check(!s.Active && !s.Current(revision), "急停");
                s.Stop();
                s.Stop();
                Check(!s.Active && !s.Control && !s.Current(s.Interrupt()), "重复停止");
                var p = new Practice();
                Check(p.Resolve("帮我指出保存位置", false) == "save" && !p.Saved, "指导");
                Check(p.Resolve("把标题改成周报", false) == "title" && p.Title != "周报", "仅指导");
                Check(p.Resolve("把标题改成周报", true) == "title" && p.Title == "周报", "改标题");
                Check(p.Resolve("等等，改成月报", true) == "title" && p.Title == "月报", "改口");
                p.Title = "手动修改";
                Check(p.Resolve("改成下周", true) == null && p.Title == "手动修改", "用户已接管");
                Check(p.Resolve("不要点击保存", true) == null && !p.Saved, "否定");
                Check(p.Resolve("点击保存", true) == "save" && p.Saved, "练习保存");
                Check(p.Resolve("把标题改成周报，等等，改成月报", true) == "title" && p.Title == "月报", "同一句内纠正");
                p.Prepare("把标题改成日报");
                Check(p.Resolve("等等，改成季报", true) == "title" && p.Title == "季报", "尚未写入时纠正");
                p.Prepare("把标题改成周报");
                p.Title = "手改";
                Check(p.Resolve("等等，改成季报", true) == null && p.Title == "手改", "改口前已手动编辑");
                Check(p.Resolve("把标题改成周报，然后点击保存", true) == null, "拒绝多步");
                Check(p.Resolve("输入“  简报🎤，二  ”", true) == "title" && p.Title == "  简报🎤，二  ", "保留原文");
                TargetTests();
                SpeechTests();
                ModelTests();
                PanelTests();
                Console.WriteLine("Windows checks passed: " + count);
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
