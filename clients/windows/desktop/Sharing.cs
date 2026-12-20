using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Skydive
{
    sealed partial class Desktop
    {
        [StructLayout(LayoutKind.Sequential)]
        struct InputStamp { public uint Size, Time; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref InputStamp stamp);
        static uint LastInput()
        {
            var stamp = new InputStamp { Size = 8 };
            if (!GetLastInputInfo(ref stamp)) return 0;
            return stamp.Time;
        }

        readonly SemaphoreSlim access = new SemaphoreSlim(1, 1);
        sealed class Turn
        {
            public string input { get; set; }
            public string reply { get; set; }
        }
        readonly List<Turn> history = new List<Turn>();
        readonly LocalModel local = new LocalModel();
        static bool CanChat { get { return LocalModel.Installed && Model.Available; } }
        bool builtin;
        Target target;
        string service = "http://127.0.0.1:11434/v1", model = "", secret = "";
        uint observing;
        System.Drawing.Point previousPointer;
        int executingTurn = -1;

        bool StartChat()
        {
            if (!CanChat)
            {
                status.Text = "未找到本机模型组件。请使用完整本机版，或点「选窗口」配置服务。";
                return false;
            }
            builtin = true;
            session.Begin(false);
            UpdateMode();
            return true;
        }

        async Task<Suggestion> RequestModel(string input, byte[] jpeg, Target window, CancellationToken token)
        {
            if (builtin)
            {
                status.Text = local.Ready ? "正在本机思考…" : "正在加载本机模型，首次使用请稍候…";
                await local.Ensure(token);
                token.ThrowIfCancellationRequested();
                status.Text = window == null ? "正在本机回答…" : "正在本机识别窗口…";
            }
            var request = new
            {
                builtin = builtin, url = builtin ? local.Address : service, model = builtin ? LocalModel.Name : model,
                key = builtin ? local.Key : secret, instructions = instructions, input = input, history = history.ToArray(),
                control = window != null && session.Control,
                width = window == null ? 0 : (int)window.Bounds.Width, height = window == null ? 0 : (int)window.Bounds.Height,
                jpeg = jpeg == null ? "" : Convert.ToBase64String(jpeg)
            };
            return await Task.Run(delegate { return Model.Call(request, token); }, token);
        }

        void Respond(string input, string answer)
        {
            status.Text = answer;
            history.Add(new Turn { input = input, reply = answer });
            if (history.Count > 3) history.RemoveAt(0);
            ReadReply(answer);
        }

        partial void SelectWindow()
        {
            Stop();
            if (!Model.Available)
            {
                status.Text = "未找到模型组件。请解压完整便携包，或运行源码构建说明中的准备步骤。";
                return;
            }
            var sheet = new Sheet(this, "选择窗口与服务  ·  Baytale Skydive");
            sheet.Note("只允许下列一个窗口。先把它移到悬浮条下方，并关闭含有密码、验证码或私人信息的页面。");
            var choices = new List<object> { "请选择要分享的窗口" };
            choices.AddRange(Target.List());
            if (choices.Count == 1) choices[0] = "未找到可分享窗口，请打开应用并取消最小化后重试";
            var windows = sheet.Pick(choices.ToArray(), 0);
            sheet.Note("选择视觉模型");
            var engines = sheet.Pick(CanChat ? new[] { "本机 · Qwen3-VL 2B（无需密钥）", "自定义模型服务" } :
                new[] { "自定义模型服务" }, 0);
            var custom = sheet.Add(new TextBlock { Text = "兼容 Chat Completions 的服务地址" });
            var address = sheet.Field(service);
            var modelLabel = sheet.Add(new TextBlock { Text = "视觉模型名称" });
            var name = sheet.Field(model);
            var secretLabel = sheet.Add(new TextBlock { Text = "访问密钥（可留空，仅本轮有效）" });
            var password = sheet.Add(new PasswordBox { Padding = new Thickness(6), MaxLength = 1024, ToolTip = "访问密钥可留空，只保留到本轮结束。" });
            Action display = delegate
            {
                var show = CanChat && engines.SelectedIndex == 0 ? Visibility.Collapsed : Visibility.Visible;
                custom.Visibility = address.Visibility = name.Visibility = password.Visibility = show;
                modelLabel.Visibility = secretLabel.Visibility = show;
            };
            display();
            engines.SelectionChanged += delegate { display(); };
            var allow = sheet.Add(new CheckBox { Content = "允许代操作，每次执行前都要我确认" });
            sheet.Note("每轮操作前预览截图。本机模型离线处理。自定义服务会收到你确认的截图、指令和最近三轮对话，可能收费。");
            if (!Confirm(sheet, "允许获取单窗口预览")) return;
            Target selected = windows.SelectedItem as Target;
            if (selected == null || !selected.Valid()) { status.Text = "窗口未选择或已变化，请重新选择。"; return; }
            builtin = CanChat && engines.SelectedIndex == 0;
            if (!builtin && (!Model.Allowed(address.Text.Trim()) || string.IsNullOrWhiteSpace(name.Text)))
            {
                status.Text = "需填视觉模型名称。服务请用 HTTPS 或本机地址，地址中不能放密钥。";
                return;
            }
            if (!builtin)
            {
                model = name.Text.Trim();
                service = new Uri(address.Text.Trim()).AbsoluteUri.TrimEnd('/');
                secret = password.Password;
            }
            password.Clear();
            target = selected;
            observing = LastInput();
            session.Begin(allow.IsChecked == true);
            UpdateMode();
            status.Text = "已选定窗口。每次发送前都可以查看画面。";
            if (focusPrompt) prompt.Focus();
        }

        partial void UpdateScope()
        {
            if (target != null) scope.Text = target.ToString();
            scope.ToolTip = target == null ? null : scope.Text + "\n" + (builtin ? "本机 · Qwen3-VL 2B" : model + " · " + service);
        }

        partial void EndSharing()
        {
            local.Stop();
            builtin = false;
            target = null;
            secret = "";
            history.Clear();
        }

        bool CheckWindow()
        {
            if (target == null) return false;
            if (!target.Valid()) return PauseTarget("分享窗口已发生变化");
            if (!target.ForegroundAllowed()) return PauseTarget("已切换到其他应用");
            if (session.Current(executingTurn))
                return LastInput() == observing || PauseTarget("确认后检测到新的输入");
            var current = System.Windows.Forms.Cursor.Position;
            bool moved = previousPointer != current;
            previousPointer = current;
            if (target.IsForeground() && LastInput() != observing && (!moved || GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0))
                return PauseTarget("你已接管分享窗口");
            return true;
        }

        partial void WatchTarget()
        {
            if (target == null || dialog != null) return;
            if (CheckWindow() && !session.Current(executingTurn)) observing = LastInput();
        }

        bool PauseTarget(string reason)
        {
            Stop();
            status.Text = reason + "，已停止分享。请重新选择窗口。";
            return false;
        }

        async Task<T> OnTarget<T>(Func<T> operation, CancellationToken token)
        {
            await access.WaitAsync(token);
            try { return await Task.Run(operation, token); }
            finally { access.Release(); }
        }

        partial void Ask(string input, int id) { RunTurn(input, id); }

        async void RunTurn(string input, int id)
        {
            Target bound = target;
            CancellationToken token = session.Token;
            try
            {
                if (bound == null)
                {
                    var answer = await RequestModel(input, null, null, token);
                    if (!session.Current(id)) return;
                    if (answer.kind == "say") Respond(input, answer.text);
                    else status.Text = "本机未能生成回答，请点停止后重新提问。";
                    return;
                }
                if (!CheckWindow()) return;
                status.Text = "正在生成本机预览…";
                observing = LastInput();
                byte[] jpeg = await OnTarget(delegate { return bound.Capture(token); }, token);
                if (!session.Current(id)) return;
                if (!CheckWindow()) return;
                var view = new Sheet(this, "确认本次发送");
                view.Note(bound.ToString());
                view.Preview(jpeg);
                view.Note((builtin ? "本机处理 · Qwen3-VL 2B，画面不外发" : "发送给 " + model + "\n" + service) + "\n指令  " + input +
                    "\n附带本轮最近 " + history.Count + " 条对话记录" +
                    (instructions == "" ? "" : "\n自定义指令  " + instructions));
                foreach (var turn in history) view.Note("你  " + turn.input + "\n助手  " + turn.reply);
                if (!Confirm(view, builtin ? "允许本机查看这张图" : "仅发送这张图和上述内容") || !session.Current(id))
                {
                    if (session.Current(id)) status.Text = "已取消，本次画面未发送。";
                    return;
                }
                if (!CheckWindow()) return;
                status.Text = "正在等模型回复，点停止即可中断。";
                observing = LastInput();
                var reply = await RequestModel(input, jpeg, bound, token);
                if (!session.Current(id)) return;
                if (!CheckWindow()) return;
                if (reply == null || string.IsNullOrWhiteSpace(reply.text)) throw new InvalidOperationException();
                status.Text = reply.text;
                if (reply.kind == "error") return;
                if (reply.kind != "say")
                {
                    var center = Target.Pixel(bound.Bounds, reply.x, reply.y);
                    marker.Mark(new Rect(center.X - 20, center.Y - 15, 40, 30), reply.text, delegate { return session.Current(id) && bound.Valid(); });
                    if (session.Control && reply.kind != "point")
                    {
                        string effect;
                        switch (reply.kind)
                        {
                            case "type": effect = "将替换输入框全文为\n" + reply.value; break;
                            case "click": effect = "将点击标记处的按钮"; break;
                            case "scroll": effect = "翻页数（正数向下）  " + reply.value; break;
                            default: throw new InvalidOperationException();
                        }
                        var confirm = new Sheet(this, "核对目标与影响");
                        confirm.Note(bound.ToString() + "\n目标控件  " + bound.Describe(reply.kind, reply.x, reply.y, reply.correction) + "\n" + effect);
                        confirm.Note("模型说明  " + reply.text + "\n请检查绿色标注。外发、支付、删除、发布或账户操作请取消后手动完成。");
                        if (!Confirm(confirm, "只允许这一步") || !session.Current(id))
                        {
                            if (session.Current(id)) status.Text = "未执行。";
                            return;
                        }
                        marker.Clear();
                        executingTurn = id;
                        observing = LastInput();
                        await Task.Delay(delay, token);
                        if (!session.Current(id)) return;
                        if (!CheckWindow()) return;
                        string result = await OnTarget(delegate { return bound.Execute(reply.kind, reply.x, reply.y, reply.value, token, reply.correction); }, token);
                        if (!session.Current(id)) return;
                        status.Text = result;
                    }
                }
                Respond(input, status.Text);
            }
            catch (Exception ex)
            {
                if (!session.Current(id)) return;
                bool offline = builtin;
                Stop();
                status.Text = ex is Target.Refused ? ex.Message :
                    offline ? "本机模型未能运行，请检查 LocalAI 组件是否完整，关闭占用显存的程序后重试。" :
                    "已停止，请检查窗口状态和模型组件，重新选择窗口后再试。";
            }
            finally
            {
                if (executingTurn == id) executingTurn = -1;
            }
        }
    }
}
