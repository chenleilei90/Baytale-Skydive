using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Skydive
{
    sealed class Suggestion
    {
        public string kind { get; set; }
        public bool correction { get; set; }
        public int x { get; set; }
        public int y { get; set; }
        public string value { get; set; }
        public string text { get; set; }
    }

    static class Model
    {
        static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
        static readonly string Bundled = Path.Combine(Home, "SkydiveModel", "SkydiveModel.exe");
        static readonly string Python = Path.GetFullPath(Path.Combine(Home, @"..\..\..\..\.venv\Scripts\python.exe"));
        static readonly string Bridge = Path.GetFullPath(Path.Combine(Home, @"..\bridge.py"));
        public static bool Available { get { return File.Exists(Bundled) || (File.Exists(Python) && File.Exists(Bridge)); } }

        public static bool Allowed(string url)
        {
            Uri uri;
            return Uri.TryCreate(url, UriKind.Absolute, out uri) && !string.IsNullOrEmpty(uri.Host)
                && uri.UserInfo == "" && uri.Query == "" && uri.Fragment == "" && !url.Contains("\\")
                && (uri.Scheme == "https" || (uri.Scheme == "http" &&
                    (uri.Host == "localhost" || uri.Host == "127.0.0.1" || uri.Host == "[::1]")));
        }

        public static Suggestion Call(object request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
            var bytes = Encoding.UTF8.GetBytes(json.Serialize(request));
            bool frozen = File.Exists(Bundled);
            var start = new ProcessStartInfo(frozen ? Bundled : Python,
                frozen ? "" : "-I -X utf8 \"" + Bridge + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
                WorkingDirectory = Home
            };
            using (var worker = Process.Start(start))
            using (var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                lifetime.CancelAfter(95000);
                using (lifetime.Token.Register(delegate
                {
                    try { if (!worker.HasExited) worker.Kill(); }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }))
                {
                    using (var pipe = worker.StandardInput.BaseStream) pipe.Write(bytes, 0, bytes.Length);
                    string output = worker.StandardOutput.ReadToEnd();
                    worker.WaitForExit();
                    token.ThrowIfCancellationRequested();
                    if (worker.ExitCode != 0 || output.Length > 65536)
                        throw new InvalidOperationException("模型进程已停止，请检查服务或重试。");
                    return json.Deserialize<Suggestion>(output);
                }
            }
        }
    }
}
