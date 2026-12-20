"""合成图像与本机模拟服务验证，不访问外部服务。"""

import asyncio
import base64
import json

import httpx
import pytest

from freefall import desktop_zh
from freefall.providers import _http


def sample(**changes):
    data = dict(
        url="http://127.0.0.1:8099/v1",
        model="test",
        input="点击保存",
        jpeg=base64.b64encode(b"fixture").decode(),
        width=420,
        height=250,
        control=False,
        history=[],
    )
    return data | changes


def test_guide_only(monkeypatch):
    def response(request):
        payload = json.loads(request.content)
        assert request.url.path == "/v1/chat/completions"
        assert payload["model"] == "test"
        parts = payload["messages"][-1]["content"]
        assert parts[0]["image_url"]["url"] == "data:image/jpeg;base64,Zml4dHVyZQ=="
        assert "保存" in parts[1]["text"]
        answer = dict(kind="click", x=400, y=100, text="保存按钮")
        stream = json.dumps({"choices": [{"delta": {"content": json.dumps(answer)}}]})
        return httpx.Response(200, text=f"data: {stream}\n\ndata: [DONE]\n\n")

    async def run():
        async with httpx.AsyncClient(transport=httpx.MockTransport(response)) as client:
            monkeypatch.setattr(_http, "client", lambda _: client)
            assert (await desktop_zh.reply(sample()))["kind"] == "point"
            assert (await desktop_zh.reply(sample(control=True)))["kind"] == "click"
            for phrase in ("不要点保存", "点击保存然后关闭", "先保存，再关闭", "保存在哪里？", "点保存并退出"):
                assert (await desktop_zh.reply(sample(control=True, input=phrase)))["kind"] == "point"

    asyncio.run(run())


@pytest.mark.parametrize("url", ["http://example.org", "https://a:b@example.org", "ftp://localhost", "https://a/?k=1"])
def test_refuse_endpoint(url):
    with pytest.raises(ValueError):
        asyncio.run(desktop_zh.reply(sample(url=url)))


@pytest.mark.parametrize(
    "result",
    [
        {"kind": "shell"},
        {"kind": "click", "x": 1000, "y": 4},
        {"kind": "click", "x": -1, "y": 5},
        {"kind": "type", "x": 3, "y": 5, "value": "hello\n"},
        {"kind": "type", "x": True, "y": 5, "value": "hello"},
        {"kind": "type", "x": 500, "y": 301, "value": ""},
    ],
)
def test_reject_unknown_or_unsafe(result):
    with pytest.raises(ValueError):
        desktop_zh.parse(json.dumps({"text": "示例"} | result), True)


def test_local_scroll():
    answer = asyncio.run(desktop_zh.reply(sample(input="向下滚动两页", control=True)))
    assert answer["kind"] == "scroll" and answer["value"] == "2"


@pytest.mark.parametrize("jpeg", ["", "Zml4dHVyZQ=="])
def test_builtin_questions_do_not_need_json(monkeypatch, jpeg):
    async def answer(self, messages, **kwargs):
        assert len(kwargs["images"]) == int(bool(jpeg))
        yield "这是新建文档。"

    monkeypatch.setattr(desktop_zh.OpenAICompatibleProvider, "stream", answer)
    result = asyncio.run(desktop_zh.reply(sample(input="标题是什么？", builtin=True, jpeg=jpeg)))
    assert result == {"kind": "say", "text": "这是新建文档。"}


def test_builtin_plain_chat_cannot_operate(monkeypatch):
    async def answer(self, messages, **kwargs):
        yield '{"kind":"click","text":"点击","x":12,"y":12}'

    monkeypatch.setattr(desktop_zh.OpenAICompatibleProvider, "stream", answer)
    result = asyncio.run(desktop_zh.reply(sample(jpeg="", builtin=True, control=True, input="点击保存")))
    assert result["kind"] == "say"


@pytest.mark.parametrize("control,verb", [(False, "point"), (True, "click")])
def test_builtin_point_schema(monkeypatch, control, verb):
    async def answer(self, messages, **kwargs):
        payload = self.payload(messages, kwargs["images"], 256)
        assert "response_format" in payload
        yield '{"x":832,"y":123,"text":"保存"}'

    monkeypatch.setattr(desktop_zh.OpenAICompatibleProvider, "stream", answer)
    result = asyncio.run(desktop_zh.reply(sample(control=control, builtin=True)))
    assert result["kind"] == verb and result["x"] == 832


def test_builtin_local_only():
    with pytest.raises(ValueError):
        asyncio.run(desktop_zh.reply(sample(builtin=True, url="https://example.org/v1")))


@pytest.mark.parametrize(
    ("request_text", "correction", "value"),
    [
        ("改成月报", True, "月报"),
        ("请改成月报", True, "月报"),
        ("帮我改成月报", True, "月报"),
        ("请帮我改成月报", True, "月报"),
        ("请帮我改成请帮我核对", True, "请帮我核对"),
        ("等等，改成月报", True, "月报"),
        ("把标题改成周报，等等，改成月报", False, "月报"),
    ],
)
def test_correction(monkeypatch, request_text, correction, value):
    async def answer(self, messages, **kwargs):
        yield json.dumps(dict(kind="type", x=80, y=24, value="周报", text="替换标题"))

    monkeypatch.setattr(desktop_zh.OpenAICompatibleProvider, "stream", answer)
    revision = asyncio.run(desktop_zh.reply(sample(input=request_text, control=True)))
    assert revision["correction"] is correction and revision["value"] == value
