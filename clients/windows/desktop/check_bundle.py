"""用合成的单帧和本机服务核对解压后的模型组件。"""

import base64
import json
import subprocess
import sys
import threading
from http.server import BaseHTTPRequestHandler, HTTPServer
from io import BytesIO
from pathlib import Path

from PIL import Image


def check(folder):
    worker = Path(folder) / "SkydiveModel" / "SkydiveModel.exe"
    buf = BytesIO()
    Image.new("RGB", (240, 180), (28, 132, 115)).save(buf, format="JPEG")
    jpeg = base64.b64encode(buf.getvalue()).decode()
    requests = []

    class Handler(BaseHTTPRequestHandler):
        def do_POST(self):
            requests.append((self.path, json.loads(self.rfile.read(int(self.headers["Content-Length"])))))
            self.send_response(200)
            self.send_header("Content-Type", "text/event-stream")
            self.end_headers()
            response = dict(kind="click", x=310, y=180, text="保存练习")
            event = {"choices": [{"delta": {"content": json.dumps(response)}}]}
            self.wfile.write(f"data: {json.dumps(event)}\n\ndata: [DONE]\n\n".encode())

    with HTTPServer(("127.0.0.1", 0), Handler) as server:
        threading.Thread(target=server.serve_forever, daemon=True).start()
        try:
            for mode in (False, True):
                data = dict(
                    url=f"http://127.0.0.1:{server.server_port}/v1",
                    model="test",
                    input="点击保存",
                    width=240,
                    height=180,
                    jpeg=jpeg,
                    control=mode,
                    history=[dict(input="刚才的问题", reply="上次回答")],
                )
                result = subprocess.run(
                    [worker], input=json.dumps(data, ensure_ascii=False).encode(), capture_output=True, timeout=20
                )
                assert result.returncode == 0, result.stderr.decode(errors="replace")
                output = json.loads(result.stdout)
                assert output["kind"] == ("click" if mode else "point") and output["text"] == "保存练习", output
                path, body = requests[-1]
                assert path == "/v1/chat/completions" and body["stream"] and body["model"] == "test"
                assert body["messages"][-2]["content"] == "上次回答"
                content = body["messages"][-1]["content"]
                assert content[0]["image_url"]["url"] == "data:image/jpeg;base64," + jpeg
                assert "点击保存" in content[1]["text"]
        finally:
            server.shutdown()
    assert len(requests) == 2
    print("Portable model: guide + control passed")


if __name__ == "__main__":
    check(sys.argv[1])
