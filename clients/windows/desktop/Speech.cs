using System;
using System.Globalization;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Windows.Controls;

namespace Skydive
{
    sealed partial class Desktop
    {
        SpeechRecognitionEngine microphone;
        SpeechSynthesizer speaker;
        bool listening;
        int voiceId, speechTurn;

        partial void ToggleVoice()
        {
            if (listening)
            {
                Mute();
                status.Text = "麦克风已关闭，仍可输入文字。";
                return;
            }
            if (!session.Active) StartPractice();
            CancelReading();
            Listen(r => r.SetInputToDefaultAudioDevice());
        }

        static void LoadSpeech(SpeechRecognitionEngine engine, bool practiceMode)
        {
            var culture = engine.RecognizerInfo.Culture;
            var commands = new GrammarBuilder { Culture = culture };
            var phrases = new Choices();
            if (culture.Name == "zh-CN")
            {
                phrases.Add("停止", "先停一下", "停一下", "暂停", "别动", "结束分享");
                if (practiceMode)
                    phrases.Add("指出保存位置", "帮我指出保存位置", "把标题改成周报", "等等，改成月报",
                        "把标题改成周报，等等，改成月报", "点击保存", "不要点击保存", "向下滚动两页");
            }
            else phrases.Add("stop", "pause");
            commands.Append(phrases);
            engine.LoadGrammar(new DictationGrammar());
            engine.LoadGrammar(new Grammar(commands));
        }

        void Listen(Action<SpeechRecognitionEngine> setInput)
        {
            int id = ++voiceId;
            speechTurn = -1;
            string failure = "找不到所选语言的本机识别器，请安装 Windows 语音包，或输入文字。";
            try
            {
                var engine = microphone = new SpeechRecognitionEngine(CultureInfo.GetCultureInfo(locale));
                LoadSpeech(engine, practice != null);
                failure = "无法开启麦克风，请检查默认录音设备和麦克风权限，或输入文字。";
                setInput(engine);
                engine.SpeechDetected += delegate { Dispatcher.BeginInvoke(new Action(() => SpeechStarted(id))); };
                engine.SpeechRecognized += delegate(object sender, SpeechRecognizedEventArgs e)
                {
                    Dispatcher.BeginInvoke(new Action(() => VoiceResult(id, e.Result.Text, e.Result.Confidence)));
                };
                engine.SpeechRecognitionRejected += delegate
                {
                    Dispatcher.BeginInvoke(new Action(() => VoiceResult(id, "", 0)));
                };
                engine.RecognizeCompleted += delegate(object sender, RecognizeCompletedEventArgs e)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (id != voiceId) return;
                        Mute();
                        status.Text = e.Error == null ? "没有听清，请重新开麦或输入文字。" : "语音中断，请检查麦克风或输入文字。";
                    }));
                };
                engine.RecognizeAsync(once ? RecognizeMode.Single : RecognizeMode.Multiple);
                if (!listening)
                    status.Text = once ? "本机只听一句，说完自动关麦。" : "正在本机听取指令。点「关麦」可切换到文字。";
                listening = true;
                Find<Button>("Mic").Content = "关麦";
            }
            catch (Exception)
            {
                Mute();
                status.Text = failure;
            }
        }

        void SpeechStarted(int id)
        {
            if (id != voiceId || !listening || !session.Active) return;
            speechTurn = session.Interrupt();
            awaitingModel = false;
            marker.Clear();
            if (dialog != null && dialog.IsVisible) dialog.Close();
            status.Text = "正在听…";
        }

        void VoiceResult(int id, string text, float confidence)
        {
            if (id != voiceId || !listening || !session.Active) return;
            string word = text.Trim().TrimEnd('.', '!').ToLowerInvariant();
            if (IsStop(text) || word == "stop" || word == "pause") { Stop(); return; }
            if (once) Mute();
            if (dialog != null || !session.Current(speechTurn)) return;
            if (confidence < .3f || string.IsNullOrWhiteSpace(text))
            {
                status.Text = once ? "没有听清，请重新开麦或输入文字。" : "没有听清，请再说一次或输入文字。";
                return;
            }
            Accept(text);
        }

        void ReleaseMicrophone()
        {
            // 设备关闭后，已排队的识别事件也必须作废。
            ++voiceId;
            var old = microphone;
            microphone = null;
            if (old != null) old.Dispose();
        }

        void Mute()
        {
            listening = false;
            ReleaseMicrophone();
            Find<Button>("Mic").Content = "语音";
        }

        partial void EndVoice()
        {
            Mute();
            CancelReading();
        }

        void CancelReading()
        {
            var old = speaker;
            speaker = null;
            if (old == null) return;
            old.SpeakAsyncCancelAll();
            old.Dispose();
        }

        partial void ReadReply(string text)
        {
            if (!spoken || !session.Active) return;
            CancelReading();
            // 朗读时释放麦克风，避免把系统声音识别成下一条指令。
            ReleaseMicrophone();
            try
            {
                var voice = speaker = new SpeechSynthesizer();
                voice.SelectVoiceByHints(VoiceGender.NotSet, VoiceAge.NotSet, 0, CultureInfo.GetCultureInfo(locale));
                voice.SpeakCompleted += delegate(object sender, SpeakCompletedEventArgs e)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (voice == speaker) FinishReading(e.Error != null);
                    }));
                };
                voice.SpeakAsync(text);
            }
            catch (Exception) { FinishReading(true); }
        }

        void FinishReading(bool failed)
        {
            CancelReading();
            if (listening && session.Active) Listen(r => r.SetInputToDefaultAudioDevice());
            if (failed) status.Text += "（朗读失败，请检查系统语音和扬声器。）";
        }
    }
}
