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
        Target target;
        string service = "http://127.0.0.1:11434/v1", model = "", secret = "";
        uint observing;
        System.Drawing.Point previousPointer;
        bool awaitingModel;
        int executingTurn = -1;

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
            var windows = sheet.Pick(Target.List(), -1);
            sheet.Note("兼容 Chat Completions 的服务地址和视觉模型名称");
            var address = sheet.Field(service);
            var name = sheet.Field(model);
            name.ToolTip = "填写已部署的视觉模型名称";
            sheet.Note("访问密钥可留空。只保留到本轮结束。");
            var password = sheet.Add(new PasswordBox { Padding = new Thickness(6), MaxLength = 1024 });
            var allow = sheet.Add(new CheckBox { Content = "允许代操作，每次执行前都要我确认" });
            sheet.Note("仅在你发出指令后生成单窗口预览，确认后才把截图、指令和最近三轮对话发送到所选服务。语音在本机转成文字。第三方服务可能收费。");
            if (!Confirm(sheet, "允许获取单窗口预览")) return;
            Target selected = windows.SelectedItem as Target;
            if (selected == null || !selected.Valid()) { status.Text = "窗口未选择或已变化，请重新选择。"; return; }
            if (!Model.Allowed(address.Text.Trim()) || string.IsNullOrWhiteSpace(name.Text))
            {
                status.Text = "需填视觉模型名称。服务请用 HTTPS 或本机地址，地址中不能放密钥。";
                return;
            }
            model = name.Text.Trim();
            service = new Uri(address.Text.Trim()).AbsoluteUri.TrimEnd('/');
            secret = password.Password; password.Clear();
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
            scope.ToolTip = target == null ? null : scope.Text + "\n" + model + " · " + service;
        }

        partial void EndSharing()
        {
            target = null;
            secret = "";
            awaitingModel = false;
            history.Clear();
        }

        bool TakenOver()
        {
            if (target == null) return false;
            if (!target.ForegroundAllowed()) return true;
            if (session.Current(executingTurn)) return LastInput() != observing;
            var current = System.Windows.Forms.Cursor.Position;
            bool moved = previousPointer != current;
            previousPointer = current;
            if (!target.IsForeground() && (!awaitingModel || IsMouseOver)) return false;
            return LastInput() != observing && (awaitingModel || !moved || GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0);
        }

        partial void WatchTarget()
        {
            if (target == null || dialog != null) return;
            if (!target.Valid() || TakenOver()) PauseTarget();
            else if (!awaitingModel || IsMouseOver) observing = LastInput();
        }

        void PauseTarget()
        {
            Stop();
            status.Text = "已暂停并关闭分享。检测到接管、窗口变化或焦点转移，请重新选择窗口。";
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
                if (bound == null || !bound.Valid() || !bound.ForegroundAllowed()) { PauseTarget(); return; }
                status.Text = "正在生成本机预览…";
                observing = LastInput();
                awaitingModel = true;
                byte[] jpeg = await OnTarget(delegate { return bound.Capture(token); }, token);
                if (!session.Current(id)) return;
                if (!bound.Valid() || TakenOver()) { PauseTarget(); return; }
                awaitingModel = false;
                var view = new Sheet(this, "确认本次发送");
                view.Note(bound.ToString());
                view.Preview(jpeg);
                view.Note("发送给 " + model + "\n" + service + "\n指令  " + input +
                    "\n附带本轮最近 " + history.Count + " 条对话记录" +
                    (instructions == "" ? "" : "\n自定义指令  " + instructions));
                foreach (var turn in history) view.Note("你  " + turn.input + "\n助手  " + turn.reply);
                if (!Confirm(view, "仅发送这张图和上述内容") || !session.Current(id))
                {
                    if (session.Current(id)) status.Text = "已取消，本次画面未发送。";
                    return;
                }
                if (!bound.Valid() || !bound.ForegroundAllowed()) { PauseTarget(); return; }
                var request = new
                {
                    url = service, model = model, key = secret, instructions = instructions,
                    input = input, history = history.ToArray(), control = session.Control,
                    width = (int)bound.Bounds.Width, height = (int)bound.Bounds.Height, jpeg = Convert.ToBase64String(jpeg)
                };
                status.Text = "正在等模型回复，移动鼠标或按键即可接管。";
                observing = LastInput();
                awaitingModel = true;
                var reply = await Task.Run(delegate { return Model.Call(request, token); }, token);
                if (!session.Current(id)) return;
                if (!bound.Valid() || TakenOver()) { PauseTarget(); return; }
                awaitingModel = false;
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
                        awaitingModel = true;
                        await Task.Delay(delay, token);
                        if (!session.Current(id)) return;
                        if (!bound.Valid() || TakenOver()) { PauseTarget(); return; }
                        string result = await OnTarget(delegate { return bound.Execute(reply.kind, reply.x, reply.y, reply.value, token, reply.correction); }, token);
                        if (!session.Current(id)) return;
                        status.Text = result;
                    }
                }
                history.Add(new Turn { input = input, reply = status.Text });
                if (history.Count > 3) history.RemoveAt(0);
                ReadReply(status.Text);
            }
            catch (Exception ex)
            {
                if (!session.Current(id)) return;
                Stop();
                status.Text = ex is Target.Refused ? ex.Message :
                    "已停止，请检查窗口状态和模型组件，重新选择窗口后再试。";
            }
            finally
            {
                if (session.Current(id)) awaitingModel = false;
                if (executingTurn == id) executingTurn = -1;
            }
        }
    }
}
