using System;
using System.Threading;

namespace Skydive
{
    static partial class Tests
    {
        static partial void ModelTests()
        {
            Check(Model.Allowed("http://127.0.0.1:11434/v1"), "本机服务");
            Check(Model.Allowed("https://example.org/v1"), "加密服务");
            Check(!Model.Allowed("https://name:password@example.org/v1"), "禁止地址内密钥");
            Check(!Model.Allowed("http://example.org/v1"), "禁止明文远程");
            Check(!Model.Allowed("https://example.org/?token=abc"), "禁止参数");
            Check(!Model.Allowed("file:///tmp/file"), "禁止文件");
            if (Model.Available)
            {
                var request = new { url = "http://127.0.0.1:1/v1", model = "dummy", input = "向下滚动两页", control = true, jpeg = "Zml4dHVyZQ==" };
                var result = Model.Call(request, CancellationToken.None);
                Check(result.kind == "scroll" && result.value == "2" && result.text == request.input, "桌面与中文服务互通");
                try { Model.Call(request, new CancellationToken(true)); Check(false, "已取消仍调用"); }
                catch (OperationCanceledException) { Check(true, "已取消"); }
            }
        }
    }
}
