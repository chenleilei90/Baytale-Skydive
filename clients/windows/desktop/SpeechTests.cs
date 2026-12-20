using System;
using System.Windows;
using System.Windows.Controls;

namespace Skydive
{
    static partial class Tests
    {
        static partial void SpeechTests()
        {
            var desktop = new Desktop();
            try { desktop.CheckVoice(); }
            finally { desktop.Close(); }
        }
    }

    sealed partial class Desktop
    {
        internal void CheckVoice()
        {
            session.Begin(true);
            Listen(delegate { throw new InvalidOperationException(); });
            Tests.Check(!listening && status.Text.Contains("文字") && session.Active, "缺少识别器或麦克风仍能用文字");
            locale = "invalid language";
            Listen(delegate { throw new InvalidOperationException(); });
            Tests.Check(!listening && status.Text.Contains("语言") && !status.Text.Contains("麦克风"), "缺少语言包时单独提示");
            locale = "zh-CN";

            // 只向练习窗口回放转写结果，不访问声音设备。
            practice = new PracticeWindow { ShowActivated = false, ShowInTaskbar = false };
            practice.Show();
            delay = 0;
            listening = true;
            int id = voiceId;
            var previous = session.Token;
            SpeechStarted(id);
            Tests.Check(previous.IsCancellationRequested, "开口立即打断旧任务");
            VoiceResult(id, "把标题改成周报", 1);
            SpeechStarted(id);
            Tests.Check(!marker.IsVisible, "开口清除旧标注");
            VoiceResult(id, "等等，改成月报", 1);
            Tests.Check(practice.TitleBox.Text == "月报", "语音改口");
            SpeechStarted(id);
            VoiceResult(id, "不要点击保存", 1);
            Tests.Check(!practice.Data.Saved, "语音否定句不执行");
            SpeechStarted(id);
            VoiceResult(id, "点击保存", .1f);
            Tests.Check(!practice.Data.Saved, "低置信度不执行");
            SpeechStarted(id);
            Accept("把标题改成季报");
            VoiceResult(id, "点击保存", 1);
            Tests.Check(!practice.Data.Saved, "不覆盖后来输入的文字");

            previous = session.Token;
            ToggleVoice();
            Tests.Check(!listening && !previous.IsCancellationRequested && session.Active, "静音不结束文字任务");
            Tests.Check((string)Find<Button>("Mic").Content == "语音", "静音提示");
            listening = true;
            VoiceResult(id, "停止", 1);
            Tests.Check(session.Active, "重新开麦忽略前一次识别结果");

            id = voiceId;
            once = true;
            SpeechStarted(id);
            VoiceResult(id, "点击保存", 1);
            Tests.Check(practice.Data.Saved && !listening && session.Active, "只听一句后关麦");
            once = false;
            listening = true;
            id = voiceId;
            dialog = new Window { ShowActivated = false, ShowInTaskbar = false };
            dialog.Show();
            previous = session.Token;
            SpeechStarted(id);
            Tests.Check(previous.IsCancellationRequested && !dialog.IsVisible, "确认期间开口立即作废旧动作");
            VoiceResult(id, "把标题改成周报", 1);
            Tests.Check(practice.Data.Title == "季报", "语音不能代替确认");
            dialog = new Window { ShowActivated = false, ShowInTaskbar = false };
            dialog.Show();
            SpeechStarted(id);
            VoiceResult(id, "先停一下。", .1f);
            Tests.Check(!dialog.IsVisible && !session.Active && !listening, "确认时仍能喊停");
            dialog = null;
            VoiceResult(id, "点击保存", 1);
            Tests.Check(!session.Active && practice == null, "迟到的语音不能重启练习");
            session.Begin(false);
            listening = true;
            VoiceResult(voiceId, "Stop.", 1);
            Tests.Check(!session.Active, "英文停止");
        }
    }
}
