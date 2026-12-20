using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Skydive
{
    // 只在本机请求时启动。每个助手实例使用独立端口和临时访问密钥。
    sealed class LocalModel
    {
        const string Weights = "Qwen3VL-2B-Instruct-Q4_K_M.gguf";
        const string Projector = "mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf";
        public const string Name = "qwen3-vl-2b";
        static readonly string Folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LocalAI");
        static readonly string Server = Path.Combine(Folder, "llama-server.exe");
        Process process;
        public string Address { get; private set; }
        public string Key { get; private set; }
        public bool Ready { get { return process != null && !process.HasExited && ready; } }
        bool ready;

        public static bool Installed
        {
            get
            {
                return File.Exists(Server) && File.Exists(Path.Combine(Folder, Weights))
                    && File.Exists(Path.Combine(Folder, Projector));
            }
        }

        public void Stop()
        {
            ready = false;
            var child = process;
            process = null;
            Address = Key = null;
            if (child == null) return;
            try { if (!child.HasExited) child.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            finally { child.Dispose(); }
        }

        public async Task Ensure(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (Ready) return;
            if (process == null || process.HasExited) Start(false);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var child = process;
                using (var client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }))
                {
                    client.Timeout = TimeSpan.FromSeconds(2);
                    client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Key);
                    var url = Address + "/models";
                    for (int i = 0; i < 150; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        if (child != process || child.HasExited) break;
                        try
                        {
                            using (var response = await client.GetAsync(url, token))
                            {
                                token.ThrowIfCancellationRequested();
                                if (child == process && response.IsSuccessStatusCode)
                                {
                                    ready = true;
                                    return;
                                }
                            }
                        }
                        catch (HttpRequestException) { }
                        catch (TaskCanceledException) { token.ThrowIfCancellationRequested(); }
                        await Task.Delay(200, token);
                    }
                }
                token.ThrowIfCancellationRequested();
                Stop();
                if (attempt == 0) Start(true);
            }
            throw new InvalidOperationException("本机模型启动失败。");
        }

        void Start(bool cpu)
        {
            Stop();
            var listener = new TcpListener(IPAddress.Loopback, 0);
            int port;
            try { listener.Start(); port = ((IPEndPoint)listener.LocalEndpoint).Port; }
            finally { listener.Stop(); }
            Address = "http://127.0.0.1:" + port + "/v1";
            Key = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
            var start = new ProcessStartInfo(Server, "-m " + Weights + " -mm " + Projector + " --alias " + Name +
                " --host 127.0.0.1 --port " + port + " --offline --no-ui --no-agent --no-slots --log-disable" +
                " -np 1 -c 6144 -t 6 --cache-ram 0 --image-min-tokens 1024 --image-max-tokens 1152 --no-warmup" +
                (cpu ? " --device none -ngl 0 --no-mmproj-offload" : ""))
            { WorkingDirectory = Folder, CreateNoWindow = true, UseShellExecute = false };
            start.EnvironmentVariables["LLAMA_API_KEY"] = Key;
            process = Process.Start(start);
        }
    }
}
