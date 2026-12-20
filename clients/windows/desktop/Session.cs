using System;
using System.Text.RegularExpressions;
using System.Threading;

namespace Skydive
{
    sealed class Session
    {
        CancellationTokenSource pending;
        int turn;
        long? lastEscape;
        public bool Active { get; private set; }
        public bool Control { get; private set; }
        public CancellationToken Token { get { return pending.Token; } }

        public int Begin(bool control)
        {
            Active = true;
            Control = control;
            lastEscape = null;
            return Interrupt();
        }

        public int Interrupt()
        {
            ++turn;
            var old = pending;
            pending = Active ? new CancellationTokenSource() : null;
            if (old != null) { old.Cancel(); old.Dispose(); }
            return turn;
        }

        public bool Current(int id) { return Active && id == turn; }

        public void Stop()
        {
            Active = Control = false;
            lastEscape = null;
            Interrupt();
        }

        public bool Escape(long milliseconds)
        {
            if (lastEscape.HasValue && milliseconds - lastEscape.Value <= 1000)
            {
                Stop();
                return true;
            }
            lastEscape = milliseconds;
            return false;
        }
    }

    sealed class Practice
    {
        public string Title = "新建文档";
        public bool Saved;
        string previous;

        public void Prepare(string request)
        {
            if (Regex.IsMatch(request, @"^(?:请|帮我)?(?:(?:把|将)?标题(?:改为|改成|修改为|设为)|输入)"))
                previous = Title;
        }

        public string Resolve(string request, bool control)
        {
            string text = request.Trim().TrimEnd('。', '！', '!', '？', '?');
            text = Regex.Replace(text, @"^((?:把|将)?标题改成)[\p{L}\p{N}]{1,60}[，, ]*等等[，, ]*改成", "$1");
            if (Regex.IsMatch(text, @"^(?:请|帮我)?(?:指出|指一下|找到|圈出|标出|高亮|看看)?(?:一下)?[「“]?(保存|标题)[”」]?(?:按钮)?(?:的?位置|在哪[里儿]?)?$"))
                return text.Contains("保存") ? "save" : "title";
            if (Regex.IsMatch(text, @"^(?:请|帮我)?(?:点击|点一下|按下)保存(?:按钮)?$"))
            {
                if (control) { Saved = true; previous = null; }
                return "save";
            }
            if (Regex.IsMatch(text, @"^(?:向|往)?[上下](?:滚动|翻)(?:[一二两三123]页)?$"))
                return text.Contains("下") ? "down" : "up";
            var edit = Regex.Match(text,
                "^(?:请|帮我)?(?:(?:把|将)?标题(?:改为|改成|修改为|设为)|输入|(?<fix>(?:等等[，, ]*)?改成))\\s*" +
                "(?:“(?<value>[^”]+)”|「(?<value>[^」]+)」|\"(?<value>[^\"]+)\"|(?<value>[\\p{L}\\p{N} _-]{1,60}))$");
            if (!edit.Success || (edit.Groups["fix"].Success && (previous == null || previous != Title)))
                return null;
            string value = edit.Groups["value"].Value;
            if (value.Length > 120 || value.Trim().Length == 0 || Regex.IsMatch(value, @"然后|接着|并且|再点|再按")) return null;
            if (control) { Title = previous = value; Saved = false; }
            return "title";
        }
    }
}
